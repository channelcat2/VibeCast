using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SDL;
using VibeCast.Core;
using static SDL.SDL3;

namespace VibeCast;

/// <summary>A game controller that is connected.</summary>
/// <param name="Kind">The same for every controller of this kind.</param>
/// <param name="Own">What it says it is.</param>
public sealed record PadInfo(uint Id, string Name, string Kind, PadStyle Own)
{
    /// <summary>What it is: what somebody said in the settings, or else what it says itself.</summary>
    public PadStyle Style => PadLooks.Of(Kind, Own);
    /// <summary>It may be an adapter, and nobody has said yet what is behind it.</summary>
    public bool Unsure => !PadLooks.Chosen(Kind) && PadIds.MayBeAdapter(Kind);
}

/// <summary>
/// Reads game controllers, to move through VibeCast with them. On a thread of its own, and only while VibeCast is in front: other programs get them
/// back at once. Plugins that read controllers themselves use the same copy of SDL, see <see cref="PluginContext"/>.
/// </summary>
public sealed unsafe class Controllers : IDisposable
{
    private readonly Func<bool> _front;
    /// <summary>A game started from VibeCast is in front. Only the logo button is listened to then, and the rest is the game's.</summary>
    public Func<bool> Listens { get; init; } = () => false;
    /// <summary>
    /// A game is on its way to the front, or has just gone. The controllers stay open for that moment, and nothing on them means anything here. Letting go of
    /// them and looking for them again can take seconds, and what is held would count as pressed once more when they are back.
    /// </summary>
    public Func<bool> Between { get; init; } = () => false;
    /// <summary>Something on a controller is held. On any thread.</summary>
    public bool Holding => _holding;
    private volatile bool _holding, _logoHeld;
    /// <summary>The button with the logo is down on one of them.</summary>
    public bool LogoHeld => _logoHeld || _logo.Held;
    /// <summary>How far the left stick is that is moved most, and the cross as directions. Down and right are more than 0. On any thread.</summary>
    public Vector2 Stick => new(Volatile.Read(ref _stickX), Volatile.Read(ref _stickY));
    public Vector2 Cross => new(Volatile.Read(ref _crossX), Volatile.Read(ref _crossY));
    /// <summary>One of the buttons is held that fire. On any thread.</summary>
    public bool Fires => _fires;
    private volatile bool _fires;
    internal const uint FireButtons = 1u << (int)PadButton.South | 1u << (int)PadButton.LeftShoulder | 1u << (int)PadButton.RightShoulder | 1u << (int)PadButton.LeftTrigger | 1u << (int)PadButton.RightTrigger;
    private float _stickX, _stickY, _crossX, _crossY;
    /// <summary>The page in front takes <see cref="Stick"/> as it is, so the left stick presses no directions. The cross still does.</summary>
    public volatile bool StickFree;
    private readonly Action<PadInfo, PadButton> _press;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly ManualResetEventSlim _stop = new();
    private readonly Dictionary<uint, Open> _open = [];
    private Thread? _thread;
    private readonly LogoButton _logo;
    private long _logoAt;

    private sealed class Open(nint pad, PadInfo info)
    {
        public SDL_Gamepad* Pad => (SDL_Gamepad*)pad;
        public PadInfo Info => info;
        public PadPresses Presses { get; } = new();
        public uint Held;
        /// <summary>It was read for the logo button alone, the last time.</summary>
        public bool Listened, Logo;
    }

    /// <summary>Those that are connected now, while VibeCast is in front.</summary>
    public IReadOnlyList<PadInfo> All { get; private set; } = [];
    /// <summary>One came or went. On the interface thread.</summary>
    public event Action? Changed;
    /// <summary>What one holds now, a bit for each <see cref="PadButton"/>. On the interface thread, whenever it changes.</summary>
    public event Action<PadInfo, uint>? Held;
    /// <summary>The page that shows the controllers is open, so they are read even when they don't move through VibeCast.</summary>
    public volatile bool Shown;
    /// <summary>The right stick, and how much more the right trigger is held than the left one, from -1 to 1. Of whichever controller is moved, while VibeCast is in front.</summary>
    internal static (float X, float Y, float Zoom) Right { get { lock (RightLock) return _right; } private set { lock (RightLock) _right = value; } }
    private static (float, float, float) _right;
    private static readonly Lock RightLock = new();

