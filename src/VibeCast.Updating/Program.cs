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
/// What is on the screen while an update goes in. It opens over VibeCast before that closes, and leaves once the new
/// version has drawn its window. Runs as a copy outside the install folder, which is replaced underneath it.
/// Arguments: id, x, y, width, height, front (1 or 0), id of the closing process, install folder, new version (empty when only plugins are updated), plugins that go in.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] a)
    {
        if (a.Length < 9) return;
        Application.EnableVisualStyles();
        Application.Run(new Curtain(a[0], new Rectangle(int.Parse(a[1]), int.Parse(a[2]), int.Parse(a[3]), int.Parse(a[4])), a[5] == "1", int.Parse(a[6]), a[7], a[8], a.Length > 9 ? a[9] : ""));
    }
}

internal sealed class Curtain : Form
{
    private readonly string _id, _folder, _version, _plugins;
    private readonly Rectangle _area;
    private readonly bool _front;
    private readonly Process? _old;
    private readonly EventWaitHandle _ready, _shown;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private string _text = "Closing VibeCast";
    private double _bar, _last, _checked, _closedAt = -1, _startedAt = -1, _leaving = -1;
    private bool _installed, _stuck;
    private double _opened = -1, _sayingSince;
    private Bitmap? _back;

    public Curtain(string id, Rectangle area, bool front, int old, string folder, string version, string plugins)
    {
        (_id, _area, _front, _folder, _version, _plugins) = (id, area, front, folder, version, plugins);
        _ready = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Ready." + id);
        _shown = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Shown." + id);
        try { _old = Process.GetProcessById(old); } catch (ArgumentException) { /* Closed already. */ }
        Text = "Updating VibeCast";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = area;
        BackColor = Color.FromArgb(0x0E, 0x10, 0x13);
        TopMost = front;
        Opacity = 0;
        DoubleBuffered = true;
        KeyDown += (_, e) => { if (_stuck && e.KeyCode is Keys.Escape or Keys.Back or Keys.Enter or Keys.Space) Close(); };
        MouseClick += (_, _) => { if (_stuck) Close(); };
        _timer.Tick += (_, _) => Step();
    }

    protected override bool ShowWithoutActivation => !_front;

#if DEBUG
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FirstDesktop.Prepare(Handle);
    }
#endif

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
#if DEBUG
        FirstDesktop.Settle(Handle);
