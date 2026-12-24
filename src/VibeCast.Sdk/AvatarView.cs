using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// A character on a page, which moves for as long as it can be seen. Without a graphics card that can draw it, it is the flat icon. Everything here
/// is for the interface thread; the drawing itself is on another one. Since version 16.
/// </summary>
public sealed class AvatarView : Grid
{
    private readonly Image _image = new() { Stretch = Stretch.Fill, Opacity = 0 };
    private readonly FrameworkElement _flat;
    private WriteableBitmap? _shown;
    internal AvatarShot Shot { get; private set; }
    /// <summary>So many pixels around it are drawn too, for a gun is longer than its place is wide.</summary>
    internal int Around { get; private set; }
    internal int PixelsWide { get; private set; }
    internal int PixelsHigh { get; private set; }

    /// <summary>What moves. Touched by the drawing thread too, so what it is told goes through <see cref="Tell"/>.</summary>
    private readonly Avatar _who;
    public string Id => _who.Id;
    internal string Clothed => _who.Whole;
    /// <summary>Whose it is, as the server knows them.</summary>
    public string? Whose { get; }

    /// <summary>Says it to all that can be seen of somebody.</summary>
    public static void TellAll(string whose, Action<Avatar> what) { foreach (var v in AvatarStudio.Of(whose)) v.Tell(what); Avatar.TellAll(whose, what); }
    /// <summary>All views that show somebody now.</summary>
    internal static IReadOnlyList<AvatarView> Seen(string whose) => [.. AvatarStudio.Of(whose)];
    /// <summary>The colour of its clothes.</summary>
    public int Colour { get => _who.Colour; set => Tell(a => a.Colour = value); }
    public AvatarFrame Frame { get; init; } = AvatarFrame.Whole;
    public double Turn { get; init; }
    /// <summary>How often it is drawn each second.</summary>
    public int Rate { get; init; } = 60;

    public AvatarView(string id, int colour, double width, double height) : this(new Avatar(id, colour), width, height) { }

    /// <param name="who">One that goes on as it was, such as after a page was built again.</param>
    public AvatarView(Avatar who, double width, double height, string? whose = null)
    {
        (Width, Height, _who, Whose) = (width, height, who, whose);
        _flat = Faces.Icon(who.Id, who.Colour, Math.Min(width, height) * 0.8);
        (_flat.HorizontalAlignment, _flat.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(_flat);
        Children.Add(_image);
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Look();
        Loaded += (_, _) => Look();
        Unloaded += (_, _) => AvatarStudio.Leave(this);
    }

    public AvatarView(Person p, double width, double height) : this(new Avatar(Avatar.LookOf(p), p.Colour), width, height, p.Id) { }

    /// <summary>Says what it does, what it holds, or what it feels.</summary>
    public void Tell(Action<Avatar> what) { lock (_who) what(_who); }

    /// <summary>It holds still as it was drawn last, and costs nothing. One that was never drawn still is once.</summary>
    internal bool Still { get; set { if (field == value) return; field = value; Look(); } }

    // What was seen last of somebody at each size. Pages are built again when something in them changes, and the new view goes on from there instead of from the icon.
    private static readonly Dictionary<string, WeakReference<WriteableBitmap>> Last = [];
    private string? _key;
    private bool _began;

    private void Begin()
    {
        if (_began || Whose is null) return;
        _began = true;
        _key = $"{Whose} {Clothed} {Colour} {Frame} {Turn} {Width}x{Height}";
        if (_shown is not null || !Last.TryGetValue(_key, out var last) || !last.TryGetTarget(out var picture)) return;
        (_image.Source, _image.Opacity, _flat.Visibility) = (picture, 1, Visibility.Collapsed); // Only until its own is drawn, for the other view may still draw into this one.
    }

    private void Look() { if (IsVisible) Begin(); if (IsLoaded && IsVisible && !(Still && _shown is not null)) AvatarStudio.Come(this); else AvatarStudio.Leave(this); }

    /// <summary>How large it is on the screen right now. False when nothing of it is seen.</summary>
    internal bool Measure()
    {
        if (!IsVisible || PresentationSource.FromVisual(this) is not { CompositionTarget: { } t, RootVisual: { } root }) return false;
        Rect box;
        try { box = TransformToAncestor(root).TransformBounds(new Rect(0, 0, Width, Height)); }
        catch (InvalidOperationException) { return false; }
        if (root is FrameworkElement all && !box.IntersectsWith(new Rect(0, 0, all.ActualWidth, all.ActualHeight))) return false;
        var m = t.TransformToDevice;
        // In steps, so that something that grows does not ask for another size at each picture.
        static int Round(double v) => Math.Clamp((int)Math.Ceiling(v / 8) * 8, 16, 2048);
        (PixelsWide, PixelsHigh) = (Round(box.Width * m.M11), Round(box.Height * m.M22));
        Around = Frame == AvatarFrame.Whole && (_who.HasGun || _who.Thing is not null || _who.Poking) ? Math.Max(PixelsWide, PixelsHigh) / 2 : 0;
        Shot = new(_who, Around, Around, PixelsWide, PixelsHigh, Frame, (float)Turn, 0) { Around = Around };
        (PixelsWide, PixelsHigh) = (PixelsWide + 2 * Around, PixelsHigh + 2 * Around);
        return true;
    }

    internal void Show(byte[] from, int line, AvatarShot s)
    {
        var around = s.Around ?? 0;
        var (x, y, w, h) = (s.X - around, s.Y - around, s.W + 2 * around, s.H + 2 * around);
        var (side, top) = (Width * around / s.W, Height * around / s.H);
        if (_image.Margin.Left != -side || _image.Margin.Top != -top) _image.Margin = new(-side, -top, -side, -top);
        if (_shown is null || _shown.PixelWidth != w || _shown.PixelHeight != h) _image.Source = _shown = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
        _shown.WritePixels(new Int32Rect(x, y, w, h), from, line, 0, 0);
        if (_key is not null && around == 0 && (!Last.TryGetValue(_key, out var last) || !last.TryGetTarget(out var known) || known != _shown)) Last[_key] = new(_shown);
        if (_flat.Visibility == Visibility.Visible) { _flat.Visibility = Visibility.Collapsed; Ui.Animate(_image, OpacityProperty, 1, 200); }
        if (Still) AvatarStudio.Leave(this);
    }
}

/// <summary>Draws the characters of all pages on a thread of its own, and only while there are any to see.</summary>
internal static class AvatarStudio
{
    private static readonly List<AvatarView> Views = [];
    private static readonly AutoResetEvent Go = new(false);
    private static readonly DispatcherTimer Pace = new(DispatcherPriority.Render);
    private static Thread? _thread;
    private static bool _broken;
    private static volatile bool _busy;
    private static List<(AvatarView View, AvatarShot Shot)> _job = [];
    private static (int W, int H) _size;
    private static byte[] _bytes = [];
    internal static long Pictures, Ticks; // How many were drawn, and how long that took.