    /// <summary>Lets the controllers shake, for something that is felt in a game of VibeCast.</summary>
    /// <param name="much">From 0 to 1.</param>
    public static void Shake(float much, int ms) { lock (RightLock) if (_shake is not { } s || much > s.Much) _shake = (Math.Clamp(much, 0, 1), ms); }
    private static (float Much, int Ms)? _shake;
    /// <summary>Their buttons are being tried, and do nothing else.</summary>
    public bool Trying { get; set; }

    /// <param name="press">Gets every press, on the interface thread.</param>
    public Controllers(Func<bool> front, Action<PadInfo, PadButton> press) => (_front, _press, _logo) = (front, press, new(OnLogo));

    public void Start()
    {
        // It only looks at what is held at that moment, so a short tap is lost when a busy PC lets it wait: on 2026-12-27 it came up to 125 ms late. It sleeps nearly all the time.
        _thread = new Thread(Watch) { IsBackground = true, Name = "Controllers of VibeCast", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    /// <summary>
    /// The logo button, as Windows tells it. SDL usually hears it too, but not from every controller, so whoever comes first counts and the other one
    /// is the same press.
    /// </summary>
    private void OnLogo()
    {
        if (_stop.IsSet || !_front() && !Listens()) return; // Asked right now. A moment later another program that hears the button may be in front.
        LogoDown?.Invoke();
        _ui.BeginInvoke(() => { if (!_stop.IsSet && All.FirstOrDefault() is { } pad) Logo(pad); });
    }

    /// <summary>The logo button goes down while VibeCast is in front, or a game over it. Comes at once, on the thread that heard it.</summary>
    public Action? LogoDown { get; set; }

    private void Logo(PadInfo pad)
    {
        var now = Environment.TickCount64;
        if (now - _logoAt < 250) return;
        _logoAt = now;
        _press(pad, PadButton.Guide);
    }

    /// <summary>Asks for the logo button beside the reading of the controllers, and writes down when Windows takes long or refuses.</summary>
    private static void Tell(LogoButton logo)
    {
        var asked = Environment.TickCount64;
        var start = logo.Start();
        _ = start.ContinueWith(t => InputLog.Note(t.IsFaulted ? $"Controllers: logo button failed, {t.Exception.GetBaseException().GetType().Name}" : $"Controllers: logo button {logo.Status}, after {Environment.TickCount64 - asked} ms"), TaskScheduler.Default);
        _ = Task.Delay(5000).ContinueWith(_ => { if (!start.IsCompleted) InputLog.Note("Controllers: Windows doesn't answer about the logo button"); }, TaskScheduler.Default);
    }

    private const int LongMs = 1000, LateMs = 80;
    /// <summary>Writes down when SDL or Windows held up the reading of the controllers.</summary>
    private static void Took(string what, long since)
    {
        if (Environment.TickCount64 - since is var ms && ms > LongMs) InputLog.Note($"Controllers: {what} took {ms} ms");
    }

    private readonly HashSet<uint> _refused = [];
    private readonly SecondEar _ear = new();
    private readonly WindowsPads _windows = new();
    private readonly PadPresses _unheard = new();
    private bool _earAway = true;
    private int _queued;
    private static readonly PadInfo Unknown = new(0, "Controller", "windows", PadStyle.Xbox);

    /// <summary>A press goes to the interface.</summary>
    private void Send(PadInfo pad, PadButton b)
    {
        var logo = b == PadButton.Guide && _front();
        if (logo) LogoDown?.Invoke();
        Interlocked.Increment(ref _queued);
        _ui.BeginInvoke(() =>
        {
            Interlocked.Decrement(ref _queued);
            if (_stop.IsSet || !logo && !_front()) return;
            if (b == PadButton.Guide) Logo(pad); else _press(pad, b);
        });
    }

    /// <summary>What Windows says is held, when SDL does not hear it.</summary>
    /// <param name="own">What SDL says.</param>
    private void Compare(uint own)
    {
        var windows = _windows.Held();
        if (_earAway) { (_earAway, _) = (false, _unheard.Next(default, 0)); _ear.Skip(windows); return; }
        var was = _ear.Deaf;
        var missing = _ear.Next(own, windows, Environment.TickCount64);
        if (_ear.Deaf != was) InputLog.Note(was ? "Controllers: SDL hears them again" : $"Controllers: A PRESS WAS HEARD ONLY BY WINDOWS, which counts from now on. SDL has {(_open.Count == 0 ? "none" : string.Join(", ", _open.Values.Select(o => o.Info.Name)))}, logo button {_logo.Status}");
        foreach (var b in _unheard.Next(new(missing), Environment.TickCount64, behind: Volatile.Read(ref _queued) > 0)) Send(_open.Values.FirstOrDefault()?.Info ?? Unknown, b);
    }

    private void Watch()
    {
        try
        {
            SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1"); // There is no window of SDL's own to be in front.
            SDL_SetHint("SDL_JOYSTICK_THREAD"u8, "1"u8);
            Tell(_logo);
            if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD)) { PluginManager.Log("controllers", $"can't be read: {SDL_GetError()}"); InputLog.Note("Controllers: can't be read"); return; }
            InputLog.Note("Controllers: read from now on");
            var looked = 0L;
            var wasFree = false;
            var (turn, told) = (0L, 0L); // Since the last look at them.
            while (!_stop.IsSet)
            {
                if (turn != 0 && Environment.TickCount64 is var now && now - turn > LateMs && now - told > 60_000) { told = now; InputLog.Note($"Controllers: looked at them {now - turn} ms after the last time, so a short tap may be lost"); }
                var front = _front();
                var hears = !front && Listens();
                var listens = hears || !front && Between();
                if (Environment.TickCount64 - looked > 400 || !front && !listens && _open.Count > 0) { looked = Environment.TickCount64; Look(front || listens, listens); Took("looking for them", looked); }
                if (_open.Count > 0)
                {
                    var began = Environment.TickCount64;
                    SDL_UpdateGamepads();
                    Took("reading them", began);
                    var (holding, logoHeld, fires, all) = (false, false, false, 0u);
                    var free = StickFree;
                    (float Much, int Ms)? shake;
                    lock (RightLock) (shake, _shake) = (_shake, null);
                    if (shake is { } sh && front && !Trying) foreach (var o in _open.Values) SDL_RumbleGamepad(o.Pad, (ushort)(sh.Much * sh.Much * 52000), (ushort)(sh.Much * 42000), (uint)sh.Ms);
                    (float X, float Y, float Zoom) right = default;
                    var (stick, cross) = (Vector2.Zero, Vector2.Zero);
                    foreach (var o in _open.Values)
                    {
                        var state = Read(o.Pad);
                        if (front && !Trying && Aside(o.Pad) is var aside && aside != default) right = aside;
                        holding |= state.Buttons != 0;
                        all |= state.Buttons | PadPresses.Tilt(state.X, state.Y);
                        fires |= !listens && (state.Buttons & FireButtons) != 0;
                        logoHeld |= (state.Buttons & 1u << (int)PadButton.Guide) != 0;
                        if (new Vector2(state.X, state.Y) is var tilt && tilt.LengthSquared() > stick.LengthSquared()) stick = tilt;
                        float Down(PadButton b) => (state.Buttons & 1u << (int)b) != 0 ? 1 : 0;
                        if (new Vector2(Down(PadButton.Right) - Down(PadButton.Left), Down(PadButton.Down) - Down(PadButton.Up)) is var way && way != default) cross = way;
                        if (listens)
                        {
                            var logo = (state.Buttons & 1u << (int)PadButton.Guide) != 0;
                            if (logo && !o.Logo && o.Listened && hears) // Held from before, it was meant for something else.
                            {
                                LogoDown?.Invoke();
                                _ui.BeginInvoke(() => { if (!_stop.IsSet) Logo(o.Info); });
                            }
                            (o.Listened, o.Logo) = (true, logo);
                            continue;
                        }
                        if (o.Listened) { o.Presses.Next(state, Environment.TickCount64, false); o.Listened = false; } // What is held was meant for the game.
                        if (state.Buttons != o.Held)
                        {
                            var held = o.Held = state.Buttons;
                            if (Shown) _ui.BeginInvoke(() => Held?.Invoke(o.Info, held));
                        }
                        // A stick that is still held from walking means nothing in the menu that has come up.
                        if (wasFree && !free && Math.Max(Math.Abs(state.X), Math.Abs(state.Y)) > 0.3f) o.Presses.Next(state, Environment.TickCount64, false);
                        foreach (var b in o.Presses.Next(free ? state with { X = 0, Y = 0 } : state, Environment.TickCount64, behind: Volatile.Read(ref _queued) > 0)) Send(o.Info, b);
                    }
                    wasFree = free;
                    (_holding, _logoHeld, _fires) = (holding, logoHeld, fires);
                    Right = right;
                    if (listens) (stick, cross) = (default, default); // Those are the game's.
                    (_stickX, _stickY, _crossX, _crossY) = (stick.X, stick.Y, cross.X, cross.Y);
                    if (front) Compare(all);
                }
                else
                {
                    (Right, _logoHeld, _fires) = (default, false, false);
                    if (front) Compare(0);
                }
                if (!front) _earAway = true;
                turn = _open.Count > 0 ? Environment.TickCount64 : 0;
                _stop.Wait(_open.Count == 0 && !(front && _windows.Any) ? 250 : 12); // A tap on the button is short, also while a game is on.
            }
        }
        catch (Exception e) when (e is DllNotFoundException or SEHException or EntryPointNotFoundException) { PluginManager.Log("controllers", $"stopped: {e}"); InputLog.Note("Controllers: stopped with an error"); return; }
        Look(false);
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
    }

