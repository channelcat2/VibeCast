using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace VibeCast.Updating;

/// <summary>
/// What is on the screen while an update goes in. It opens over VibeCast before that closes, and leaves once the new version has drawn its window.
/// It also sees to it that VibeCast opens at all, see <see cref="Watcher"/>, and then it may have nothing to show. Runs as a copy outside the
/// install folder, which is replaced underneath it, and is always that of the version before.
/// Arguments: id, x, y, width, height, front (1 or 0), id of a process, install folder, new version (empty when only plugins are updated), plugins that go in,
/// folder of the settings, and what it is for: "update" opens VibeCast again, "exit" does not, and "watch" is for the process, which has just started.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] a)
    {
        if (a.Length < 12) return;
        Application.EnableVisualStyles();
        var watcher = new Watcher(a[0], int.Parse(a[6]), a[7], a[8], a[9], a[10], a[11], a[5] == "1");
        using var curtain = new Curtain(watcher, new Rectangle(int.Parse(a[1]), int.Parse(a[2]), int.Parse(a[3]), int.Parse(a[4])), a[5] == "1", a[11] == "update");
        Application.Run(curtain);
    }
}

internal sealed class Curtain : Form
{
    private readonly Watcher _watcher;
    private readonly Rectangle _area;
    private readonly bool _front;
    private readonly EventWaitHandle _ready;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private string _text = "";
    private double _bar, _last, _opened = -1, _leaving = -1, _sayingSince;
    private double _stuckSince = -1;
    private Bitmap? _back;
    private bool _visible;

    public Curtain(Watcher watcher, Rectangle area, bool front, bool visible)
    {
        (_watcher, _area, _front, _visible) = (watcher, area.Width > 0 && area.Height > 0 ? area : Screen.PrimaryScreen.Bounds, front, visible);
        _ready = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Ready." + watcher.Id);
        _text = watcher.Text;
        Text = "VibeCast";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = _area;
        BackColor = Color.FromArgb(0x0E, 0x10, 0x13);
        TopMost = front;
        ShowInTaskbar = visible;
        Opacity = 0;
        DoubleBuffered = true;
        KeyDown += (_, e) => { if (_watcher.Stuck && e.KeyCode is Keys.Escape or Keys.Back or Keys.Enter or Keys.Space) Close(); };
        MouseClick += (_, _) => { if (_watcher.Stuck) Close(); };
        _timer.Tick += (_, _) => Step();
        _ = Handle; // Also without a window to see, Windows has to be able to say that it shuts down.
        _timer.Start();
        new Thread(_watcher.Run) { IsBackground = true }.Start();
    }

    /// <summary>Nothing is on the screen until there is something to say.</summary>
    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(value && _visible);

    protected override bool ShowWithoutActivation => !_front;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x11) _watcher.Ending = true; // Windows shuts down, or the person signs out.
        else if (m.Msg == 0x16) _watcher.Ending = m.WParam != IntPtr.Zero; // Or does not after all.
        base.WndProc(ref m);
    }

#if DEBUG
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FirstDesktop.Prepare(Handle);
    }
