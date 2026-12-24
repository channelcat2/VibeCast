using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The characters of a party in front of a film, like people in the front rows of a cinema. They have a small window of their own, clear where
/// nobody sits, which their own thread draws with the graphics card. So neither the film nor the pages ever wait for them, and Windows only
/// puts a small piece of the screen together again.
/// </summary>
internal sealed unsafe class PartyStage : IDisposable
{
    /// <summary>On a page of 1920 by 1080: the whole of it, from the lower left corner.</summary>
    public const double Wide = 700, High = 270;
    // One low row in the corner: lower than the black below a wide film, and beside the subtitles.
    private const double Each = 100, Tall = 118, Step = 82, Aside = 14, Below = 12;
    /// <summary>So much larger is whoever acts something out, or from the sofa nobody saw what they drink.</summary>
    private const double Larger = 1.75;
    /// <summary>So high are the buttons of a film.</summary>
    public const double Room = 330;
    /// <summary>So much space is left around the buttons, and so much darker and thinner the characters are behind them.</summary>
    private const double Margin = 5, Dark = 0.38, Thin = 0.72;
    /// <summary>A little of them is left behind the buttons, as behind dark glass.</summary>
    private const double Clear = 0.88;
    /// <summary>So much higher they sit with their names under them. A name lies over what the edge of the screen would hide without it.</summary>
    private const double Lift = 26;
    /// <summary>So near somebody comes who does something to somebody else.</summary>
    private const double Beside = 72;
    private const float Turn = -0.36f;
    private const string Wave = "\U0001F44B";
    private const double ByeFor = 1.5;
    private const int Calm = 30, Lively = 60; // Pictures each second.

    /// <summary>The buttons of a film are there. They stay where they are and get darker, as behind a shade, with those in front of them.</summary>
    public bool Behind { get; set; }
    /// <summary>Nobody can say where the buttons are, so all of it shows through the characters instead.</summary>
    public bool Faint { get; set; }
    /// <summary>What is seen in front of them, on a page of 1920 by 1080.</summary>
    public IReadOnlyList<InFront> Front { get => _before; set { if (_before.SequenceEqual(value)) return; _before = [.. value]; _moved = Environment.TickCount64; } }
    private volatile InFront[] _before = [];
    private long _moved;
    /// <summary>Everybody's name is under them.</summary>
    public bool Names { get; set; }
    private double Raised => Names ? Lift : 0;
    private double _behind, _faint, _named; // From 0 to 1.

    private sealed class Actor
    {
        public required Person Who;
        public required Avatar Is;
        public int Column;
        public double X, Up, Speed; // Up is 1 when it sits in its place, and 0 below the edge.
        public bool Leaves, Placed;
        /// <summary>Its name as a picture, and what that was drawn from.</summary>
        public AvatarTag? Tag;
        public (string Name, int Colour, double Scale, double Wide, bool Muted) TagOf;
        /// <summary>Whom it went over to, from which side, and for how many seconds more.</summary>
        public (string To, int Side, double Left)? Visit;
        /// <summary>The middle of its head as it was drawn last, on the page.</summary>
        public Point? Head;
        /// <summary>The end of its gun in the window, in pixels, once that is up.</summary>
        public Vector2? Muzzle;
        /// <summary>Which way it pointed when the shot left, as an angle of the screen.</summary>
        public double Way;
        /// <summary>What it aims at, on the page.</summary>
        public Point? Target;
        /// <summary>It waves before it goes, once it is up. How much of that is left, in seconds.</summary>
        public bool Bye;
        public double Goes;
        /// <summary>It has only just come, so it jumps up and waves.</summary>
        public bool Hello;
        /// <summary>From 0 to 1, how far it slid down in its chair, asleep.</summary>
        public double Sunk;
        /// <summary>From 0 to 1, how far it is turned to whoever sits in front of the screen.</summary>
        public double Faces;
        /// <summary>From 0 to 1, how far it has come forward to act something out.</summary>
        public double Near;
    }