    public static void Come(AvatarView v)
    {
        if (_broken || Views.Contains(v)) return;
        Views.Add(v);
        if (_thread is null)
        {
            Pace.Tick += (_, _) => Next();
            _thread = new Thread(Work) { IsBackground = true, Name = "Avatars", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }
        if (!Pace.IsEnabled) { Pace.Interval = TimeSpan.FromMilliseconds(1); Pace.Start(); }
    }

    public static List<AvatarView> Of(string whose) => [.. Views.Where(v => v.Whose == whose)];

    public static void Leave(AvatarView v)
    {
        Views.Remove(v);
        if (Views.Count == 0) Pace.Stop();
    }

    private static void Next()
    {
        if (_busy || _broken) return;
        Pace.Interval = TimeSpan.FromMilliseconds(Math.Max(1, 1000.0 / Views.Max(v => v.Rate) - 4)); // The rest is the way there and back.
        var job = new List<(AvatarView, AvatarShot)>();
        // One under the other in rows, all in one picture.
        var (x, y, row, wide) = (0, 0, 0, 0);
        foreach (var v in Views)
        {
            if (!v.Measure()) continue;
            if (x > 0 && x + v.PixelsWide > 2048) (x, y, row) = (0, y + row, 0);
            if (y + v.PixelsHigh > 8192) break;
            job.Add((v, v.Shot with { X = x + v.Around, Y = y + v.Around }));
            x += v.PixelsWide;
            (row, wide) = (Math.Max(row, v.PixelsHigh), Math.Max(wide, x));
        }
        if (job.Count == 0) return;
        (_job, _size, _busy) = (job, (wide, y + row), true);
        Go.Set();
    }

    private static void Work()
    {
        AvatarPainter? painter = null;
        var ui = Application.Current?.Dispatcher;
        while (true)
        {
            Go.WaitOne();
            try
            {
                if (painter is null)
                {
                    if (AvatarPainter.OwnDevice() is not { } own) throw new NotSupportedException("No Direct3D 11.");
                    painter = new(own.Device, own.Context);
                    Marshal.Release(own.Context);
                    Marshal.Release(own.Device);
                }
                var began = Stopwatch.GetTimestamp();
                var (job, size) = (_job, _size);
                if (_bytes.Length != size.W * size.H * 4) _bytes = new byte[size.W * size.H * 4];
                foreach (var (_, s) in job) Monitor.Enter(s.Who);
                bool all;
                List<bool> made; // Before it is drawn: what gets ready meanwhile is not in this picture yet.
                try { made = [.. job.Select(j => AvatarPainter.Made(j.Shot.Who))]; all = painter.Draw([.. job.Select(j => j.Shot)], size.W, size.H, began / (double)Stopwatch.Frequency); }
                finally { foreach (var (_, s) in job) Monitor.Exit(s.Who); }
                if (!painter.Read(_bytes)) throw new COMException("The picture can't be read.");
                (Pictures, Ticks) = (Pictures + 1, Ticks + Stopwatch.GetTimestamp() - began);
                ui?.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    foreach (var (i, (v, s)) in job.Index()) if (made[i]) v.Show(_bytes, size.W * 4, s);
                    _busy = false;
                });
            }
            catch (Exception e) when (e is COMException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
            {
                // The graphics card was taken away, such as by a new driver. It is asked once more, and then the icons stay.
                painter?.Dispose();
                painter = null;
                Trouble = e.Message;
                if (++_failed > 3) { _broken = true; ui?.BeginInvoke(Pace.Stop); return; }
                Thread.Sleep(1000);
                _busy = false;
            }
        }
    }
    private static int _failed;
    internal static string? Trouble;
}
