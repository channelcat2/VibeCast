using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;

namespace VibeCast;

/// <summary>
/// Shots over whatever is on. Every hole and splinter is a small picture that Windows itself moves about, so nothing is drawn anew while they fly, and
/// a film never waits for them. The window over the film is clear, lets clicks through, and is only there while something can be seen.
/// All places are on a page as high as the window of VibeCast, in units of 1/1080 of a 16:9 screen.
/// </summary>
internal sealed unsafe class ShotStage
{
    private const int MostSprites = 260, MostHoles = 40;
    private const double HoleFor = 1.0, Goes = 0.16;

    private sealed class Sprite
    {
        public required string Art;
        public int Layer;
        public double X, Y, Vx, Vy, Weight, Angle, Spin, Age, Life;
        /// <summary>From its age: how large it is, and how solid.</summary>
        public Func<double, (double Size, double Solid)> Look = static _ => (1, 1);
        /// <summary>Goes along at every step. False ends it.</summary>
        public Func<Sprite, bool>? Also;
        public nint Visual, Effect;
        public bool Fades => Art is "puff" or "shell" || Art.StartsWith("shard");
    }

    /// <summary>Something that waits until the gun is up.</summary>
    private sealed record Volley(long Due, Func<Point?> From, Action<Point> Go);

    /// <summary>The crosshair: where it is after so many seconds, and how large. Null when nobody aims. Asked by the thread of this.</summary>
    public Func<double, (double X, double Y, double Size, string Art)?>? Cross { get; set; }

    private readonly object _lock = new();
    private readonly List<Sprite> _sprites = [];
    private readonly List<Volley> _volleys = [];
    private readonly ConcurrentDictionary<string, ShotArt.Picture> _art = [];
    private readonly AutoResetEvent _go = new(false);
    private readonly Random _random = new();
    private nint _window;
    private (int X, int Y, int W, int H, double Scale) _at;
    private Thread? _thread;
    private volatile bool _stop, _empty = true;
    private long _emptySince;
    internal long Pictures, Ticks;
    public static bool Broken { get; private set; }
    private static int _failed;

    public bool IsOpen => _window != 0;
    internal nint Handle => _window;

    // ---- What happens. On the interface thread ----

    /// <summary>Has all pictures for this colour ready, so that the first shot is as quick as any other.</summary>
    public void Ready(int colour, double scale)
    {
        if (_at.Scale != scale) { Close(); _art.Clear(); _at.Scale = scale; }
        foreach (var name in ShotArt.Names(colour)) if (!_art.ContainsKey(name)) _art[name] = ShotArt.Make(name, scale);
    }

    /// <summary>Fired into the air: it flies off somewhere, and now and then something comes down.</summary>
    /// <param name="from">Where the end of the gun is, or null while it is not up yet.</param>
    /// <param name="head">The head of whoever fires.</param>
    /// <param name="bonk">Something fell on that head.</param>
    public void Air(Func<Point?> from, Point head, int colour, Action bonk)
    {
        var falls = _random.Next(100) < 55;
        Later(from, at =>
        {
            var angle = -Math.PI / 2 + (_random.NextDouble() + _random.NextDouble() - 1) * 1.15;
            Bang(at, angle, colour, 0.5, 2300);
            if (falls) Drop(head, bonk);
        });
    }