    private readonly object _lock = new();
    private readonly List<Actor> _actors = [];
    private nint _window;
    private int _width, _height, _hz;
    private Thread? _thread;
    private volatile bool _stop;
    private double _scale = 1;
    private volatile bool _empty = true;
    private volatile byte[]? _photo;
    private volatile bool _photograph;

    /// <summary>The graphics card can't do it, so icons have to do.</summary>
    public static bool Broken { get; private set; }
    internal nint Handle => _window;
    public bool IsOpen => _window != 0;
    /// <summary>Nobody is seen any more.</summary>
    public bool Empty => _empty;
    internal long Pictures, Ticks;

    // ---- Who sits there ----

    private static double Left(int column) => Aside + column * Step;

    /// <summary>The middle of somebody's head, from the lower left corner of a page of 1920 by 1080: to the right, and up.</summary>
    public Point? HeadOf(string id)
    {
        lock (_lock) return _actors.Find(a => a.Who.Id == id && !a.Leaves && !a.Bye) is { } a ? new(Left(a.Column) + Each / 2, Tall * 0.62 - Below + Raised) : null;
    }

    /// <summary>Who is muted, which stands at their name.</summary>
    public Func<string, bool> Silent { get; set; } = _ => false;

    /// <summary>The middle of somebody's head where it is right now, on a page of 1920 by 1080.</summary>
    public Point? FaceOf(string id) { lock (_lock) return IsOpen && !Broken && _actors.Find(a => a.Who.Id == id && !a.Leaves) is { Up: > 0.5 } a ? a.Head : null; }

    /// <summary>Somebody does something to somebody else, and goes over there when that needs it. False when one of the two doesn't sit here.</summary>
    public bool Does(string from, string to, PokeKind kind, int side)
    {
        lock (_lock)
        {
            if (!IsOpen || Broken || _actors.Find(a => a.Who.Id == from && !a.Leaves) is not { } a || _actors.Find(o => o.Who.Id == to && !o.Leaves) is not { } b) return false;
            a.Is.Does(kind, side);
            a.Visit = kind.How == PokeWay.Near ? (to, side, kind.Seconds) : null;
            return true;
        }
    }

    /// <summary>Where a shot leaves somebody's gun on a page of 1920 by 1080, and which way, once the gun points there. From any thread.</summary>
    public (Point At, double Way)? MuzzleOf(string id)
    {
        lock (_lock) return IsOpen && _actors.Find(a => a.Who.Id == id) is { Muzzle: { } m } a ? (OnPage(m), a.Way) : null;
    }

    /// <summary>Somebody points at that place of the page, or fires at it. Arm and gun follow it from wherever they are.</summary>
    public void Aim(string id, Point at, Vector2 way, bool fire) => Tell(id, a => { if (fire) a.Shoot(way); else a.Point(way); }, at);

    /// <summary>What a character acts out has come to one of its cues: who, what, and where the thing and the mouth are on a page of 1920 by 1080. On its own thread.</summary>
    public Action<string, string, Point, Point>? Happens { get; set; }
    private Point OnPage(Vector2 m) => new(m.X / _scale, 1080 - High + m.Y / _scale);

    /// <summary>Somebody acts out an emoji. False when they don't sit here.</summary>
    public bool Plays(string id, string emoji) { lock (_lock) { if (!IsOpen || Broken || _actors.Find(a => a.Who.Id == id && !a.Leaves) is not { } a) return false; a.Is.Tells = true; a.Is.Feel(emoji); return true; } }

    /// <summary>Where they sit now, for the mouse, on a page of 1920 by 1080.</summary>
    public List<(string Id, Rect At)> Places()
    {
        lock (_lock) return !IsOpen ? [] : [.. _actors.Where(a => !a.Leaves && a.Up > 0.6).Select(a => (a.Who.Id, new Rect(a.X + 10, 1080 - Tall + Below + 4 - Raised, Each - 20, Tall - Below - 4 + Raised)))];
    }

