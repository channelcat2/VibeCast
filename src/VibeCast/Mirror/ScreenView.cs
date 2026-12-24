using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast.Mirror;

/// <summary>The screen of the host, as it comes in. Lies over whatever says what the host selects, and can be seen through until there is a picture.</summary>
internal sealed class ScreenView : Image, IDisposable
{
    private readonly Line _line;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private Decoder? _decoder;
    private volatile bool _broken;
    private byte[] _next = [], _free = [];
    private (int W, int H) _size;
    private bool _fresh, _posted;
    private volatile bool _gone;
    private WriteableBitmap? _shown;

    /// <summary>The picture is there, or not any more.</summary>
    public event Action? Turned;
    public bool There { get; private set; }
    /// <summary>The host has something on the screen that is only for them.</summary>
    public bool Hidden { get; private set; }
    public int Count { get; private set; }

    public ScreenView(IServer server, string party, Action<string> log)
    {
        _log = what => Dispatcher.BeginInvoke(() => log(what));
        (Stretch, IsHitTestVisible, Opacity) = (Stretch.Uniform, false, 0);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        _line = new(server, $"v1/screen?watch={party}", Take, on =>
        {
            if (on) return;
            _broken = true;
            if (_gone) { _decoder?.Dispose(); _decoder = null; } // Nothing takes pictures any more.
            else Say(false, false);
        });
    }

    private void Take(byte[] m)
    {
        if (m[0] == Word.Hidden) { _broken = true; Say(false, true); return; }
        if (m[0] is not (Word.Whole or Word.Part) || m.Length <= Word.Head) return;
        if (m[0] == Word.Whole) _broken = false; else if (_broken) return;
        var (w, h) = (BitConverter.ToUInt16(m, 1), BitConverter.ToUInt16(m, 3));
        if (w is < 16 or > 4096 || h is < 16 or > 4096) return;
        try
        {
            var fit = VideoSize.Of(w, h);
            if (_decoder?.Fit != fit) { _decoder?.Dispose(); _decoder = null; _decoder = new(fit); }
            var (sw, sh) = fit.Shown;
            byte[] into;
            lock (_gate) into = _free.Length == sw * sh * 4 ? _free : new byte[sw * sh * 4];
            if (_decoder.Decode(m.AsSpan(Word.Head), into))
            {
                lock (_gate)
                {
                    (_free, _next, _size, _fresh) = (_next, into, (sw, sh), true);
                    if (!_posted) { _posted = true; Dispatcher.BeginInvoke(DispatcherPriority.Render, Show); }
                }
            }
            _line.Send([Word.Got, .. m.AsSpan(5, 4)]);
        }
        catch (System.Runtime.InteropServices.COMException e)
        {
            _log($"the host's screen can't be shown: {e.Message}");
            _decoder?.Dispose();
            (_decoder, _broken) = (null, true);
        }
    }

    private void Show()
    {
        lock (_gate)
        {
            _posted = false;
            if (!_fresh || _gone) return;
            _fresh = false;
            var (w, h) = _size;
            if (_shown is null || _shown.PixelWidth != w || _shown.PixelHeight != h) Source = _shown = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
            _shown.WritePixels(new Int32Rect(0, 0, w, h), _next, w * 4, 0);
        }
        Count++;
        Turn(true, false);
    }

    private void Say(bool there, bool hidden)
    {
        lock (_gate) _fresh = false;
        Dispatcher.BeginInvoke(() => { lock (_gate) if (_fresh) return; Turn(there, hidden); });
    }

    private void Turn(bool there, bool hidden)
    {
        if (_gone || (there, hidden) == (There, Hidden)) return;
        (There, Hidden) = (there, hidden);
        Ui.Animate(this, OpacityProperty, there ? 1 : 0, 180);
        Turned?.Invoke();
    }

    /// <summary>What is seen now, for tests.</summary>
    public BitmapSource? Now => _shown;

    public void Dispose()
    {
        _gone = true;
        _line.Dispose();
        lock (_gate) _fresh = false;
    }
}
