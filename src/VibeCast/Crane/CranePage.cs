using System.Diagnostics;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// A page with crane machines, steered with a remote, a controller, the keyboard or the mouse. <see cref="CraneScene"/> draws it. What can be won and what
/// happens then is up to <see cref="CraneScreen"/> and <see cref="ArcadeScreen"/>.
/// </summary>
internal abstract class CranePage : Screen
{
    protected MainWindow Window { get; }
    protected CraneScene? Scene { get; private set; }
#if DEBUG
    internal CraneScene? Scene_ => Scene;
#endif
    /// <summary>The machine in front, and whether one plays it.</summary>
    protected int At { get; private set; }
    protected bool Plays { get; private set; }
    protected bool Closed { get; private set; }
    protected IReadOnlyList<CraneKind> Kinds { get; }
    protected CraneLook Machine => CraneLook.Of(Kinds[At]);
    protected CancellationToken End => _end.Token;
    private readonly IReadOnlyList<CranePrize> _prizes;
    private readonly bool _pictured;
    private readonly float _help;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly CancellationTokenSource _end = new();
    private readonly Grid _wide = new() { Background = Brushes.Black };
    private readonly TextBlock _note = Ui.Label("Switching on the machines…", 30, Ui.Dim);
    private readonly StoreLegs _legs;
    private readonly ArcadeSound _sound = new();
    private StoreView? _view;
    private bool _over, _opened;
    private double _scale;
    private CranePrize? _shown;

    /// <summary>The arcade behind the home page, which one comes from. Null when the page opens as any other.</summary>
    public Backdrop? Out { get; set; }
    /// <summary>Done when one stands before the machines, or can't get there.</summary>
    public Task Entered => _entered.Task;
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _returns;

    /// <summary>What the home page says about the arcade it shows. Both draw the same room, and only have to agree on the time.</summary>
    /// <param name="Clear">Done when nothing of the page lies over it any more.</param>
    /// <param name="Seconds">How long it has gone on there.</param>
    /// <param name="Rest">It is covered, so it need not be drawn.</param>
    public sealed record Backdrop(Task Clear, Func<double> Seconds, Action Rest);