    /// <summary>Where what they say begins. It stays over the buttons.</summary>
    public double Top => (Behind ? Room : 0) + Tall - Below + Raised;

    /// <summary>These are in the party now. Whoever is new comes up from below, and whoever left waves if they are awake, and goes down again.</summary>
    public void Seat(IReadOnlyList<Person> people, Func<string, AvatarAct> act)
    {
        lock (_lock)
        {
            var room = PartyFaces.Most - people.Count;
            foreach (var a in _actors.Where(a => !a.Leaves && people.All(p => p.Id != a.Who.Id)))
            {
                if (--room < 0 || a.Is.Act == AvatarAct.Away) a.Leaves = true;
                else if (!a.Bye) (a.Bye, a.Goes) = (true, 0);
            }
            for (var i = 0; i < people.Count; i++)
            {
                var p = people[i];
                var id = Avatar.IdOf(p.Avatar, p.Face);
                var a = _actors.Find(a => a.Who.Id == p.Id && a.Is.Id == id && a.Is.Colour == p.Colour);
                if (a is null)
                {
                    var before = _actors.Find(a => a.Who.Id == p.Id);
                    if (before is not null) _actors.Remove(before);
                    _actors.Add(a = new() { Who = p, Is = new(Avatar.LookOf(p), p.Colour) { Screen = new(0.75f, 0.5f) }, Up = before?.Up ?? 0 });
                }
                (a.Who, a.Leaves, a.Bye, a.Is.Act) = (p, false, false, act(p.Id));
                a.Is.Wear(Avatar.LookOf(p)); // Everybody sees it change.
            }
            // Whoever still waves keeps their place among the others, who only then close the gap.
            var row = people.Select(p => _actors.Find(a => a.Who.Id == p.Id)!).ToList();
            foreach (var a in _actors.Where(a => a.Bye && !a.Leaves).OrderBy(a => a.Column)) row.Insert(Math.Min(a.Column, row.Count), a);
            Row(row);
            Write();
        }
    }

    /// <summary>Draws the names that are not drawn yet at this size.</summary>
    private void Write()
    {
        var row = _actors.Where(a => !a.Leaves).OrderBy(a => a.Column).ToList();
        var wide = PartySeats.Names([.. row.Select(a => PartyTag.Wants(a.Who.Name, _scale, Silent(a.Who.Id)))], Step, Left(0) + Each / 2);
        for (var i = 0; i < row.Count; i++)
            if (row[i] is var a && (a.Who.Name, a.Who.Colour, _scale, wide[i], Silent(a.Who.Id)) is var of && (a.Tag is null || a.TagOf != of)) (a.Tag, a.TagOf) = (PartyTag.Draw(a.Who.Name, a.Who.Colour, _scale, wide[i], of.Item5), of);
    }

    private static void Row(List<Actor> row)
    {
        for (var i = 0; i < row.Count; i++)
        {
            row[i].Column = i;
            if (!row[i].Placed) (row[i].X, row[i].Placed) = (Left(i), true);
        }
    }

    /// <summary>Somebody has only just joined.</summary>
    public void Greet(string id) { lock (_lock) if (_actors.Find(a => a.Who.Id == id) is { } a) a.Hello = true; }

    /// <summary>All go down, and the window goes when nobody is seen any more.</summary>
    public void Leave() { lock (_lock) foreach (var a in _actors) a.Leaves = true; }

    public void Tell(string id, Action<Avatar> what, Point? target = null)
    {
        lock (_lock)
        {
            if (_actors.Find(a => a.Who.Id == id) is not { } a) return;
            what(a.Is);
            if (target is not null || !a.Is.AimsAt) a.Target = target;
            if (a.Is.Loaded) a.Muzzle = null; // The one from before is not for this shot.
        }
    }