    private static (float X, float Y, float Zoom) Aside(SDL_Gamepad* pad)
    {
        // A stick never rests exactly in the middle.
        static float Free(float v) => MathF.Abs(v) < 0.18f ? 0 : (v - MathF.CopySign(0.18f, v)) / 0.82f;
        float Of(SDL_GamepadAxis a) => Free(SDL_GetGamepadAxis(pad, a) / 32767f);
        return (Of(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX), Of(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY), Of(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) - Of(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER));
    }

    private static PadState Read(SDL_Gamepad* pad)
    {
        var held = 0u;
        for (var i = 0; i <= (int)PadButton.Right; i++) if (SDL_GetGamepadButton(pad, (SDL_GamepadButton)i)) held |= 1u << i;
        if (SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER) > 16000) held |= 1u << (int)PadButton.LeftTrigger;
        if (SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) > 16000) held |= 1u << (int)PadButton.RightTrigger;
        return new(held, SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX) / 32767f, SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY) / 32767f);
    }

    /// <summary>Opens the controllers that came, and lets go of those that left. Of all of them, while VibeCast is not in front.</summary>
    /// <param name="logo">Only for the logo button. A Switch controller is told how to work when it is opened, so a game keeps that to itself.</param>
    private void Look(bool front, bool logo = false)
    {
        var here = new HashSet<uint>();
        if (front)
        {
            SDL_UpdateGamepads();
            int n;
            var ids = SDL_GetGamepads(&n);
            if (ids is not null) { for (var i = 0; i < n; i++) here.Add((uint)ids[i]); SDL_free(ids); }
        }
        if (logo) foreach (var o in _open.Values) if (o.Info.Own == PadStyle.Switch) here.Remove(o.Info.Id);
        var changed = false;
        foreach (var gone in _open.Keys.Where(id => !here.Contains(id)).ToList()) { SDL_CloseGamepad(_open[gone].Pad); _open.Remove(gone); changed = true; }
        foreach (var id in here.Where(id => !_open.ContainsKey(id)))
        {
            if (logo && StyleOf(SDL_GetGamepadTypeForID((SDL_JoystickID)id)) == PadStyle.Switch) continue;
            var pad = SDL_OpenGamepad((SDL_JoystickID)id);
            if (pad is null) { if (_refused.Add(id)) InputLog.Note($"Controllers: one can't be opened, {SDL_GetError()}"); continue; }
            var guid = SDL_GetJoystickGUID(SDL_GetGamepadJoystick(pad));
            var o = new Open((nint)pad, new(id, SDL_GetGamepadName(pad) ?? "Controller", Convert.ToHexString(new ReadOnlySpan<byte>(&guid, 16)), StyleOf(SDL_GetGamepadType(pad))));
            o.Presses.Next(Read(pad), Environment.TickCount64, false); // What is held while VibeCast comes to the front was meant for something else.
            _open[id] = o;
            changed = true;
        }
        if (!changed) return;
        All = [.. _open.Values.Select(o => o.Info)];
        if (front) InputLog.Note($"Controllers: {(All.Count == 0 ? "none" : string.Join(", ", All.Select(p => $"{p.Name} ({p.Own})")))}"); // Not each time another window comes to the front.
        _ui.BeginInvoke(() => Changed?.Invoke());
    }

    /// <summary>
    /// What Windows and SDL say about every controller, for finding out what an adapter gives away. It only asks, and sends nothing to a controller.
    /// Serial numbers are left out.
    /// </summary>
    public string Report()
    {
        var all = new System.Text.StringBuilder($"VibeCast {Updates.Version}, Windows {Environment.OSVersion.Version}, SDL {SDL_GetVersion()}").AppendLine();
        int n;
        var ids = SDL_GetJoysticks(&n);
        all.AppendLine($"Controllers: {(ids is null ? 0 : n)}");
        for (var i = 0; ids is not null && i < n; i++)
        {
            var id = ids[i];
            var guid = SDL_GetJoystickGUIDForID(id);
            all.AppendLine($"- {SDL_GetJoystickNameForID(id)}: {(int)SDL_GetJoystickVendorForID(id):X4}:{(int)SDL_GetJoystickProductForID(id):X4} version {(int)SDL_GetJoystickProductVersionForID(id):X4}, "
                + $"{Convert.ToHexString(new ReadOnlySpan<byte>(&guid, 16))}, {SDL_GetGamepadTypeForID(id)}, really {SDL_GetRealGamepadTypeForID(id)}");
            var pad = SDL_GetGamepadFromID(id); // Only one that is open already.
            if (pad is null) continue;
            all.AppendLine($"  firmware {(int)SDL_GetGamepadFirmwareVersion(pad):X4}, touchpads {SDL_GetNumGamepadTouchpads(pad)}, gyro {(bool)SDL_GamepadHasSensor(pad, SDL_SensorType.SDL_SENSOR_GYRO)}, "
                + $"axes {SDL_GetNumJoystickAxes(SDL_GetGamepadJoystick(pad))}, buttons {SDL_GetNumJoystickButtons(SDL_GetGamepadJoystick(pad))}, hats {SDL_GetNumJoystickHats(SDL_GetGamepadJoystick(pad))}");
        }
        if (ids is not null) SDL_free(ids);
        all.AppendLine($"Logo button: {_logo.Status}. Game Bar opens with it: {(GameBar.IsOff ? "no" : "yes")}");
        all.AppendLine("Everything from 8BitDo that Windows lists:");
        if (SDL_hid_init() == 0)
        {
            var first = SDL_hid_enumerate(0x2DC8, 0);
            for (var d = first; d is not null; d = d->next)
                all.AppendLine($"- {(int)d->vendor_id:X4}:{(int)d->product_id:X4} release {(int)d->release_number:X4}, interface {d->interface_number}, use {(int)d->usage_page:X4}/{(int)d->usage:X4}, "
                    + $"“{Marshal.PtrToStringUni((nint)d->manufacturer_string)}” “{Marshal.PtrToStringUni((nint)d->product_string)}”");
            SDL_hid_free_enumeration(first);
            SDL_hid_exit();
        }
        return all.ToString();
    }

    private static PadStyle StyleOf(SDL_GamepadType t) => t switch
    {
        SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOX360 => PadStyle.Xbox360, SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOXONE => PadStyle.Xbox,
        SDL_GamepadType.SDL_GAMEPAD_TYPE_PS3 => PadStyle.PlayStation3, SDL_GamepadType.SDL_GAMEPAD_TYPE_PS4 => PadStyle.PlayStation4, SDL_GamepadType.SDL_GAMEPAD_TYPE_PS5 => PadStyle.PlayStation5,
        SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_PRO or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_PAIR => PadStyle.Switch,
        _ => PadStyle.Other,
    };