#endif

    private void Appear()
    {
#if DEBUG
        FirstDesktop.Settle(Handle);
#endif
        Bounds = _area; // Again, because moving to another screen can rescale it.
        _back ??= Light(ClientSize);
        if (_front) { Activate(); Cursor.Hide(); }
        Refresh();
        _last = _opened = _clock.Elapsed.TotalSeconds;
        _leaving = -1;
    }

    private void Step()
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (_watcher.Done && (!_visible || Opacity <= 0)) { Close(); return; }
        if (_opened < 0)
        {
            if (!_watcher.Shows) return;
            _visible = true;
            _bar = 0;
            if (!Visible) Show();
            Appear();
            return;
        }
        var passed = Math.Min(0.1, now - _last);
        _last = now;
        if (Opacity < 1 && _leaving < 0)
        {
            Opacity = Math.Min(1, (now - _opened) / 0.28);
            if (Opacity < 1) return;
            DwmFlush(); // On the screen now, not only drawn.
            _ready.Set();
        }
        if (_leaving >= 0)
        {
            Opacity = Math.Max(0, 1 - (now - _leaving - 0.15) / 0.25);
            _bar = 1;
            Invalidate(BarArea);
            if (Opacity <= 0) { _opened = -1; _visible = false; Hide(); if (_front) Cursor.Show(); }
            return;
        }
        if (!_watcher.Shows)
        {
            _leaving = now;
            GiveFocus();
            return;
        }
        if (_watcher.Text != _text) Say(_watcher.Text);
        if (_watcher.Stuck && _stuckSince < 0) _stuckSince = now;
        // Each stage has its part of the bar. Inside a stage the bar slows down towards the end of that part.
        var (goal, speed) = _watcher.Stage;
        _bar += (Math.Max(goal, _bar) - _bar) * (1 - Math.Exp(-speed * passed));
        Invalidate(BarArea);
        Invalidate(MarkArea);
        if (now - _sayingSince < 0.5) Invalidate(TextArea);
    }

    /// <summary>Only the program in front may hand the keyboard on, and that is this one.</summary>
    private void GiveFocus()
    {
        if (!_front) return;
        foreach (var p in Process.GetProcessesByName("VibeCast"))
            if (p.MainWindowHandle != IntPtr.Zero) SetForegroundWindow(p.MainWindowHandle);
    }

    private void Say(string text)
    {
        _text = text;
        _sayingSince = _clock.Elapsed.TotalSeconds;
        Invalidate(TextArea);
        Invalidate(HeadArea);
    }

    // Laid out for a screen 1080 units high, like VibeCast itself.
    private float Unit => ClientSize.Height / 1080f;
    private Rectangle BarArea => Rectangle.Inflate(Rectangle.Round(Bar(1)), (int)(26 * Unit), (int)(26 * Unit));
    private Rectangle MarkArea => new((int)(ClientSize.Width / 2f - 90 * Unit), (int)(310 * Unit), (int)(180 * Unit), (int)(180 * Unit));
    private Rectangle HeadArea => new(0, (int)(500 * Unit), ClientSize.Width, (int)(110 * Unit));
    private Rectangle TextArea => new(0, (int)(690 * Unit), ClientSize.Width, (int)(90 * Unit));
    private RectangleF Bar(double part)
    {
        var width = Math.Min(620 * Unit, ClientSize.Width * 0.7f);
        return new RectangleF((ClientSize.Width - width) / 2, 640 * Unit, (float)(width * part), 8 * Unit);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var now = _clock.Elapsed.TotalSeconds;
        if (_back is not null) g.DrawImage(_back, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);

        // Nothing is going on any more once it has given up, so the bar goes and the mark stands still.
        var busy = _stuckSince < 0 ? 1 : Math.Max(0, 1 - (now - _stuckSince) / 0.4);
        if (busy > 0) Progress(g, now, busy);

        var state = g.Save();
        g.TranslateTransform(ClientSize.Width / 2f - 70 * Unit, 330 * Unit);
        g.ScaleTransform(140 * Unit / 24, 140 * Unit / 24);
        using (var thick = Line(2.9f)) g.DrawLines(thick, new[] { new PointF(6.9f, 12.4f), new PointF(12, 20), new PointF(17.1f, 12.4f) });
        // The two waves of the mark, around the point they spread from, lighting up one after the other.
        foreach (var (radius, late) in new[] { (12.7f, 0.0), (16f, 0.28) })
        {
            var lit = 70 + 185 * Math.Pow((Math.Sin((now - late) * 3.2) + 1) / 2, 0.7);
            using var thin = Line(1.8f, (int)(255 + (lit - 255) * busy));
            g.DrawArc(thin, 12 - radius, 20 - radius, radius * 2, radius * 2, 248, 44);
        }
        g.Restore(state);
        Write(g, _watcher.Head, 46, FontStyle.Bold, Color.FromArgb(0xF2, 0xF3, 0xF5), 510);
        Write(g, _text, 25, FontStyle.Regular, Color.FromArgb((int)(255 * Math.Min(1, (now - _sayingSince) / 0.4)), 0xB4, 0xB9, 0xC3), 694);
    }

    /// <summary>The bar, with a soft light at its tip and a shine that runs along the part that is done.</summary>
    private void Progress(Graphics g, double now, double strength)
    {
        int Seen(double alpha) => (int)(alpha * strength);
        var done = Bar(Math.Max(0.013, _bar));
        Fill(g, Bar(1), Color.FromArgb(Seen(0x30), 255, 255, 255));
        using (var halo = new GraphicsPath())
        {
            var tip = new RectangleF(done.Right - 24 * Unit, done.Y + done.Height / 2 - 24 * Unit, 48 * Unit, 48 * Unit);
            halo.AddEllipse(tip);
            using var glow = new PathGradientBrush(halo) { CenterColor = Color.FromArgb(Seen(120 + 50 * Math.Sin(now * 4)), 0xFF, 0xB8, 0x2E), SurroundColors = new[] { Color.FromArgb(0, 0xE5, 0xA0, 0x0D) } };
            g.FillPath(glow, halo);
        }
        Fill(g, done, Color.FromArgb(Seen(255), 0xE5, 0xA0, 0x0D));
        var shine = new RectangleF((float)(done.X + (now / 1.6 % 1 * 1.5 - 0.3) * Bar(1).Width), done.Y, 150 * Unit, done.Height);
        var lit = RectangleF.Intersect(shine, done);
        if (lit.Width > 1)
        {
            using var white = new LinearGradientBrush(RectangleF.Inflate(shine, 1, 1), Color.Transparent, Color.Transparent, 0f)
            {
                InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, 255, 240, 200), Color.FromArgb(Seen(200), 255, 240, 200), Color.FromArgb(0, 255, 240, 200) }, Positions = new[] { 0f, 0.5f, 1f } },
            };
            g.FillRectangle(white, lit);
        }
    }

    /// <summary>The lights of the home page, standing still. Worked out point by point with a little noise, so no bands show in the dark.</summary>
    private static Bitmap Light(Size size)
    {
        var (w, h) = (Math.Max(1, size.Width), Math.Max(1, size.Height));
        var lights = new[]
        {
            (X: 0.16, Y: -0.10, R: 1.15, Red: 120.0, Green: 78.0, Blue: 6.0),
            (X: 0.86, Y: 0.02, R: 1.05, Red: 84.0, Green: 18.0, Blue: 72.0),
            (X: 0.58, Y: 1.12, R: 0.85, Red: 12.0, Green: 34.0, Blue: 84.0),
        };
        var map = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var data = map.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, map.PixelFormat);
        Parallel.For(0, h, y =>
        {
            var row = new int[w];
            var noise = (uint)(y * 7919 + 1);
            for (var x = 0; x < w; x++)
            {
                var (r, g, b) = (14.0, 16.0, 19.0);
                foreach (var l in lights)
                {
                    var (dx, dy) = ((x - l.X * w) / (h * l.R), (y - l.Y * h) / (h * l.R));
                    var near = 1 - dx * dx - dy * dy;
                    if (near <= 0) continue;
                    near *= near;
                    (r, g, b) = (r + l.Red * near, g + l.Green * near, b + l.Blue * near);
                }
                noise ^= noise << 13;
                noise ^= noise >> 17;
                noise ^= noise << 5;
                var n = (noise & 0xFF) / 255.0 * 2.4 - 0.7;
                row[x] = unchecked((int)0xFF000000) | (Byte(r + n) << 16) | (Byte(g + n) << 8) | Byte(b + n);
            }
            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, w);
        });
        map.UnlockBits(data);
        return map;

        static int Byte(double v) => v < 0 ? 0 : v > 255 ? 255 : (int)v;
    }

    private static Pen Line(float width, int strength = 255) => new(Color.FromArgb(strength, Color.White), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    private static void Fill(Graphics g, RectangleF r, Color color)
    {
        using var path = new GraphicsPath();
        var d = Math.Min(r.Height, r.Width);
        path.AddArc(r.X, r.Y, d, r.Height, 90, 180);
        path.AddArc(r.Right - d, r.Y, d, r.Height, 270, 180);
        path.CloseFigure();
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    private void Write(Graphics g, string text, float size, FontStyle style, Color color, float y)
    {
        using var font = new Font("Segoe UI", size * Unit, style, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var center = new StringFormat { Alignment = StringAlignment.Center };
        g.DrawString(text, font, brush, new RectangleF(0, y * Unit, ClientSize.Width, size * 3 * Unit), center);
    }

    [DllImport("user32")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("dwmapi")] private static extern int DwmFlush();
}
