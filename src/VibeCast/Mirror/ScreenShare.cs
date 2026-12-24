using System.Diagnostics;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast.Mirror;

/// <summary>What of this VibeCast others may see now: its windows, from the lowest up, and whether the screen is in HDR.</summary>
internal sealed record HostView(IReadOnlyList<WindowEye.Pane> Panes, bool Hdr, float White);

/// <summary>
/// Shows those who are locked to the host what is on the host's screen, for as long as somebody looks. A picture only goes out after the person's own
/// thread has said, later than Windows made it, that nothing on it is private.
/// </summary>
internal sealed class ScreenShare : IDisposable
{
    /// <summary>After something private, pictures of it may still be on their way from Windows.</summary>
    private const int AfterPrivate = 400;
    /// <summary>When nothing moves any more, the last picture goes out a few times again, which makes it sharp.</summary>
    private const int Sharpens = 8;
    private const int MostWaiting = 3;

    private readonly Dispatcher _ui;
    private readonly Func<HostView?> _sight;
    private readonly Action<string> _log;
    private readonly Line _line;
    private readonly AutoResetEvent _wake = new(false);
    private readonly HashSet<byte> _guests = [];
    private readonly Lock _gate = new();
    private readonly Thread _thread;
    private volatile bool _end, _whole, _fresh;
    private Pace? _pace;

    /// <param name="sight">Null while something is on the screen that is only for the person here. On the thread of the interface.</param>
    public ScreenShare(IServer server, string party, Dispatcher ui, Func<HostView?> sight, Action<string> log)
    {
        (_ui, _sight, _log) = (ui, sight, what => ui.BeginInvoke(() => log(what)));
        _line = new(server, $"v1/screen?show={party}", Take, on => { if (!on) lock (_gate) _guests.Clear(); _wake.Set(); });
        _thread = new(() =>
        {
            // The graphics card can be lost, such as with a new driver.
            for (var i = 0; i < 5 && !_end; i++) { Run(); if (!_end) Thread.Sleep(2000); }
        }) { IsBackground = true, Name = "Host's screen" };
        _thread.Start();
    }

    /// <summary>So many look on.</summary>
    public int Guests { get { lock (_gate) return _guests.Count; } }
    /// <summary>For the log and for tests.</summary>
    public string Said { get; private set; } = "nothing yet";

    private void Take(byte[] m)
    {
        lock (_gate)
        {
            if (m[0] == Word.Server && m.Length > 1)
            {
                if (m[1] == Word.Came && m.Length > 2) _guests.Add(m[2]);
                else if (m[1] == Word.Left && m.Length > 2) { _guests.Remove(m[2]); _pace?.Gone(m[2]); }
                if (m[1] is Word.Came or Word.WantsWhole) _whole = true;
            }
            else if (m.Length == 6 && m[1] == Word.Got) _pace?.Late(m[0], (int)Math.Min(60_000, (uint)Environment.TickCount - BitConverter.ToUInt32(m, 2)));
        }
        _wake.Set();
    }

    private void Run()
    {
        WindowEye? eye = null;
        Encoder? encoder = null;
        HostView? now = null;
        _fresh = _whole = true;
        var (lie, sharp, skips, hidden, open) = (0, 0, true, false, 0L);
        var (since, count, bytes, longest) = (Environment.TickCount64, 0, 0L, 0L);
        try
        {
            while (!_end)
            {
                if (Guests == 0)
                {
                    encoder?.Dispose();
                    eye?.Dispose();
                    (encoder, eye, now, skips) = (null, null, null, true);
                    _wake.WaitOne(1000);
                    continue;
                }
                _wake.WaitOne(sharp > 0 ? 40 : 30);
                var began = Stopwatch.GetTimestamp();
                if (_end) return;
                if (eye is null && now is not null)
                {
                    eye = new(now.Hdr, now.White);
                    eye.Changed += () => { _fresh = true; _wake.Set(); };
                    _fresh = true;
                }
                byte[]? picture = null;
                var full = _line.Waiting > MostWaiting;
                if (full) { skips = true; lock (_gate) _pace?.Lost(); }
                if (eye is not null && now is not null && !full)
                {
                    var at = eye.Lie(now.Panes);
                    var moved = _fresh || at != lie;
                    (_fresh, lie) = (false, at);
                    if (moved) sharp = Sharpens;
                    if (moved || sharp > 0 || _whole || skips) { picture = eye.Look(now.Panes); if (!moved && sharp > 0) sharp--; }
                }
                var seen = (uint)Environment.TickCount;
                // Asked after the picture was made, so whatever is in it was there before the answer.
                var next = _ui.Invoke(_sight, DispatcherPriority.Send);
                var tick = Environment.TickCount64;
                if (next is null) { open = tick + AfterPrivate; now = null; if (!hidden || _whole) { _whole = false; _line.Send([Word.Hidden]); } hidden = skips = true; eye?.Dispose(); eye = null; continue; }
                if (now is not null && (now.Hdr, now.White) != (next.Hdr, next.White)) { eye?.Dispose(); eye = null; picture = null; }
                now = next;
                if (picture is null || tick < open || eye is null) continue;
                hidden = false;
                var fit = VideoSize.Of(eye.Width, eye.Height);
                if (encoder?.Fit != fit)
                {
                    encoder?.Dispose();
                    encoder = null;
                    lock (_gate) _pace = new(fit.Rate);
                    encoder = new(fit, 60, fit.Rate);
                    skips = true;
                }
                int most;
                lock (_gate) most = _pace!.Next(tick);
                encoder.Take(most);
                var whole = skips || _whole;
                (_whole, skips) = (false, false);
                if (encoder.Encode(picture, whole) is { } video)
                {
                    _line.Send(Word.Picture(whole, eye.Width, eye.Height, seen, video));
                    (count, bytes) = (count + 1, bytes + video.Length);
                }
                var took = (long)Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                longest = Math.Max(longest, took);
                if (tick - since >= 5000)
                {
                    Said = $"{count * 1000.0 / (tick - since):0} pictures of {eye.Width} x {eye.Height} a second, {bytes * 8 / (tick - since)} kbit/s of {most / 1000}, {longest} ms at most for one";
                    (since, count, bytes, longest) = (tick, 0, 0, 0);
                }
                if (took < 15) Thread.Sleep((int)(15 - took));
            }
        }
        catch (Exception e) when (!_end) { Said = e.Message; _log($"the screen can't be shown to the others: {e}"); }
        catch (Exception) { }
        finally { encoder?.Dispose(); eye?.Dispose(); }
    }

    /// <summary>Doesn't wait for its thread, which may be waiting for this one.</summary>
    public void Dispose()
    {
        _end = true;
        _wake.Set();
        _line.Dispose();
    }
}