#if DEBUG
    private static SDL_Joystick* _virtual;
    /// <summary>For checks: a controller that only exists inside this program, of the maker and product given. No other program sees it.</summary>
    internal static string Plug(ushort vendor, ushort product)
    {
        SDL_VirtualJoystickDesc d = default;
        d.version = (uint)sizeof(SDL_VirtualJoystickDesc);
        (d.type, d.naxes, d.nbuttons, d.vendor_id, d.product_id) = ((ushort)SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD, 6, 15, vendor, product);
        var id = SDL_AttachVirtualJoystick(&d);
        _virtual = SDL_OpenJoystick(id);
        SDL_SetJoystickVirtualAxis(_virtual, 4, -32768);
        SDL_SetJoystickVirtualAxis(_virtual, 5, -32768);
        return _virtual is null ? $"no virtual controller: {SDL_GetError()}" : $"virtual controller {(uint)id}, {SDL_GetGamepadTypeForID(id)}";
    }
    internal static void Hold(int button, bool down) => SDL_SetJoystickVirtualButton(_virtual, button, down);
    internal static void Tilt(int axis, float to) => SDL_SetJoystickVirtualAxis(_virtual, axis, (short)(to * 32767));
    internal string Describe() => $"controllers {string.Join(", ", All)}";
#endif

    public void Dispose()
    {
        _stop.Set();
        _thread?.Join(1500);
        _logo.Dispose();
    }
}