    /// <summary>Fired at the screen, where it leaves a hole.</summary>
    public void Hit(Func<Point?> from, Point at, int colour)
    {
        lock (_lock)
        {
            if (_sprites.Count(s => s.Layer == 0) >= MostHoles) { var old = _sprites.First(s => s.Layer == 0); old.Age = Math.Max(old.Age, HoleFor); }
            // The hole is there at once, for whoever fires wants to see it. How the shot got there may come a moment later.
            Add(new() { Art = $"hole{_random.Next(ShotArt.Holes)}", X = at.X, Y = at.Y, Angle = _random.NextDouble() * 360, Life = HoleFor + Goes, Look = t => t < 0.09 ? (0.45 + 0.65 * t / 0.09, 1) : t < 0.17 ? (1.10 - 0.10 * (t - 0.09) / 0.08, 1) : t < HoleFor ? (1, 1) : (1 - (t - HoleFor) / Goes, 1) });
            Add(new() { Art = "flash", Layer = 1, X = at.X, Y = at.Y, Angle = _random.Next(360), Life = 0.07, Look = t => (0.9 - t * 4, 0.9) });
            for (var i = 0; i < 6; i++)
            {
                var (angle, speed) = (_random.NextDouble() * Math.Tau, 160 + _random.NextDouble() * 420);
                Add(new() { Art = $"shard{_random.Next(ShotArt.Shards)}", Layer = 1, X = at.X + Math.Cos(angle) * 20, Y = at.Y + Math.Sin(angle) * 20, Vx = Math.Cos(angle) * speed, Vy = Math.Sin(angle) * speed - 160, Weight = 2100, Angle = _random.Next(360), Spin = _random.Next(-900, 900), Life = 0.75, Look = t => (1.1 - t * 0.5, Math.Min(1, (0.75 - t) * 4)) });
            }
        }
        Later(from, muzzle =>
        {
            var way = at - muzzle;
            Bang(muzzle, Math.Atan2(way.Y, way.X), colour, Math.Min(0.12, way.Length / 9000), 9000);
        });
    }

    private void Later(Func<Point?> from, Action<Point> go)
    {
        lock (_lock) if (_volleys.Count < 40) _volleys.Add(new(Environment.TickCount64 + 700, from, go));
        _go.Set();
    }

    // ---- On its thread, with the lock ----

    private void Add(Sprite s) { if (_sprites.Count < MostSprites || !s.Fades) _sprites.Add(s); }

    private void Bang(Point at, double angle, int colour, double life, double speed)
    {
        var turn = angle * 180 / Math.PI;
        Add(new() { Art = "flash", Layer = 1, X = at.X, Y = at.Y, Angle = _random.Next(360), Life = 0.10, Look = t => (0.55 + 0.35 * Math.Sin(t / 0.10 * Math.PI), 1) });
        Add(new() { Art = $"streak/{colour}", Layer = 1, X = at.X, Y = at.Y, Vx = Math.Cos(angle) * speed, Vy = Math.Sin(angle) * speed, Angle = turn, Life = life });
        for (var i = 0; i < 2; i++)
            Add(new() { Art = "puff", Layer = 1, X = at.X, Y = at.Y, Vx = Math.Cos(angle) * 60 + _random.Next(-40, 40), Vy = -40 - _random.Next(50), Life = 0.8, Look = t => (0.35 + t * 1.1, 0.7 * (1 - t / 0.8)) });
        Add(new() { Art = "shell", Layer = 1, X = at.X, Y = at.Y + 24, Vx = -120 - _random.Next(160), Vy = -380 - _random.Next(160), Weight = 1700, Spin = _random.Next(-1400, 1400), Life = 0.9, Look = t => (1, Math.Min(1, (0.9 - t) * 6)) });
    }

    /// <summary>It falls onto the head of whoever shot it down, jumps off, and is gone below.</summary>
    private void Drop(Point head, Action bonk)
    {
        var hit = false;
        Add(new()
        {
            Art = ShotArt.Falls[_random.Next(ShotArt.Falls.Length)], Layer = 1, X = head.X + _random.Next(-14, 15), Y = -60, Age = -0.35 - _random.NextDouble() * 0.3, Vy = 80, Weight = 2300, Spin = _random.Next(-260, 260), Life = 4,
            Also = s =>
            {
                if (!hit && s.Y > head.Y - 62)
                {
                    hit = true;
                    (s.Y, s.Vy, s.Vx, s.Spin) = (head.Y - 62, -560, (_random.Next(2) == 0 ? -1 : 1) * _random.Next(90, 220), s.Spin * 3);
                    if (s.X < 160) s.Vx = Math.Abs(s.Vx);
                    bonk();
                }
                return s.Y < _at.H / _at.Scale + 80;
            },
        });
    }

    /// <summary>True while there is anything to show.</summary>
    private bool Move(double gone)
    {
        var now = Environment.TickCount64;
        for (var i = _volleys.Count - 1; i >= 0; i--)
        {
            if (_volleys[i].From() is not { } from) { if (now > _volleys[i].Due) _volleys.RemoveAt(i); continue; }
            var v = _volleys[i];
            _volleys.RemoveAt(i);
            v.Go(from);
        }
        foreach (var s in _sprites)
        {
            if ((s.Age += gone) < 0) continue;
            s.Vy += s.Weight * gone;
            (s.X, s.Y, s.Angle) = (s.X + s.Vx * gone, s.Y + s.Vy * gone, s.Angle + s.Spin * gone);
            if (s.Also?.Invoke(s) == false) s.Age = s.Life;
        }
        return _sprites.Count + _volleys.Count > 0;
    }