    /// <summary>Turns the gun to what is aimed at, from where its barrel is now.</summary>
    private void Follow(Actor a, in AvatarShot shot)
    {
        if (a.Target is not { } t || !a.Is.AimsAt) return;
        var from = AvatarPainter.Seen(shot, a.Is.HasGun ? Vector3.Transform(Avatar.GunStart, a.Is.Bones[Bone.Pad]) : a.Is.GunArm);
        var way = new Vector2((float)(t.X * _scale) - from.X, from.Y - (float)((t.Y - 1080 + High) * _scale));
        if (way.Length() > 60 * _scale) a.Is.Toward(way);
    }
    public void Tell(Func<string, AvatarAct> act) { lock (_lock) foreach (var a in _actors) if (!a.Bye) a.Is.Act = act(a.Who.Id); }

    // ---- Its window ----

    /// <param name="x">In pixels of the screen, as all here.</param>
    /// <param name="scale">Pixels for each one of a page of 1920 by 1080.</param>
    /// <param name="over">A window of the owner that they stay in front of, or 0.</param>
    public void ShowAt(nint owner, int x, int y, double scale, int hz, nint over = 0)
    {
        if (Broken) return;
        var (w, h) = ((int)Math.Round(Wide * scale), (int)Math.Round(High * scale));
        if (_window != 0 && (_width, _height, _hz) != (w, h, hz)) Close();
        if (_window == 0)
        {
            (_width, _height, _scale, _hz) = (w, h, scale, hz);
            // Clicks go through it, it never takes the keyboard, and it has no picture of its own for Windows to keep.
            _window = CreateWindowExW(0x08000000 | 0x80 | 0x20 | 0x80000 | 0x200000, "Static", null, 0x80000000, x, y, w, h, owner, 0, 0, 0);
            lock (_lock) Write();
            if (_window == 0) { VlcEngine.Log($"characters: no window, {Marshal.GetLastWin32Error()}"); Broken = true; return; }
            SetLayeredWindowAttributes(_window, 0, 255, 2);
            (_stop, _empty) = (false, false);
            var window = _window;
            _thread = new Thread(() => Work(window)) { IsBackground = true, Name = "Characters", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }
        // Right above the film, or the shade behind its buttons, and below everything else that belongs to it.
        var next = GetWindow(over == 0 ? owner : over, 3);
        while (next == _window && next != 0) next = GetWindow(next, 3);
        SetWindowPos(_window, next, x, y, w, h, 0x10 | 0x40);
    }

    public void Close()
    {
        if (_window == 0) return;
        _stop = true;
        _thread?.Join(1000);
        DestroyWindow(_window);
        (_window, _thread, _empty) = (0, null, true);
        lock (_lock) foreach (var a in _actors.ToList()) { if (a.Leaves) _actors.Remove(a); else a.Up = a.Speed = 0; }
    }

    public void Dispose() => Close();

    /// <summary>What is on it, for a check.</summary>
    internal (byte[] Bytes, int Width, int Height)? Photo()
    {
        if (!IsOpen) return null;
        (_photo, _photograph) = (null, true);
        for (var i = 0; i < 50 && _photo is null; i++) Thread.Sleep(10);
        return _photo is { } p ? (p, _width, _height) : null;
    }

    // ---- Its thread ----

    private void Work(nint window)
    {
        nint chain = 0, device = 0, target = 0, visual = 0, back = 0;
        AvatarPainter? painter = null;
        try
        {
            if (AvatarPainter.OwnDevice() is not { } own) throw new COMException("No Direct3D 11.");
            painter = new(own.Device, own.Context);
            Marshal.Release(own.Context);
            Marshal.Release(own.Device);
            nint p, dxgi = As(own.Device, "77db970f-6276-48ba-ba28-070143b4392c"), adapter = 0, factory = 0; // IDXGIDevice1
            try
            {
                ((delegate* unmanaged<nint, int, int>)At(dxgi, 10))(dxgi, -5); // The film goes first.
                Check(((delegate* unmanaged<nint, uint, int>)At(dxgi, 12))(dxgi, 1));
                Check(((delegate* unmanaged<nint, nint*, int>)At(dxgi, 7))(dxgi, &p)); adapter = p;
                var two = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); // IDXGIFactory2
                Check(((delegate* unmanaged<nint, Guid*, nint*, int>)At(adapter, 6))(adapter, &two, &p)); factory = p;
                var d = new ChainDesc { Width = (uint)_width, Height = (uint)_height, Format = 87, Samples = 1, Usage = 0x20, Buffers = 2, Effect = 3, Alpha = 1 };
                Check(((delegate* unmanaged<nint, nint, ChainDesc*, nint, nint*, int>)At(factory, 24))(factory, own.Device, &d, 0, &p)); chain = p;
                var composition = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"); // IDCompositionDevice
                Check(DCompositionCreateDevice(dxgi, in composition, out device));
            }
            finally { foreach (var x in new[] { dxgi, adapter, factory }) if (x != 0) Marshal.Release(x); }
            var texture = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
            Check(((delegate* unmanaged<nint, uint, Guid*, nint*, int>)At(chain, 9))(chain, 0, &texture, &p)); back = p;
            Check(((delegate* unmanaged<nint, nint, int, nint*, int>)At(device, 6))(device, window, 1, &p)); target = p;
            Check(((delegate* unmanaged<nint, nint*, int>)At(device, 7))(device, &p)); visual = p;
            Check(((delegate* unmanaged<nint, nint, int>)At(visual, 15))(visual, chain));
            Check(((delegate* unmanaged<nint, nint, int>)At(target, 3))(target, visual));
            Check(((delegate* unmanaged<nint, int>)At(device, 3))(device));

            var before = Stopwatch.GetTimestamp();
            var (shots, front, tags) = (new List<AvatarShot>(), new List<Actor>(), new List<(AvatarTag, int, int, float)>());
            while (!_stop)
            {
                var now = Stopwatch.GetTimestamp();
                var gone = Math.Min(0.1, (now - before) / (double)Stopwatch.Frequency);
                before = now;
                bool lively, any;
                List<(string, List<string>, Point, Point)>? did = null;
                lock (_lock)
                {
                    // Nobody begins with a thing in their hands before they can be seen.
                    foreach (var a in _actors) a.Is.Holds = a.Up < 0.75 && !a.Leaves;
                    lively = Move(gone);
                    any = _actors.Count > 0;
                    shots.Clear();
                    front.Clear();
                    front.AddRange(_actors.OrderByDescending(a => a.Visit is not null).ThenByDescending(a => a.Near));
                    foreach (var a in front)
                    {
                        var by = 1 + (Larger - 1) * a.Near;
                        shots.Add(new(a.Is, (int)Math.Round(Math.Max(Math.Min(a.X, 6), a.X - Each * (by - 1) / 2) * _scale), (int)Math.Round((High + (Below - Tall + (1 - a.Up) * Tall) * by - Lift * _named * a.Up) * _scale), (int)(Each * by * _scale), (int)(Tall * by * _scale), AvatarFrame.Whole, Turn * (float)(1 - a.Faces), 0.45f) { Behind = a.Near < 0.01 ? 3 : Math.Min(shots.Count, 2) });
                    }
                    for (var i = 0; i < front.Count; i++) if (front[i].Target is not null && AvatarPainter.Made(front[i].Is)) Follow(front[i], shots[i]);
                    tags.Clear();
                    if (_named > 0.004)
                        foreach (var a in _actors)
                            if (a.Tag is { } tag && a.Up > 0.05 && AvatarPainter.Made(a.Is))
                            {
                                var there = Math.Clamp(a.Up / 0.8, 0, 1) * _named; // Whoever sleeps sits lower, but not their name.
                                tags.Add((tag, (int)Math.Round(Math.Max(2, a.X + Each / 2 - tag.W / _scale / 2) * _scale), _height - tag.H - (int)Math.Round((PartyTag.Under - (1 - there) * Lift) * _scale), (float)there));
                            }
                    if (!painter.Draw(shots, _width, _height, now / (double)Stopwatch.Frequency))
                        foreach (var a in _actors) if (!AvatarPainter.Made(a.Is)) a.Up = a.Speed = 0; // It comes up when it is made.
                    for (var i = 0; i < front.Count; i++) front[i].Head = OnPage(AvatarPainter.Seen(shots[i], Vector3.Transform(Vector3.Zero, front[i].Is.Bones[Bone.Head])));
                    for (var i = 0; i < front.Count; i++) 
                    {
                        // Taken as the shot leaves, for the kick after it moves the gun.
                        var a = front[i];
                        if (!a.Is.Aims || a.Is.Loaded || a.Up <= 0.7) a.Muzzle = null;
                        else if (a.Muzzle is null) (a.Muzzle, a.Way) = (AvatarPainter.Muzzle(shots[i]), AvatarPainter.Points(shots[i]));
                    }
                    for (var i = 0; i < front.Count; i++)
                        if (front[i].Is.Happened() is { Count: > 0 } what) (did ??= []).Add((front[i].Who.Id, what, OnPage(AvatarPainter.Seen(shots[i], front[i].Is.ThingEnd)), OnPage(AvatarPainter.Seen(shots[i], front[i].Is.MouthEnd))));
                }
                if (did is not null) foreach (var (who, what, thing, mouth) in did) foreach (var one in what) Happens?.Invoke(who, one, thing, mouth);
                painter.Lay(tags);
                if (_behind > 0.004 || _faint > 0.004)
                    painter.Cut([.. _before.Select(b => ((float)((b.X - Margin) * _scale), (float)((b.Y - 1080 + High - Margin) * _scale), (float)((b.Wide + 2 * Margin) * _scale), (float)((b.High + 2 * Margin) * _scale), (float)((b.Round + Margin) * _scale)))],
                        (float)(_behind * Clear), (float)(1 - Dark * _behind), (float)(1 - Thin * _faint));
                var context = own.Context;
                ((delegate* unmanaged<nint, nint, nint, void>)At(context, 47))(context, back, painter.Flat);
                (Pictures, Ticks) = (Pictures + 1, Ticks + Stopwatch.GetTimestamp() - now);
                if (_photograph) { var b = new byte[_width * _height * 4]; if (painter.Read(b)) (_photo, _photograph) = (b, false); }
                // Windows sets the pace, so each is seen for as long as the one before.
                var wait = Math.Clamp((int)Math.Round((double)_hz / (lively ? Lively : Calm)), 1, 4);
                Check(((delegate* unmanaged<nint, uint, uint, int>)At(chain, 8))(chain, (uint)wait, 0));
                _empty = !any;
                // A window that can't be seen is not waited for.
                var least = 1000.0 / Lively / 2 - Stopwatch.GetElapsedTime(now).TotalMilliseconds;
                if (least > 1 || !any) Thread.Sleep(any ? (int)least : 100);
            }
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or NotSupportedException)
        {
            VlcEngine.Log("characters: " + e.Message);
            if (++_failed > 2) Broken = true; // Once can be a new driver.
            _empty = true;
        }
        finally
        {
            if (target != 0) ((delegate* unmanaged<nint, nint, int>)At(target, 3))(target, 0);
            if (device != 0) ((delegate* unmanaged<nint, int>)At(device, 3))(device);
            foreach (var p in new[] { visual, target, device, back, chain }) if (p != 0) Marshal.Release(p);
            painter?.Dispose();
        }
    }
    private static int _failed;