/// <summary>What the buttons of a controller do here, shown for a moment when one is picked up or the kind of page changes.</summary>
internal sealed class PadHints
{
    public enum Place { None, Page, Web, Film }
    private const double Size = 34;
    private const int ForMs = 6000;

    private readonly MainWindow _window;
    private readonly LookBorder _panel = new() { Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(24), Padding = new Thickness(24, 12, 26, 12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly OverlayWindow _overlay;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private Place _place;
    private PadStyle _style;
    private long _until;

    public PadHints(MainWindow window)
    {
        _window = window;
        _overlay = new OverlayWindow(window, _panel);
        _tick.Tick += (_, _) => { if (Environment.TickCount64 > _until || _window.PadPlace != _place || PadInHand.Style != _style) Hide(); };
        PadInHand.Changed += () => { if (PadInHand.Style is null) { Hide(); _place = Place.None; } };
    }

    internal Window Window => _overlay;
    public string Describe() => $"hints {(_overlay.IsVisible ? _place : Place.None)} {PadInHand.Style}";

    /// <summary>A button was pressed, and this is where it led.</summary>
    public void Look()
    {
        var place = _window.PadPlace;
        if (PadInHand.Style is not { } style || place == Place.None || (place == _place && style == _style)) return;
        (_place, _style) = (place, style);
        PadButton[] ok = [PadButton.South], back = [PadButton.East], play = [PadButton.West], options = [PadButton.North], menu = [PadButton.Menu], shoulders = [PadButton.LeftShoulder, PadButton.RightShoulder];
        _panel.Child = place switch
        {
            Place.Film => PadGlyph.Row(style, Size, [(ok, "Pause"), (back, "Stop"), ([PadButton.Left, PadButton.Right], "Skip"), (shoulders, "1 minute"), ([PadButton.Down], "Buttons"), (options, "Audio and subtitles"), (menu, "Menu")]),
            Place.Web => PadGlyph.Row(style, Size, [(ok, "Select"), (back, "Back"), (play, "Play or pause"), (menu, "Menu")]),
            _ => PadGlyph.Row(style, Size, [(ok, "Select"), (back, "Back"), (options, "Options"), (shoulders, "Page"), (menu, "Menu")]),
        };
        _until = Environment.TickCount64 + ForMs;
        Reposition(true);
        _tick.Start();
    }

    private void Hide()
    {
        _tick.Stop();
        _overlay.Hide();
    }

    public void Reposition(bool show = false)
    {
        if (!show && !_overlay.IsVisible) return;
        var (s, frame) = (_window.UiScale, _window.Frame);
        _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (w, h) = (_panel.DesiredSize.Width * s, _panel.DesiredSize.Height * s);
        // Over a film the controls are at the bottom, so there it is at the top.
        _overlay.ShowAt(_window.PointAt(frame.Left + (frame.Width - w) / 2, _place == Place.Film ? 40 * s : frame.Height - h - 34 * s), w, h, s);
    }

    /// <summary>The line under an on-screen keyboard.</summary>
    /// <param name="north">What the upper button writes, or null.</param>
    public static StackPanel Typing(PadStyle style, bool enter, string? north = " ")
    {
        List<(PadButton[], string)> all = [([PadButton.South], "Type"), ([PadButton.West], "Delete")];
        if (north is not null) all.Add(([PadButton.North], north == " " ? "Space" : north));
        if (enter) all.AddRange([([PadButton.Menu], "Enter"), ([PadButton.East], "Close")]); else all.Add(([PadButton.RightShoulder], "Results"));
        return PadGlyph.Row(style, 28, [.. all]);
    }
}