    private static Matrix3x2 Place(ShotArt.Picture p, double x, double y, double size, double angle, double scale) =>
        Matrix3x2.CreateTranslation(-p.PixelsWide / 2f, -p.PixelsHigh / 2f) * Matrix3x2.CreateScale((float)size) * Matrix3x2.CreateRotation((float)(angle * Math.PI / 180)) * Matrix3x2.CreateTranslation((float)(x * scale), (float)(y * scale));

    // ---- Its window ----

    /// <param name="x">In pixels of the screen, as all here.</param>
    /// <param name="above">Over everything of VibeCast, and not only over the film.</param>
    public void ShowAt(nint owner, int x, int y, int w, int h, bool above)
    {
        if (Broken) return;
        if (_window != 0 && ((_at.W, _at.H) != (w, h) || _thread is { IsAlive: false })) Close();
        (_at.X, _at.Y, _at.W, _at.H) = (x, y, w, h);
        if (_window == 0)
        {
            // Clicks go through it, it never takes the keyboard, and it has no picture of its own for Windows to keep.
            _window = CreateWindowExW(0x08000000 | 0x80 | 0x20 | 0x80000 | 0x200000, "Static", null, 0x80000000, x, y, w, h, owner, 0, 0, 0);
            if (_window == 0) { VlcEngine.Log($"shots: no window, {Marshal.GetLastWin32Error()}"); Broken = true; return; }
            SetLayeredWindowAttributes(_window, 0, 255, 2);
            _stop = false;
            var (window, scale) = (_window, _at.Scale);
            _thread = new Thread(() => Work(window, scale)) { IsBackground = true, Name = "Shots", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }
        var over = above ? 0 : GetWindow(owner, 3);
        while (over == _window && over != 0) over = GetWindow(over, 3);
        SetWindowPos(_window, over, x, y, w, h, 0x10 | 0x40);
        _empty = false;
        _go.Set();
    }

    /// <summary>Takes the window away while there is nothing on it, and everything a while later.</summary>
    public void Rest()
    {
        if (_window == 0 || !_empty) return;
        ShowWindow(_window, 0);
        if (Environment.TickCount64 - Volatile.Read(ref _emptySince) > 20_000) Close();
    }

    public void Close()
    {
        if (_window == 0) return;
        _stop = true;
        _go.Set();
        _thread?.Join(1000);
        DestroyWindow(_window);
        (_window, _thread, _empty) = (0, null, true);
        lock (_lock) { _sprites.Clear(); _volleys.Clear(); }
    }

#if DEBUG
    /// <summary>What can be seen now, for a picture of a check, which can't ask Windows for it.</summary>
    internal void Paint(System.Windows.Media.DrawingContext dc, double by)
    {
        if (_window == 0) return;
        lock (_lock)
        {
            foreach (var s in _sprites.Where(s => s.Age >= 0).OrderBy(s => s.Layer)) { var (size, solid) = s.Look(s.Age); One(s.Art, s.X, s.Y, size, s.Angle, solid); }
            if (Cross?.Invoke(0) is { } c) One(c.Art, c.X, c.Y, c.Size, 0, 1);
        }
        void One(string art, double x, double y, double size, double angle, double solid)
        {
            if (!_art.TryGetValue(art, out var p) || p.Image is not { } image) return;
            var m = Place(p, x, y, size, angle, _at.Scale);
            dc.PushTransform(new System.Windows.Media.MatrixTransform(m.M11 * by, m.M12 * by, m.M21 * by, m.M22 * by, m.M31 * by, m.M32 * by));
            dc.PushOpacity(Math.Clamp(solid, 0, 1));
            dc.DrawImage(image, new Rect(0, 0, p.PixelsWide, p.PixelsHigh));
            dc.Pop();
            dc.Pop();
        }
    }
#endif
    internal string Describe() { lock (_lock) return $"shots window={_window != 0} empty={_empty} holes={_sprites.Count(s => s.Layer == 0)} all={_sprites.Count} waiting={_volleys.Count} broken={Broken} {Pictures} pictures {Ticks * 1000.0 / Stopwatch.Frequency / Math.Max(1, Pictures):0.00} ms each"; }

    // ---- Its thread ----

    private void Work(nint window, double scale)
    {
        nint device = 0, target = 0, root = 0, d3d = 0, context = 0, dxgi = 0;
        var layers = new nint[3];
        var made = new Dictionary<string, nint>();
        nint cross = 0;
        string? crossArt = null;
        var up = new List<Sprite>();
        try
        {
            if (AvatarPainter.OwnDevice() is not { } own) throw new COMException("No Direct3D 11.");
            (d3d, context) = own;
            var id = new Guid("77db970f-6276-48ba-ba28-070143b4392c"); // IDXGIDevice1
            Check(Marshal.QueryInterface(d3d, in id, out dxgi));
            ((delegate* unmanaged<nint, int, int>)At(dxgi, 10))(dxgi, -5); // The film goes first.
            var composition = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"); // IDCompositionDevice
            Check(DCompositionCreateDevice(dxgi, in composition, out device));
            nint p;
            Check(((delegate* unmanaged<nint, nint, int, nint*, int>)At(device, 6))(device, window, 1, &p)); target = p;
            root = Visual();
            Check(((delegate* unmanaged<nint, nint, int>)At(target, 3))(target, root));
            // Holes, what flies, and the crosshair, each over the one before.
            for (var i = 0; i < 3; i++) { layers[i] = Visual(); Put(root, layers[i], i == 0 ? 0 : layers[i - 1]); }

            nint Visual()
            {
                nint v;
                Check(((delegate* unmanaged<nint, nint*, int>)At(device, 7))(device, &v));
                ((delegate* unmanaged<nint, int, int>)At(v, 11))(v, 1); // Smooth while it is turned or not at its own size.
                return v;
            }
            static void Put(nint into, nint what, nint over) => Check(((delegate* unmanaged<nint, nint, int, nint, int>)At(into, 16))(into, what, 1, over));
            nint Surface(string art)
            {
                if (made.TryGetValue(art, out var there)) return there;
                if (!_art.TryGetValue(art, out var picture)) return 0;
                nint s, texture;
                Check(((delegate* unmanaged<nint, uint, uint, int, int, nint*, int>)At(device, 8))(device, (uint)picture.PixelsWide, (uint)picture.PixelsHigh, 87, 1, &s));
                var kind = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
                Spot shift;
                Check(((delegate* unmanaged<nint, nint, Guid*, nint*, Spot*, int>)At(s, 3))(s, 0, &kind, &texture, &shift));
                var box = new Box { Left = (uint)shift.X, Top = (uint)shift.Y, Right = (uint)(shift.X + picture.PixelsWide), Bottom = (uint)(shift.Y + picture.PixelsHigh), Back = 1 };
                fixed (byte* bytes = picture.Bytes) ((delegate* unmanaged<nint, nint, uint, Box*, void*, uint, uint, void>)At(context, 48))(context, texture, 0, &box, bytes, (uint)picture.PixelsWide * 4, 0);
                Marshal.Release(texture);
                Check(((delegate* unmanaged<nint, int>)At(s, 4))(s));
                return made[art] = s;
            }
            void Turn(nint visual, string art, double x, double y, double size, double angle)
            {
                if (!_art.TryGetValue(art, out var picture)) return;
                var m = Place(picture, x, y, size, angle, scale);
                Check(((delegate* unmanaged<nint, Matrix3x2*, int>)At(visual, 8))(visual, &m));
            }

            var before = Stopwatch.GetTimestamp();
            while (!_stop)
            {
                var now = Stopwatch.GetTimestamp();
                var gone = Math.Min(0.05, (now - before) / (double)Stopwatch.Frequency);
                before = now;
                bool any;
                lock (_lock)
                {
                    any = Move(gone);
                    foreach (var s in up.Where(s => s.Age >= s.Life || !_sprites.Contains(s)).ToList()) { Away(s); up.Remove(s); }
                    _sprites.RemoveAll(s => s.Age >= s.Life);
                    foreach (var s in _sprites)
                    {
                        if (s.Age < 0) continue;
                        if (s.Visual == 0)
                        {
                            if (Surface(s.Art) is not (not 0 and var surface)) { s.Age = s.Life; continue; }
                            s.Visual = Visual();
                            Check(((delegate* unmanaged<nint, nint*, int>)At(device, 23))(device, &p)); s.Effect = p;
                            Check(((delegate* unmanaged<nint, nint, int>)At(s.Visual, 10))(s.Visual, s.Effect));
                            Check(((delegate* unmanaged<nint, nint, int>)At(s.Visual, 15))(s.Visual, surface));
                            Put(layers[s.Layer], s.Visual, 0);
                            up.Add(s);
                        }
                        var (size, solid) = s.Look(s.Age);
                        Turn(s.Visual, s.Art, s.X, s.Y, Math.Max(0.01, size), s.Angle);
                        Check(((delegate* unmanaged<nint, float, int>)At(s.Effect, 4))(s.Effect, (float)Math.Clamp(solid, 0, 1)));
                    }
                }
                var aims = Cross?.Invoke(gone);
                if (aims is { } c && Surface(c.Art) is not 0 and var mark)
                {
                    if (cross == 0) { cross = Visual(); Put(layers[2], cross, 0); }
                    if (crossArt != c.Art) { crossArt = c.Art; Check(((delegate* unmanaged<nint, nint, int>)At(cross, 15))(cross, mark)); }
                    Turn(cross, c.Art, c.X, c.Y, c.Size, 0);
                    any = true;
                }
                else if (crossArt is not null) { crossArt = null; Check(((delegate* unmanaged<nint, nint, int>)At(cross, 15))(cross, 0)); }
                Check(((delegate* unmanaged<nint, int>)At(device, 3))(device));
                (Pictures, Ticks) = (Pictures + 1, Ticks + Stopwatch.GetTimestamp() - now);
                if (!any)
                {
                    if (!_empty) { Volatile.Write(ref _emptySince, Environment.TickCount64); _empty = true; }
                    _go.WaitOne(); // Until something happens.
                    before = Stopwatch.GetTimestamp();
                    continue;
                }
                _empty = false;
                // Once for each picture that Windows puts together, but not faster than 125 of them each second.
                DwmFlush();
                if (Stopwatch.GetElapsedTime(now).TotalMilliseconds is var took and < 7.5) Thread.Sleep((int)Math.Ceiling(8 - took));
            }

            void Away(Sprite s)
            {
                ((delegate* unmanaged<nint, nint, int>)At(layers[s.Layer], 17))(layers[s.Layer], s.Visual);
                Marshal.Release(s.Visual);
                Marshal.Release(s.Effect);
                s.Visual = s.Effect = 0;
            }
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or NotSupportedException)
        {
            VlcEngine.Log("shots: " + e.Message);
            if (++_failed > 2) Broken = true; // Once can be a new driver.
            lock (_lock) { _sprites.Clear(); _volleys.Clear(); }
            (_emptySince, _empty) = (0, true); // So it is closed at the next rest.
        }
        finally
        {
            if (target != 0) ((delegate* unmanaged<nint, nint, int>)At(target, 3))(target, 0);
            if (device != 0) ((delegate* unmanaged<nint, int>)At(device, 3))(device);
            foreach (var s in up) foreach (var o in new[] { s.Visual, s.Effect }) if (o != 0) Marshal.Release(o);
            foreach (var o in made.Values.Append(cross).Concat(layers).Concat([root, target, device, dxgi, context, d3d])) if (o != 0) Marshal.Release(o);
        }
    }

    private static nint At(nint p, int slot) => (*(nint**)p)[slot];
    private static void Check(int hr) { if (hr < 0) throw new COMException($"Direct3D 0x{hr:X8}", hr); }

    private struct Spot { public int X, Y; }
    private struct Box { public uint Left, Top, Front, Right, Bottom, Back; }
    [DllImport("dcomp")] private static extern int DCompositionCreateDevice(nint dxgi, in Guid id, out nint device);
    [DllImport("dwmapi")] private static extern int DwmFlush();
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint more, string kind, string? name, uint style, int x, int y, int w, int h, nint owner, nint menu, nint module, nint data);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32")] private static extern bool ShowWindow(nint window, int how);
    [DllImport("user32")] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32")] private static extern nint GetWindow(nint window, uint which);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