    /// <summary>Everybody to their place. True when it should be smooth, because something moves far.</summary>
    private bool Move(double gone)
    {
        static double To(double now, bool on, double gone) => Math.Abs((on ? 1 : 0) - now) < 0.004 ? on ? 1 : 0 : (on ? 1 : 0) + (now - (on ? 1 : 0)) * Math.Exp(-14 * gone);
        (_behind, _faint, _named) = (To(_behind, Behind, gone), To(_faint, Faint, gone), To(_named, Names, gone));
        var lively = _named is > 0 and < 1 || _behind is > 0 and < 1 || _faint is > 0 and < 1 || Environment.TickCount64 - _moved < 300;
        for (var i = _actors.Count - 1; i >= 0; i--)
        {
            var a = _actors[i];
            if (a.Hello && AvatarPainter.Made(a.Is)) { a.Hello = false; if (a.Up < 0.5) a.Speed = 7; a.Is.Feel(Wave); }
            if (a.Bye && !a.Leaves && a.Up > 0.8)
            {
                if (a.Goes == 0) { a.Goes = ByeFor + 0.18 * _actors.Count(o => o != a && o.Goes > 0); a.Is.Act = AvatarAct.Idle; a.Is.Feel(Wave); }
                if ((a.Goes -= gone) <= 0) { (a.Leaves, a.Goes) = (true, 0); Row([.. _actors.Where(o => !o.Leaves).OrderBy(o => o.Column)]); }
            }
            var sunk = !a.Leaves && a.Is.Act == AvatarAct.Away ? 1 : 0;
            a.Sunk = sunk + (a.Sunk - sunk) * Math.Exp(-(sunk == 1 ? 1.1 : 6) * gone);
            var faces = a.Is.Waves || a.Is.Act == AvatarAct.Idle ? 1 : 0; // There is no film to look at.
            a.Faces = faces + (a.Faces - faces) * Math.Exp(-9 * gone);
            var near = a.Is.Poking ? 0.4 : a.Is.Thing is not null ? 1 : 0;
            a.Near = near + (a.Near - near) * Math.Exp(-7 * gone);
            for (var left = gone; left > 0; left -= 0.008)
            {
                var dt = Math.Min(left, 0.008);
                a.Speed += (((a.Leaves ? -0.1 : 1 - 0.13 * a.Sunk) - a.Up) * 130 - a.Speed * 17) * dt;
                a.Up += a.Speed * dt;
            }
            var to = Left(a.Column);
            if (a.Visit is { } visit)
            {
                var host = _actors.Find(o => o.Who.Id == visit.To);
                a.Visit = host is null || visit.Left <= gone ? null : visit with { Left = visit.Left - gone };
                if (host is not null && visit.Left > 0.5) to = host.X - visit.Side * Beside;
            }
            a.X = to + (a.X - to) * Math.Exp(-9 * gone);
            lively |= a.Leaves || Math.Abs(a.Speed) > 0.01 || Math.Abs(a.X - to) > 0.5 || a.Is.Moved;
            if (a.Leaves && a.Up < 0) _actors.RemoveAt(i);
        }
        return lively;
    }

    private static nint As(nint p, string id) { var guid = new Guid(id); Check(Marshal.QueryInterface(p, in guid, out var other)); return other; }
    private static nint At(nint p, int slot) => (*(nint**)p)[slot];
    private static void Check(int hr) { if (hr < 0) throw new COMException($"Direct3D 0x{hr:X8}", hr); }

    private struct ChainDesc { public uint Width, Height, Format; public int Stereo; public uint Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }
    [DllImport("dcomp")] private static extern int DCompositionCreateDevice(nint dxgi, in Guid id, out nint device);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint more, string kind, string? name, uint style, int x, int y, int w, int h, nint owner, nint menu, nint module, nint data);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32")] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32")] private static extern nint GetWindow(nint window, uint which);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