    private static Task Done(Action<Action> add, Action begin)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        add(() => done.TrySetResult());
        begin();
        return Task.WhenAny(done.Task, Task.Delay(4000));
    }

    /// <summary>The window of the machines comes in front, showing just what is seen already. Then one goes to them.</summary>
    private async Task Enter()
    {
        try
        {
            if (Scene is not { } scene || Out is not { } from) return;
            await from.Clear;
            if (Closed || _view is null) return;
            await Done(a => scene.Covered += a, () => scene.Like(from.Seconds(), Stopwatch.GetTimestamp()));
            if (Closed || _view is null) return;
            _view.Margin = default;
            _wide.UpdateLayout();
            await Task.Delay(50); // Windows shows it with one of the next pictures.
            from.Rest();
            await Done(a => scene.Arrived += a, scene.Enter);
        }
        finally { Out = null; _entered.TrySetResult(); }
    }

    /// <summary>Goes back to where the home page shows it from, at once. False when that isn't possible: then nothing has changed.</summary>
    /// <param name="behind">Lets the home page show it too under the window of the machines, and is told how many seconds have gone by there.</param>
    public async Task<bool> Return(Func<Func<double>, Task> behind)
    {
        if (_returns || Closed || Out is not null || Scene is not { } scene || _view is null || !IsVisible) return false;
        _returns = _over = true;
        _legs.Rest();
        Sticks();
        var there = Done(a => scene.Arrived += a, scene.Return);
        await Task.WhenAll(there, behind(() => scene.HomeSeconds));
        return true;
    }
    /// <summary>Somebody pressed a button on the way back.</summary>
    public void Rush() { if (_returns) Scene?.Rush(); }

    protected CranePage(MainWindow window, IReadOnlyList<CraneKind> kinds, IReadOnlyList<CranePrize> prizes, bool pictured, float help, int at, bool plays)
    {
        (Window, Kinds, _prizes, _pictured, _help, At, Plays) = (window, kinds, prizes, pictured, help, at, plays);
        Background = Brushes.Black;
        Children.Add(_wide);
        (_note.HorizontalAlignment, _note.VerticalAlignment, _note.TextAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextAlignment.Center);
        Children.Add(_note);
        _legs = new() { Sticks = () => _over || !Plays ? default : (window.Pads.Stick, default, 0) };
        _tick.Tick += (_, _) => Watch();
        window.Deactivated += Away;
        IsVisibleChanged += (_, _) => { _tick.IsEnabled = IsVisible && !Closed; Watch(); };
        InHand.While(this, () => Hints());
        Loaded += (_, _) => Open();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // On a wide screen the room goes on beside the page.
        if (e.Property == Middle.BesideProperty && _wide is not null) _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    // ---- Coming and going ----

    private static string Folder => System.IO.Path.Combine(Settings.Folder, "themes");
    private static int _ahead;
    /// <summary>The way to the machines is near, so what takes long is done ahead, once and when nothing else has to be quick.</summary>
    internal static void Ahead()
    {
        if (Interlocked.Exchange(ref _ahead, 1) != 0) return;
        new Thread(() =>
        {
            Thread.Sleep(6000);
            try { CranePainter.Kept = Folder; CraneScene.Ahead(); }
            catch (Exception e) { PluginManager.Log("arcade", "not made ahead: " + e.Message); } // The page tries it again and says so.
        }) { IsBackground = true, Name = "Cranes ahead", Priority = ThreadPriority.BelowNormal }.Start();
    }

    private void Open()
    {
        if (Scene is not null || Closed || _opened) return;
        _opened = true;
        CranePainter.Kept = Folder;
        _sound.Start();
        _view = new StoreView();
        _view.Moved += (x, y) => { if (Scene is null || _over) return; _view.Hand = !Plays && Scene.Hit(x) >= 0; if (Plays) { Scene.Point(x, y); Window.Used(); } };
        _view.Clicked += OnClick;
        _view.RightClicked += () => Window.Dispatch(Nav.Menu);
        _view.Wheel += d => { if (Plays) Scene?.Side(); else Choose(d > 0 ? -1 : 1); };
        if (Out is not null)
        {
            // It is ready beside the window, and comes in when it shows what is seen there already.
            (At, _note.Text) = (0, "");
            _view.Margin = new(ActualWidth, 0, -ActualWidth, 0);
        }
        _wide.Children.Add(_view);
        _wide.UpdateLayout();
        var scene = Scene = new CraneScene(_view.Handle, Kinds, _prizes, _pictured, _help, At, Plays, _legs, line => PluginManager.Log("arcade", line)) { Tries = Tries, Sound = _sound, Rules = Rules, Ring = Window.Settings.CraneRing, FromHome = Out is not null };
        // On this thread, and only while the page is there.
        void On(Action a) => Dispatcher.BeginInvoke(() => { if (!Closed) a(); });
        scene.Opened += () => On(() => { _note.Text = ""; if (Out is not null) _ = Enter(); });
        scene.Broken += () => On(() => { Out = null; _entered.TrySetResult(); _wide.Children.Clear(); Scene?.Dispose(); (Scene, _view) = (null, null); Say("The machines can't be shown on this graphics card."); });
        scene.Began += () => On(() => { Note(null); OnBegan(); Hints(); Score(); });
        scene.Played += got => On(() => { if (got.Count == 0) Note(Missed[Random.Shared.Next(Missed.Length)], 2200); OnPlayed(got); Hints(); Score(); });
        scene.Shows += p => On(() => { _shown = p; Prize(); Hints(); OnShows(p); });
        scene.Shown += p => On(() => { if (_shown == p) _shown = null; Prize(); Hints(); Score(); OnWon(p); });
        scene.Finished += () => On(OnEnded);
        scene.Counts += () => On(() => { Score(); if (Plays && Machine.Kind == CraneKind.Takoyaki) Hints(); });
        scene.Hurry += left => On(() => scene.Say(CraneText.Count, left is { } s ? Paint(Words($"{s}", 92, 0xFFFFFF, true)) : null));
        scene.Start();
        Watch();
        _ = Covers();
    }

    private static readonly string[] Missed = ["So close!", "Almost!", "Not this time", "It moved a little", "Try again!"];
    private void Say(string text) { _note.Text = text; _note.Foreground = Ui.Text; }

    /// <summary>The picture of a prize, or null when there is none.</summary>
    protected virtual Task<BitmapSource?> Front(CranePrize prize) => Task.FromResult<BitmapSource?>(null);

    /// <summary>First a painted front for each box, so that none is ever empty, and then the pictures.</summary>
    private async Task Covers()
    {
        if (Scene is not { } scene) return;
        static byte[][] Packed(byte[] p) => StoreBlocks.Pack(p, CranePainter.CoverWide, CranePainter.CoverHigh, CranePainter.CoverLevels);
        var all = _prizes.DistinctBy(p => p.Id).Take(CranePainter.Covers).ToList();
        try
        {
            var toys = all.Any(p => ToyModel.All.Any(t => t.Id == p.Id)) ? await CraneWords.Portraits : null;
            await Task.WhenAll(all.Select(async p => { var painted = await CraneWords.Cover(p, toys?.GetValueOrDefault(p.Id)); var sizes = await Task.Run(() => Packed(painted.Pixels)); if (!Closed) scene.Cover(p.Id, sizes); await Wrapped(p, painted.Pixels, false); }));
            using var few = new SemaphoreSlim(4);
            await Task.WhenAll(all.Select(async p =>
            {
                await few.WaitAsync(End);
                try
                {
                    if (await Front(p) is not { } b) return;
                    var pixels = await Task.Run(() => StorePictures.Pixels(b, CranePainter.CoverWide, CranePainter.CoverHigh));
                    var sizes = await Task.Run(() => Packed(pixels));
                    if (Closed) return;
                    await Wrapped(p, pixels, true);
                    if (!Closed) scene.Cover(p.Id, sizes);
                }
                catch (Exception e) when (e is not OperationCanceledException) { PluginManager.Log("arcade", $"no picture for a prize: {e.Message}"); } // Its painted front stays.
                finally { few.Release(); }
            }));
        }
        catch (OperationCanceledException) { }

        // The rest of its case, in the colour of its picture.
        async Task Wrapped(CranePrize p, byte[] front, bool real)
        {
            if (CraneCase.Of(p) is not { } box) return;
            var tone = StorePictures.ToneOf(front);
            var wrap = await CraneWords.Wrap(p, box, tone, real ? front : null);
            var sizes = await Task.Run(() => StoreBlocks.Pack(wrap.Pixels, CranePainter.WrapWide, CranePainter.WrapHigh, CranePainter.WrapLevels));
            if (!Closed) scene.Wrap(p.Id, sizes, tone);
        }
    }

    /// <summary>Whether somebody sees it, and how large it is.</summary>
    private void Watch()
    {
        if (Scene is null || _view is null) return;
        var together = Window.Together;
        _over = !(Window.PagesVisible && Window.KeyPage == this) || together.Quick.IsOpen || together.Talk.IsOpen || together.Aim.IsOn || Window.Saver is { On: true };
        if (_over) _legs.Rest();
        Sticks();
        if (Plays && !_over && !_legs.Idle(Environment.TickCount64))
        {
            // A stick presses nothing, so nobody else notices that a controller is used.
            if (Window.Pads.Stick != default) { InHand.Take(Hand.Controller, Window.Pads.All.FirstOrDefault()?.Style ?? InHand.Pad); Pointer.Hide(); }
            Window.Used();
        }
        var seen = IsVisible && !Closed && Window.PagesVisible && Window.Page == this;
        Scene.Visible = seen;
        Hears();
        var scale = _view.ActualHeight * Window.UiScale * VisualTreeHelper.GetDpi(this).DpiScaleX / 1080;
        if (Math.Abs(scale - _scale) < 0.002 || scale < 0.05) return;
        _scale = scale;
        All();
    }
    private void Hears() => _sound.Hears(Window.Settings.CraneSounds, Window.Settings.CraneMusic);
    private void Sticks() => Window.Pads.StickFree = Plays && !_over && !Closed && IsVisible;
    private void Away(object? sender, EventArgs e) => _legs.Rest();

    public override void OnShown() => Watch();

    public override void Close()
    {
        if (Closed) return;
        Closed = true;
        _entered.TrySetResult();
        _tick.Stop();
        _end.Cancel();
        Window.Deactivated -= Away;
        Window.Pads.StickFree = false;
        _sound.Leave();
        // The one who draws has to be done before its window goes.
        var (scene, view) = (Scene, _view);
        var ended = scene?.End(120) ?? true;
        _wide.Children.Clear();
        if (ended) view?.Dispose();
        else
        {
            // Its window waits out of sight until nothing draws on it any more.
            Task.Run(() => scene!.End(20000)).ContinueWith(_ => Dispatcher.BeginInvoke(() => view?.Dispose()));
        }
        (Scene, _view) = (null, null);
    }

    // ---- What the two pages do in their own way ----

    /// <summary>How the claws hold.</summary>
    protected virtual CraneRules Rules => new(CraneGrip.Easy);
    /// <summary>A setting of the machines was changed.</summary>
    protected void Changed() { Window.Settings.Save(); Scene?.Set(Rules, Window.Settings.CraneRing); }
    /// <summary>How many tries there are, or null.</summary>
    protected virtual int? Tries => null;
    protected virtual void OnBegan() { }
    protected virtual void OnPlayed(IReadOnlyList<CranePrize> got) { }
    protected virtual void OnShows(CranePrize prize) { }
    protected virtual void OnWon(CranePrize prize) { }
    protected virtual void OnEnded() { }
    /// <summary>What stands at the top right, or null.</summary>
    protected virtual string? Standing => null;
    /// <summary>Back while one plays. False when the page closes.</summary>
    protected virtual bool Leave() => false;
    /// <summary>What Up does before the row, or null.</summary>
    protected virtual (string Name, Action Do)? Above => null;

    // ---- Choosing and playing ----

    protected void Choose(int by)
    {
        var to = Math.Clamp(At + by, 0, Kinds.Count - 1);
        if (to != At) Go(to);
    }

    protected void Go(int to)
    {
        At = to;
        Scene?.Go(to);
        All();
    }

    protected void Play(bool on)
    {
        if (Scene is null || Plays == on) return;
        Plays = on;
        _legs.Rest();
        Sticks();
        Scene.Play(on);
        Note(null);
        All();
    }

    private void OnClick(float x, float y)
    {
        if (Scene is null || Window.Escape.IsOpen) return;
        if (Plays) { Scene.Press(); return; }
        if (Scene.Hit(x) is not (>= 0 and var hit)) return;
        if (hit != At) Go(hit); else Play(true);
    }

    private static StoreLeg? Way(Nav key) => key switch { Nav.Up => StoreLeg.Ahead, Nav.Down => StoreLeg.Back, Nav.Left => StoreLeg.Left, Nav.Right => StoreLeg.Right, _ => null };

    /// <summary>A button of a remote that says how long it is held.</summary>
    internal bool OnHeld(Nav key, bool down)
    {
        if (Way(key) is not { } leg || down && !Plays) return false;
        _legs.Hold(leg, down);
        return true;
    }

    public override bool OnKey(Key key, bool down, bool repeat)
    {
        var leg = key switch { Key.W or Key.Up => StoreLeg.Ahead, Key.S or Key.Down => StoreLeg.Back, Key.A or Key.Left => StoreLeg.Left, Key.D or Key.Right => StoreLeg.Right, _ => (StoreLeg?)null };
        if (leg is not { } l)
        {
            if (key != Key.V || !down || !Plays || _over || Scene is null || Keyboard.Modifiers != 0) return false;
            if (!repeat) Scene.Side();
            return true;
        }
        if (!down) return _legs.Hold(l, false);
        if (Scene is null || !Plays || _over || Keyboard.Modifiers != 0) return false;
        _legs.Hold(l, true);
        if (InHand.With != Hand.Remote) InHand.Take(Hand.Keyboard);
        Window.Used();
        return true;
    }

    public override bool OnNav(Nav key)
    {
        if (Scene is null) return false;
        if (Plays)
            switch (_shown is not null && key == Nav.Menu && RemoteGlyph.HoldsForPlay ? Nav.Select : RemoteGlyph.Meant(key))
            {
                case Nav.Up or Nav.Down or Nav.Left or Nav.Right: _legs.Push(Way(key)!.Value, Environment.TickCount64); return true;
                case Nav.Select: Scene.Press(); return true;
                case Nav.PlayPause or Nav.Play or Nav.PageUp or Nav.PageDown or Nav.Rewind or Nav.Forward: Scene.Side(); return true;
                case Nav.Back: return Leave();
                default: return false;
            }
        switch (key)
        {
            case Nav.Left or Nav.PageUp or Nav.Rewind or Nav.Previous: Choose(-1); return true;
            case Nav.Right or Nav.PageDown or Nav.Forward or Nav.Next: Choose(1); return true;
            case Nav.Select or Nav.Play or Nav.PlayPause: Play(true); return true;
            case Nav.Up: Above?.Do(); return true;
            case Nav.Down: return true;
            default: return false;
        }
    }

    /// <summary>What the menu offers while this page is in front.</summary>
    public virtual IEnumerable<MenuItem> Items()
    {
        if (Scene is not { } scene) yield break;
        if (Plays)
        {
            yield return new("Side view", scene.Side) { Icon = MenuIcons.Full, Help = "Shows how far back the claw is." };
            yield return new("Ask staff for help", () => { scene.Tidy(); Note("The prizes were moved to a better place", 2600); }) { Icon = MenuIcons.Person, Help = "Puts the prizes back and makes the machine a little easier." };
        }
        yield return new("Landing marker", () => { Window.Settings.CraneRing = !Window.Settings.CraneRing; Changed(); }, Then.Stay) { Icon = MenuIcons.Full, On = () => Window.Settings.CraneRing, Help = "Shows a circle where the claw comes down. Real machines have none." };
        yield return new("Arcade music", () => { Window.Settings.CraneMusic = !Window.Settings.CraneMusic; Window.Settings.Save(); Hears(); }, Then.Stay) { Icon = MenuIcons.Sound, On = () => Window.Settings.CraneMusic };
        yield return new("Arcade sounds", () => { Window.Settings.CraneSounds = !Window.Settings.CraneSounds; Window.Settings.Save(); Hears(); }, Then.Stay) { Icon = MenuIcons.Sound, On = () => Window.Settings.CraneSounds };
    }

    // ---- Words ----

    private void All() { Plate(); Hints(); Score(); Prize(); }

    private static TextBlock Words(string text, double size, uint colour, bool fat = false)
    {
        var t = Ui.Label(text, size, CraneWords.B(CraneWords.Rgb(colour)));
        if (fat) (t.FontFamily, t.FontWeight) = (new("Segoe UI Black, Segoe UI"), FontWeights.Black);
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }

    private StorePainting? Paint(FrameworkElement what)
    {
        if (_scale <= 0) return null;
        var box = new Border { Child = what, LayoutTransform = new ScaleTransform(_scale, _scale), Padding = new Thickness(2) };
        box.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        box.Arrange(new(box.DesiredSize));
        box.UpdateLayout();
        return StoreWords.Of(box, (int)Math.Ceiling(box.DesiredSize.Width), (int)Math.Ceiling(box.DesiredSize.Height));
    }
    private static Border Pane(UIElement of, double x = 26, double y = 14) => new() { Child = of, Background = new SolidColorBrush(Color.FromArgb(0xB4, 0x0B, 0x09, 0x14)), CornerRadius = new CornerRadius(22), Padding = new Thickness(x, y, x, y) };

    /// <summary>What the machine is called, and how it is played.</summary>
    private void Plate()
    {
        if (Scene is null || _scale <= 0) return;
        var look = Machine;
        var words = new StackPanel();
        var kind = Words(look.Skill ? "JAPANESE SKILL MACHINE" : "CLAW MACHINE", 17, look.A);
        if (look.Kind == CraneKind.Sweets) kind.Text = "COIN PUSHER";
        kind.FontWeight = FontWeights.Bold;
        words.Children.Add(kind);
        words.Children.Add(Words(look.Name, Plays ? 38 : 68, 0xFFFFFF, true));
        var how = Words(look.How, Plays ? 20 : 26, 0xDAD5E2);
        (how.TextWrapping, how.MaxWidth) = (TextWrapping.Wrap, Plays ? 380 : 900);
        words.Children.Add(how);
        Scene.Say(CraneText.Plate, Paint(Plays ? Pane(words) : words));
    }

    protected void Score()
    {
        if (Scene is null || _scale <= 0) return;
        var words = new StackPanel();
        if (Standing is { } s) words.Children.Add(Words(s, 26, 0xFFFFFF));
        if (Plays && Scene.Drops is { } left) words.Children.Add(Words(Machine.Kind != CraneKind.Takoyaki ? $"{left} candies left" : left == 1 ? "1 ball in the scoop" : left >= 0 ? $"{left} balls in the scoop" : left == -1 ? "1 scoop left" : $"{-left} scoops left", 26, 0xFFD87A));
        foreach (TextBlock t in words.Children) t.HorizontalAlignment = HorizontalAlignment.Right;
        Scene.Say(CraneText.Score, words.Children.Count == 0 ? null : Paint(Pane(words, 24, 12)));
    }

    private void Prize()
    {
        if (Scene is null) return;
        if (_shown is not { } p) { Scene.Say(CraneText.Prize, null); return; }
        var words = new StackPanel();
        var tone = CraneGame.ColourOf(p.Rarity);
        var rare = Words(p.Rarity == CraneRarity.Common ? "YOU WON" : $"{p.Rarity.ToString().ToUpperInvariant()}  ·  YOU WON", 24, tone);
        rare.FontWeight = FontWeights.Bold;
        var title = Words(p.Title, 62, 0xFFFFFF, true);
        (title.TextWrapping, title.MaxWidth, title.TextAlignment, title.MaxHeight) = (TextWrapping.Wrap, 1150, TextAlignment.Center, 170);
        words.Children.Add(rare);
        words.Children.Add(title);
        if (p.About is { Length: > 0 } about) words.Children.Add(Words(about, 26, 0xDAD5E2));
        foreach (TextBlock t in words.Children) t.HorizontalAlignment = HorizontalAlignment.Center;
        Scene.Say(CraneText.Prize, Paint(Pane(words, 54, 18)));
    }

    private int _noted;
    /// <summary>A line in the middle, for a moment or until something else is said.</summary>
    protected async void Note(string? text, int ms = 0)
    {
        var mine = ++_noted;
        Scene?.Say(CraneText.Note, text is null ? null : Paint(Pane(Words(text, 40, 0xFFFFFF, true), 36, 14)));
        if (ms == 0) return;
        await Task.Delay(ms);
        if (mine == _noted && !Closed) Scene?.Say(CraneText.Note, null);
    }

    /// <summary>What the buttons do.</summary>
    private void Hints()
    {
        if (Scene is null || _scale <= 0) return;
        // In Takoyaki one first takes some balls and then lets them go, with the same button.
        var act = Machine.Kind switch { CraneKind.Takoyaki => Scene.Drops >= 0 ? "Let go" : "Scoop up balls", CraneKind.Sweets => "Drop", _ => "Drop the claw" };
        FrameworkElement row;
        if (InHand.With == Hand.Controller)
            row = _shown is not null ? PadGlyph.Row(InHand.Pad, 30, ([PadButton.South], "Continue"))
                : Plays ? PadGlyph.Row(InHand.Pad, 30, ([PadButton.LeftStick], "Move"), ([PadButton.South], act), ([PadButton.West], "Side view"), ([PadButton.North], "Menu"), ([PadButton.East], "Back"))
                : PadGlyph.Row(InHand.Pad, 30, [([PadButton.Left, PadButton.Right], "Choose"), ([PadButton.South], "Play"), .. Above is { } a ? new[] { (new[] { PadButton.Up }, a.Name) } : [], ([PadButton.North], "Menu")]);
        else if (InHand.With == Hand.Remote)
        {
            // Google's has Input for the menu, unless it was set to something else. Where OK held is free, that opens it too.
            var opens = !InHand.Holds || Window.Settings.InputButton == ButtonAction.Apps;
            List<(Nav[], string)> all = _shown is not null ? [([Nav.Select], "Continue")]
                : Plays ? [([Nav.Left, Nav.Right, Nav.Up, Nav.Down], "Move"), ([Nav.Select], act), ([Nav.PlayPause], "Side view")]
                : [([Nav.Left, Nav.Right], "Choose"), ([Nav.Select], "Play"), .. Above is { } a ? new[] { (new[] { Nav.Up }, a.Name) } : []];
            if (_shown is null && (opens || !Plays)) all.Add(([opens ? Nav.Escape : Nav.Menu], "Menu"));
            if (_shown is null && Plays) all.Add(([Nav.Back], "Back"));
            row = RemoteGlyph.Row(34, all);
        }
        else
        {
            var (ok, menu) = (InHand.Name(Nav.Select) ?? "OK", InHand.Name(Nav.Menu));
            var more = menu is null ? "" : $"{menu}  Menu";
            string[] words = _shown is not null ? [InHand.With == Hand.Mouse ? "Click  Continue" : $"{ok}  Continue"]
                : InHand.With == Hand.Mouse ? Plays ? ["Point  Move", $"Click  {act}", "Scroll  Side view", "Right-click  Menu"] : ["Click a machine to play", "Scroll  Choose", "Right-click  Menu"]
                : Plays ? ["←  →  ↑  ↓  Move", $"{ok}  {act}", "V  Side view", more]
                : ["←  →  Choose", $"{ok}  Play", Above is { } a ? $"↑  {a.Name}" : "", more];
            var t = Ui.Label(string.Join("        ", words.Where(w => w.Length > 0)), 21, CraneWords.B(CraneWords.Rgb(0xE4DFEA)));
            t.TextWrapping = TextWrapping.NoWrap;
            row = t;
        }
        Scene.Say(CraneText.Hints, Paint(Pane(row, 22, 10)));
    }

#if DEBUG
    internal string Describe() => $"{_sound.Describe()} {Scene?.Describe() ?? "cranes: not open, " + _note.Text}, over {_over}, shown {_shown?.Title ?? "nothing"}, {Standing}";
    internal Task<StorePainting>? Photo() => Scene?.Photo();
    internal void Give() => Scene?.Give();
    internal void Hold(string way, bool down) => OnHeld(Enum.Parse<Nav>(way, true), down);
    internal void Mouse(float x, float y, bool click) { if (click) OnClick(x, y); else if (Plays) Scene?.Point(x, y); }
#endif
}