#endif
        Bounds = _area; // Again, because moving to another screen can rescale it.
        _back = Light(ClientSize);
        if (_front) { Activate(); Cursor.Hide(); }
        Refresh();
        _last = _opened = _clock.Elapsed.TotalSeconds;
        _timer.Start();
    }

    private void Step()
    {
        var now = _clock.Elapsed.TotalSeconds;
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
            if (Opacity <= 0) Close();
            return;
        }
        if (_shown.WaitOne(0))
        {
            _leaving = now;
            GiveFocus();
            return;
        }
        if (now - _checked > 0.1) { _checked = now; Look(now); }
        // Each stage has its part of the bar. Inside a stage the bar slows down towards the end of that part.
        var (goal, speed) = _closedAt < 0 ? (0.2, 2.0) : !_installed ? (0.75, 0.6) : (0.97, 1.0);
        _bar += (goal - _bar) * (1 - Math.Exp(-speed * passed));
        Invalidate(BarArea);
        Invalidate(MarkArea);
        if (now - _sayingSince < 0.5) Invalidate(TextArea);
    }

    private void Look(double now)
    {
        if (_closedAt < 0)
        {
            if (_old is { HasExited: false }) return;
            _closedAt = now;
            if (_version == "") { _installed = true; Say("Starting VibeCast"); } // The plugins are in their place already.
            else Say($"Installing version {_version}{(_plugins == "" ? "" : " and " + _plugins)}");
        }
        if (!_installed)
        {
            try { _installed = File.ReadAllText(Path.Combine(_folder, "current", "sq.version")).Contains($"<version>{_version}</version>"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Being replaced right now. */ }
            if (_installed) Say("Starting VibeCast");
        }
        // The updater normally opens VibeCast, also when the update failed. If nothing comes, open it from here.
        if (_startedAt < 0 && now - _closedAt > 40)
        {
            _startedAt = now;
            if (!Running()) TryStart();
        }
        if (!_stuck && _startedAt >= 0 && now - _startedAt > 30)
        {
            _stuck = true;
            Say("VibeCast couldn't open. Press OK to close this window, then start VibeCast again.");
        }
    }

    private bool Running() => Process.GetProcessesByName("VibeCast").Any(p => p.Id != _old?.Id)
        || Process.GetProcessesByName("Update").Any(p => PathOf(p).StartsWith(_folder, StringComparison.OrdinalIgnoreCase));

    private static string PathOf(Process p)
    {
        try { return p.MainModule.FileName; }
        catch (Exception) { return ""; }
    }

    private void TryStart()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(_folder, "current", "VibeCast.exe"), "--updated " + _id) { UseShellExecute = false }); }
        catch (Exception) { /* The message comes after a while. */ }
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
    }

    // Laid out for a screen 1080 units high, like VibeCast itself.
    private float Unit => ClientSize.Height / 1080f;
    private Rectangle BarArea => Rectangle.Inflate(Rectangle.Round(Bar(1)), (int)(26 * Unit), (int)(26 * Unit));
    private Rectangle MarkArea => new((int)(ClientSize.Width / 2f - 90 * Unit), (int)(310 * Unit), (int)(180 * Unit), (int)(180 * Unit));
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

        // The bar, with a soft light at its tip and a shine that runs along the part that is done.
        var done = Bar(Math.Max(0.013, _bar));
        Fill(g, Bar(1), Color.FromArgb(0x30, 255, 255, 255));
        using (var halo = new GraphicsPath())
        {
            var tip = new RectangleF(done.Right - 24 * Unit, done.Y + done.Height / 2 - 24 * Unit, 48 * Unit, 48 * Unit);
            halo.AddEllipse(tip);
            using var glow = new PathGradientBrush(halo) { CenterColor = Color.FromArgb((int)(120 + 50 * Math.Sin(now * 4)), 0xFF, 0xB8, 0x2E), SurroundColors = new[] { Color.FromArgb(0, 0xE5, 0xA0, 0x0D) } };
            g.FillPath(glow, halo);
        }
        Fill(g, done, Color.FromArgb(0xE5, 0xA0, 0x0D));
        var shine = new RectangleF((float)(done.X + (now / 1.6 % 1 * 1.5 - 0.3) * Bar(1).Width), done.Y, 150 * Unit, done.Height);
        var lit = RectangleF.Intersect(shine, done);
        if (lit.Width > 1)
        {
            using var white = new LinearGradientBrush(RectangleF.Inflate(shine, 1, 1), Color.Transparent, Color.Transparent, 0f)
            {
                InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, 255, 240, 200), Color.FromArgb(200, 255, 240, 200), Color.FromArgb(0, 255, 240, 200) }, Positions = new[] { 0f, 0.5f, 1f } },
            };
            g.FillRectangle(white, lit);
        }

        var state = g.Save();
        g.TranslateTransform(ClientSize.Width / 2f - 70 * Unit, 330 * Unit);
        g.ScaleTransform(140 * Unit / 24, 140 * Unit / 24);
        using (var thick = Line(2.9f)) g.DrawLines(thick, new[] { new PointF(6.9f, 12.4f), new PointF(12, 20), new PointF(17.1f, 12.4f) });
        // The two waves of the mark, around the point they spread from, lighting up one after the other.
        foreach (var (radius, late) in new[] { (12.7f, 0.0), (16f, 0.28) })
        {
            using var thin = Line(1.8f, (int)(70 + 185 * Math.Pow((Math.Sin((now - late) * 3.2) + 1) / 2, 0.7)));
            g.DrawArc(thin, 12 - radius, 20 - radius, radius * 2, radius * 2, 248, 44);
        }
        g.Restore(state);
        Write(g, _version != "" ? "Updating VibeCast" : $"Updating {_plugins}", 46, FontStyle.Bold, Color.FromArgb(0xF2, 0xF3, 0xF5), 510);
        Write(g, _text, 25, FontStyle.Regular, Color.FromArgb((int)(255 * Math.Min(1, (now - _sayingSince) / 0.4)), 0xB4, 0xB9, 0xC3), 694);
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
