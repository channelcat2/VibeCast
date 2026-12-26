using System.Diagnostics;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;
using Path = System.Windows.Shapes.Path;

namespace VibeCast;

/// <summary>
/// Play for what to watch. Somebody chooses or says what they are in the mood for, and wins films, series and videos of that kind out of card packs and in
/// games of the fair. Several people take turns: each keeps one, and then they choose between those.
/// </summary>
internal sealed class FairScreen : Screen, ITakesSpeech
{
    private enum At { Hub, Packs, Game, Line }
    private sealed record Toy(string Id, string Name, string About, string Mark, int Needs, Func<IReadOnlyList<Prize>, FairScene>? Begin);

    private static readonly Toy[] Toys0 =
    [
        new("packs", "Card packs", "Choose a pack, rip it open and turn the cards. From common to legendary.", "M6 3.2h12v2.2H6zM5 6.4h14V21H5zM12 9.2l1.4 3 3.2.4-2.4 2.2.7 3.2-2.9-1.6-2.9 1.600.7-3.2-2.4-2.2 3.200-.4z", 5, null),
        new("darts", "Balloon darts", "Three darts, fifteen balloons. The rare ones never hold still.", "M12 2.500a6 6.800 0 0 1 1.200 13.500l.8 1.500h-4l.8-1.500A6 6.800 0 0 1 12 2.500zM11.400 18.200h1.200V22h-1.200z", 6, p => new DartScene(p)),
        new("bottles", "Bottle toss", "Knock down the stacks with five balls to win what hangs above them.", "M10.200 2h3.600v5l2 3.200V21a1 1 0 0 1-1 1H9.200a1 1 0 0 1-1-1V10.200l2-3.200z", 3, p => new BottleScene(p)),
        new("crane", "Crane games", "Five tries at a real machine, another one each time. Or choose the machine below.", ArcadeScreen.Shape, 8, null),
        new("wheel", "Prize wheel", "Press when the lamps are full, and let it spin.", "M12 2a10 10 0 1 1 0 20 10 10 0 0 1 0-20zM12.900 4.500v5.300l4.600-2.700a8 8 0 0 0-4.600-2.600zM6.500 7.100l4.600 2.700V4.500a8 8 0 0 0-4.600 2.600zM5.600 15.300l4.600-2.700-4.600-2.700a8 8 0 0 0 0 5.400zM11.100 19.500v-5.300l-4.600 2.700a8 8 0 0 0 4.600 2.600zM17.500 16.900l-4.600-2.700v5.300a8 8 0 0 0 4.600-2.600zM18.400 9.900l-4.600 2.700 4.600 2.700a8 8 0 0 0 0-5.400z", 4, p => new WheelScene(p)),
        new("drop", "Prize drop", "Let three discs fall through the pegs.", "M12 2.500a2.500 2.500 0 1 1 0 5 2.500 2.500 0 0 1 0-5zM6 9.500a1.400 1.400 0 1 1 0 2.800 1.400 1.400 0 0 1 0-2.800zM18 9.500a1.400 1.400 0 1 1 0 2.800 1.400 1.400 0 0 1 0-2.800zM12 12a1.400 1.400 0 1 1 0 2.800A1.400 1.400 0 0 1 12 12zM3 16.500h2V20h3.500v-3.500h2V20h3v-3.500h2V20H19v-3.500h2V22H3z", 4, p => new DropScene(p)),
        new("striker", "High striker", "Hit in the green and ring the bell.", "M12 1.500a2.600 2.600 0 0 1 2.600 2.600H9.400A2.600 2.600 0 0 1 12 1.500zM10.600 5.200h2.800v12h-2.800zM7 18.400h10V22H7z", 4, p => new StrikerScene(p)),
    ];
    /// <summary>What one can play for without saying anything.</summary>
    private static readonly PrizeWish[] Wishes =
    [
        new("Mix for you") { Id = FairPrizes.Mix }, new("Films") { Id = "films", Kind = PrizeKind.Film }, new("Series") { Id = "series", Kind = PrizeKind.Series }, new("Videos") { Id = "videos", Kind = PrizeKind.Video },
        new("From your Plex") { Id = "mine", Mine = true }, new("Scary") { Id = "scary", Genres = ["Horror", "Thriller"], Tense = 0.7f }, new("Funny") { Id = "funny", Genres = ["Comedy"], Light = 0.6f }, new("Cozy") { Id = "cozy", Light = 0.9f, Tense = -0.7f },
    ];
    /// <summary>Videos of these kinds, when nobody says which. Others each time.</summary>
    private static readonly string[] Clips = ["award winning short film", "amazing nature 4k", "unbelievable talent", "how it's made", "space documentary", "street food", "rube goldberg machine", "deep sea creatures", "best live performance", "animated short film", "restoration", "travel 4k"];

    private const double Side = 72, RestAfter = 240;
    private static readonly List<Prize> Winnings = []; // Until VibeCast closes.

    private readonly MainWindow _window;
    private FairPrizes? _find; // Null until the titles are there.
    private Action<int> _open = _ => { };
    private readonly Grid _wide = new() { Background = Brushes.Transparent };
    private readonly FairView _view;
    private readonly StackPanel _hub = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 44) };
    private readonly ChipRow _wishes = new() { HorizontalAlignment = HorizontalAlignment.Center }, _options = new() { HorizontalAlignment = HorizontalAlignment.Center }, _after = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 44) };
    private readonly StackPanel _toys = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<(Border Box, TextBlock Name, Path Mark)> _cards = [];
    private readonly TextBlock _head = Centred(Ui.Label("Play for what to watch", 46, bold: true)), _sub = Centred(Ui.Label("", 23)), _about = Centred(Ui.Label("", 22, Ui.Dim));
    private readonly TextBlock _name = Centred(Ui.Label("", 46, bold: true)), _facts = Centred(Ui.Label("", 23)), _why = Centred(Ui.Label("", 21, Ui.Accent, true)), _rare = Centred(Ui.Label("", 19, bold: true));
    private readonly StackPanel _top = new(), _told = new();
    private readonly Border _info = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new(18), Padding = new(30, 12, 30, 16), IsHitTestVisible = false, Opacity = 0 };
    private readonly Border _sign = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 40, 0, 0), CornerRadius = new(16), IsHitTestVisible = false };
    private readonly Border _shade;
    private readonly Border _hints = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, Side - 20, 40), Padding = new(20, 10, 20, 10), CornerRadius = new(16), IsHitTestVisible = false };
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly HubScene _ring = new();

    private At _at;
    private Toy _toy = Toys0[0];
    private int _row = 1, _pick, _players = 1, _turn, _filled, _shuffle = Environment.TickCount;
    private bool _closed, _downHere, _final, _winnings, _filling;
    private PrizeWish _wish = Wishes[0];
    private List<Prize> _prizes = [];
    private readonly HashSet<string> _seen = [];
    private readonly List<Prize> _kept = [];
    private IReadOnlyList<(Prize Prize, Pose3 Seen)> _line = [];
    private Prize? _on;
    private PackKind? _pack;
    private CancellationTokenSource _look = new(), _rip = new();
    private long _touched = Stopwatch.GetTimestamp();
    private Point _down;
    private bool _pressed, _pulls;

    public const string AppId = "fair";
    public static readonly Look Card = new("Play for it", "Win what you watch, in fun games", Look.Rgb(0x1C0A33), Look.Rgb(0xE8408F), Look.Rgb(0xFFB23D), [(FairWay.Ticket, 1)]);

    /// <summary>From its card on the home page: it finds out by itself what there is and what somebody likes.</summary>
    public FairScreen(MainWindow window) : this(window, null, null) => Load();

    /// <param name="finds">From Discover, which has them already.</param>
    /// <param name="open">Opens the page of a title of Discover.</param>
    public FairScreen(MainWindow window, (Finds Finds, Taste Taste)? finds, Action<int>? open)
    {
        _window = window;
        if (finds is { } f) (_open, _find) = (open!, new(window, f.Finds, f.Taste));
        Background = new SolidColorBrush(Color.FromRgb(8, 6, 18));
        Toys.ReadyForFair();
        _view = new() { Scale = () => _window.UiScale * _window.Dpi, Scene = _ring };
        _view.Drawn += Steer;
        _view.Pictured += () => { if (FairView.Broken) Sub("The graphics card of this PC can't show the games."); };
        _wide.Children.Add(_view);
        var shade = new LinearGradientBrush(Color.FromArgb(170, 4, 3, 12), Color.FromArgb(0, 4, 3, 12), 90);
        shade.Freeze();
        _wide.Children.Add(_shade = new() { Height = 230, VerticalAlignment = VerticalAlignment.Top, Background = shade, IsHitTestVisible = false });
        Children.Add(_wide);
        _top.Children.Add(_head);
        _top.Children.Add(_sub.Margin(0, 8, 0, 0));
        foreach (var t in new[] { _rare, _name, _facts.Margin(0, 6, 0, 0), _why.Margin(0, 6, 0, 0) }) _told.Children.Add(t);
        _info.Child = _told;
        (_name.TextWrapping, _name.TextTrimming, _name.MaxWidth) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, 1080);
        _sign.Child = _top;

        foreach (var w in Wishes) _wishes.Add(w.Name, () => Choose(w), 22);
        _wishes.Add("Ask for anything…", Write, 22);
        for (var i = 0; i < Toys0.Length; i++) _toys.Children.Add(Box(i));
        _hub.Children.Add(_wishes);
        _hub.Children.Add(_toys.Margin(0, 22, 0, 0));
        _hub.Children.Add(_about.Margin(0, 14, 0, 14));
        _hub.Children.Add(_options);
        foreach (var r in new[] { _wishes, _options }) r.Clicked += () => { Touch(); Row(r == _wishes ? 0 : 2); };
        _after.Clicked += () => { Touch(); _downHere = true; _after.Active = true; };
        foreach (var e in new UIElement[] { _sign, _info, _after, _hub, _hints }) Children.Add(e);

        _wide.MouseMove += (_, e) => Moved(e.GetPosition(_wide));
        _wide.MouseLeftButtonDown += (_, e) => { (_down, _pressed, _pulls) = (e.GetPosition(_wide), true, false); _wide.CaptureMouse(); };
        _wide.MouseLeftButtonUp += (_, e) =>
        {
            if (!_pressed) return;
            _pressed = false;
            _wide.ReleaseMouseCapture();
            Touch();
            Do(s => { if (_pulls) s.LetGo(); else s.Click(Here(e.GetPosition(_wide))); });
            _downHere = _after.Active = false;
        };
        _wide.LostMouseCapture += (_, _) => { if (_pressed) { _pressed = false; Do(s => s.LetGo()); } };
        _tick.Tick += (_, _) => Run();
        IsVisibleChanged += (_, _) => { if (IsVisible) Touch(); Run(); };
        InHand.While(this, Hint);
        Options();
        Row(1);
        Refill(false);
        Run();
    }

    private async void Load()
    {
        var finds = await Task.Run(() => new Finds(Atlas.Shipped));
        if (_closed) return;
        var taste = new Taste(finds.Atlas);
        // The first selection should already go with what was watched. A server that takes its time only counts for the next one.
        await Task.WhenAny(DiscoverScreen.LearnAsync(_window, finds, taste, () => _closed), Task.Delay(1500));
        if (_closed) return;
        (_open, _find) = (t => DiscoverScreen.Open(_window, finds, t), new(_window, finds, taste));
        Options();
        if (_early is { } said) { _early = null; Ask(said); } else Refill(_asked);
    }
    private string? _early; // What somebody said before the titles were there.
    private bool _asked;

    private static TextBlock Centred(TextBlock t) { (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center); return t; }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Middle.BesideProperty && _wide is not null) _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    private Border Box(int i)
    {
        var toy = Toys0[i];
        var mark = new Path { Data = Geometry.Parse(toy.Mark), Fill = Ui.Text, Stretch = Stretch.Uniform, Width = 40, Height = 40 };
        var name = Centred(Ui.Label(toy.Name, 21, bold: true));
        var box = new Border { Width = 214, Height = 126, Margin = new(7, 0, 7, 0), CornerRadius = new(20), BorderThickness = new(3), Child = Ui.Stack(mark, name.Margin(0, 12, 0, 0)) };
        ((StackPanel)box.Child).VerticalAlignment = VerticalAlignment.Center;
        box.MouseEnter += (_, _) => { if (!Pointer.Hidden) { _pick = i; Row(1); } };
        box.MouseLeftButtonDown += (_, e) => e.Handled = true;
        box.MouseLeftButtonUp += (_, e) => { e.Handled = true; Touch(); _pick = i; Row(1); Play(toy); };
        _cards.Add((box, name, mark));
        return box;
    }

    // ---- What there is to win ----

    private void Choose(PrizeWish wish)
    {
        _wish = wish.Id == "videos" ? wish with { Words = Clips[Random.Shared.Next(Clips.Length)] } : wish;
        _shuffle = Random.Shared.Next();
        Refill(true);
    }

    /// <summary>Somebody said or typed what they want.</summary>
    private void Ask(string said)
    {
        if (string.IsNullOrWhiteSpace(said) || _closed) return;
        if (_find is null) { _early = said; return; }
        if (_at != At.Hub) Hub();
        _shuffle = Random.Shared.Next();
        _wish = _find.Read(said);
        Refill(true);
        Row(1);
    }

    private void Write()
    {
        WriteScreen? page = null;
        var pad = new WordPad("Such as “heist films from the nineties”", "Done", 120, false, text => { if (page is not null && _window.Page == page) _window.CloseScreen(); Ask(text); });
        _window.Open(page = new WriteScreen("What do you want to play for?", Ui.Label("Or hold the microphone button and say it.", 20, Ui.Dim), pad));
    }

    /// <summary>Fills the selection: at once with what this PC finds, and then again with what the assistant names.</summary>
    /// <param name="asked">Somebody chose it, so the assistant may be asked.</param>
    private async void Refill(bool asked)
    {
        for (var i = 0; i < Wishes.Length; i++) ((Chip)_wishes.Children[i]).Current = Wishes[i].Id == _wish.Id;
        _look.Cancel();
        var ct = (_look = new()).Token;
        var turn = ++_filled;
        if (_find is not { } find) { (_asked, _filling) = (asked, true); Sub(_said = "Loading…"); return; }
        var helps = asked && _window.Settings.FairHelp && find.HasHelp && _wish.Kind != PrizeKind.Video;
        _filling = true;
        About("Loading…");
        for (var step = 0; step < (helps ? 2 : 1); step++)
        {
            try
            {
                var (prizes, helped, wrong) = await find.FillAsync(_wish, _shuffle, step == 1, ct);
                if (_closed || turn != _filled) return;
                if (step == 1 && !helped) { Told(); break; } // Then what is there stays.
                _filling = false;
                if (prizes.Count == 0 && helps && step == 0) { About("The assistant is looking…"); continue; }
                _prizes = prizes;
                if (wrong is null) Told(helped, helps && step == 0); else About(wrong);
                Do(_ring, s => s.Set(prizes));
            }
            catch (OperationCanceledException) { return; }
        }
        _filling = false;

        void Told(bool helped = false, bool waits = false)
        {
            if (_prizes.Count == 0) { About("Nothing fits that. Try fewer or other words."); return; }
            var kinds = _prizes.GroupBy(p => p.Video is { Kind: PickKind.Video } ? 2 : p.Detail.StartsWith("Series", StringComparison.Ordinal) ? 1 : 0).OrderBy(g => g.Key).Select(g => $"{g.Count()} {(g.Key, g.Count() == 1) switch { (0, true) => "film", (0, _) => "films", (1, _) => "series", (_, true) => "video", _ => "videos" }}");
            About($"{(_wish.Asked.Length > 0 ? $"“{_wish.Name}”" : _wish.Name)}: {string.Join(", ", kinds)}{(helped ? ", picked with the assistant" : waits ? ". The assistant is adding to it…" : "")}");
        }
        void About(string line) { if (_at == At.Hub) Sub(_said = line); else _said = line; }
    }
    private string _said = "";

    /// <summary>Those that have not been seen here yet, as places in a list.</summary>
    private HashSet<int> Taken(List<Prize> of) => [.. Enumerable.Range(0, of.Count).Where(i => _seen.Contains(of[i].Key))];

    // ---- Playing ----

    private void Play(Toy toy)
    {
        if (_prizes.Count < toy.Needs)
        {
            Toys.Play("fair-miss", 0.5, 0.8f, 1);
            Sub(_filling || _prizes.Count == 0 ? _said : "There is too little to win for this game. Choose something else to play for.");
            return;
        }
        Sounds.Play(Cue.Select);
        _toy = toy;
        (_turn, _final, _winnings) = (0, false, false);
        _kept.Clear();
        Round();
    }

    /// <summary>The next one is at it, with a new game.</summary>
    private void Round()
    {
        Tell(null);
        _rip.Cancel();
        if (_toy.Id == "crane") { Cranes(); return; }
        if (_toy.Begin is null) { Packs(); return; }
        var some = PrizeOdds.Some([.. _prizes.Select(p => p.Rarity)], _toy.Id switch { "darts" => 15, "wheel" => 12, "drop" => 9, "striker" => 6, _ => 3 }, Random.Shared, Taken(_prizes)).Select(i => _prizes[i]).ToList();
        Enter(At.Game, _toy.Begin(some));
        Head(_toy.Name, "");
    }

    // ---- The crane machines, which have a page of their own ----

    private CraneKind? _machine;
    private static int _nextMachine = Random.Shared.Next(CraneLook.All.Length);
    private CraneScreen? _crane;
    private readonly List<Prize> _caught = [];

    private void Cranes()
    {
        var kind = _machine ?? CraneLook.All[_nextMachine++ % CraneLook.All.Length].Kind;
        var some = PrizeOdds.Some([.. _prizes.Select(p => p.Rarity)], 24, Random.Shared, Taken(_prizes)).Select(i => _prizes[i]).ToDictionary(p => p.Key);
        _caught.Clear();
        CraneScreen? page = null;
        page = new(_window, new(kind, [.. some.Values.Select(p => new CranePrize(p.Key, p.Name)
        {
            About = p.Detail, Rarity = (CraneRarity)p.Rarity, Form = kind == CraneKind.Capsules ? CraneForm.Capsule : CraneForm.Auto,
            Kind = p.Kind, Year = p.Year, Story = p.Story.Length > 0 ? p.Story : null, Detail = p.Line.Length > 0 ? p.Line : null,
        })])
        {
            Picture = (p, ct) => Cover(some[p.Id], ct), Tries = 5, Player = () => _players > 1 ? $"Player {_turn + 1}" : null,
            Shows = Caught, Played = got => { foreach (var g in got) Caught(g); }, // Whichever is first.
            Ended = () => { if (_window.Page == page) _window.CloseScreen(); }, // What was won follows in OnShown.
        });
        _crane = page;
        _window.Open(page);
        if (_window.Page != page) { _crane = null; Hub(); } // Such as in a party whose host decides.

        void Caught(CranePrize g)
        {
            if (_caught.Any(c => c.Key == g.Id)) return;
            _caught.Add(some[g.Id]);
            _seen.Add(g.Id);
        }
    }

    /// <summary>Back from the machine, after the last try or before.</summary>
    private void FromCrane()
    {
        _crane = null;
        if (_caught.Count == 0 && _players == 1) { Hub(); Sub("Nothing won this time. Another try costs nothing."); return; }
        Won([.. _caught.Select((p, i) => (p, Pose3.Of(new((i - (_caught.Count - 1) / 2f) * 1.2f, -3, -6), 0, 0, 0, 0.6f)))]);
    }

    private static async Task<byte[]?> Cover(Prize p, CancellationToken ct)
    {
        if (await p.Picture.LoadAsync(ct).ConfigureAwait(false) is not { } pixels) return null;
        var jpeg = new JpegBitmapEncoder { QualityLevel = 92, Frames = { BitmapFrame.Create(BitmapSource.Create(FairPainter.Wide, FairPainter.High, 96, 96, PixelFormats.Bgr32, null, pixels, FairPainter.Wide * 4)) } };
        using var to = new System.IO.MemoryStream();
        jpeg.Save(to);
        return to.ToArray();
    }

    private void Head(string name, string line) {
        _head.Text = _players > 1 && !_final ? $"Player {_turn + 1}: {name}" : name;
        Sub(line);
    }
    private void Sub(string line) => (_sub.Text, _sub.Visibility) = (line, line.Length > 0 ? Visibility.Visible : Visibility.Collapsed);

    private void Packs()
    {
        // The first pack is what they play for, unless that is a bit of everything.
        List<PackKind> kinds = [];
        if (_wish.Id != FairPrizes.Mix) kinds.Add(new("own", _wish.Name, "From what you play for", 0x5B2BE0, 0xFF9A5C, _wish.Name.Length % 6, _wish));
        kinds.AddRange(PackKind.All.Select(k => _wish.Mine ? k with { Wish = k.Wish with { Mine = true } } : k));
        kinds.Add(Tube);
        var scene = new PackScene(kinds, _pack is { } was ? Math.Max(0, kinds.FindIndex(k => k.Id == was.Id)) : 0);
        scene.Picked += k => { if (_view.Scene == scene) { _pack = k; Tell(k.Name, k.About); } };
        scene.Took += k => { Tell(null); Rip(scene, k); };
        scene.Shown += p => { if (_view.Scene == scene) { Tell(p); _seen.Add(p.Key); } };
        Enter(At.Packs, scene);
        Head("Card packs", "");
        lock (scene) scene.Start();
    }
    private static readonly PackKind Tube = new("tube", "Clip show", "Videos you'd never have looked for", 0xD8232A, 0xFFF0E0, 2, new("Clip show") { Kind = PrizeKind.Video });

    /// <summary>Decides what is in the pack while somebody tears it.</summary>
    private async void Rip(PackScene scene, PackKind kind)
    {
        _rip.Cancel();
        var ct = (_rip = new()).Token;
        List<Prize> all;
        string? wrong = null;
        try
        {
            if (kind.Id == "own") all = _prizes;
            else
            {
                var wish = kind.Id == Tube.Id ? kind.Wish with { Words = Clips[Random.Shared.Next(Clips.Length)] } : kind.Wish;
                (all, _, wrong) = await _find!.FillAsync(wish, Random.Shared.Next(), false, ct);
            }
        }
        catch (OperationCanceledException) { return; }
        if (_closed || _view.Scene != scene) return;
        if (all.Count == 0) { Sub(wrong ?? "Nothing fits that. Choose another pack."); Toys.Play("fair-miss", 0.5, 0.8f, 1); }
        var cards = PrizeOdds.Open([.. all.Select(p => p.Rarity)], Random.Shared, Taken(all)).Select(i => all[i]).ToList();
        lock (scene) scene.Fill(cards);
    }

    private void Enter(At at, FairScene scene)
    {
        var old = _view.Scene;
        (_at, _downHere) = (at, false);
        _after.Active = false;
        _after.Visibility = at == At.Line ? Visibility.Visible : Visibility.Collapsed;
        (_info.Margin, _info.Background) = (new(0, 0, 0, at == At.Line ? 112 : 40), at == At.Game ? HintBack : null);
        // In a game its name stands in the corner, where it covers nothing.
        var plays = at is At.Packs or At.Game;
        (_sign.HorizontalAlignment, _sign.VerticalAlignment, _sign.Margin, _sign.Padding, _sign.Background) = plays ? (HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(Side - 20, 0, 0, 40), new Thickness(20, 10, 20, 12), HintBack) : (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(0, 40, 0, 0), default(Thickness), (Brush?)null);
        (_head.FontSize, _sub.FontSize, _sub.MaxWidth) = plays ? (28, 19, 340) : (46, 23, 1500);
        foreach (var t in new[] { _head, _sub }) (t.HorizontalAlignment, t.TextAlignment) = plays ? (HorizontalAlignment.Left, TextAlignment.Left) : (HorizontalAlignment.Center, TextAlignment.Center);
        _shade.Visibility = plays ? Visibility.Collapsed : Visibility.Visible;
        scene.Turned += () => { if (_view.Scene == scene) Hint(); };
        scene.Said += line => { if (_view.Scene == scene) Sub(line); };
        scene.Ended += won => { if (_view.Scene == scene) Won(won); };
        if (scene is GameScene game) game.Got += p => { if (_view.Scene == scene) { Tell(p); _seen.Add(p.Key); } };
        _view.Scene = scene;
        // The thread that draws may still be in the old one.
        if (old is IDisposable gone) lock (old) gone.Dispose();
        Ui.Animate(_hub, OpacityProperty, at == At.Hub ? 1 : 0, 250);
        _hub.IsHitTestVisible = at == At.Hub;
        Hint();
    }

    /// <summary>The game is over, and these are what was won.</summary>
    private void Won(IReadOnlyList<(Prize Prize, Pose3 Seen)> won)
    {
        if (won.Count == 0)
        {
            Head("Nothing won this time", "Another try costs nothing.");
            Line([]);
            return;
        }
        foreach (var (p, _) in won) { Winnings.RemoveAll(w => w.Key == p.Key); Winnings.Insert(0, p); }
        if (Winnings.Count > 40) Winnings.RemoveRange(40, Winnings.Count - 40);
        if (_final) { Head("This is it", "The wheel has decided."); Line([won[0]]); return; }
        Head(_players > 1 ? "Keep one" : won.Count > 1 ? "Choose one to watch" : "You won this", "");
        Line(won);
    }

    private void Line(IReadOnlyList<(Prize Prize, Pose3 Seen)> cards)
    {
        _line = cards;
        Tell(null);
        var scene = new LineScene(cards) { Does = Keeps ? "Keep" : "Watch" };
        scene.Picked += p => { if (_view.Scene == scene) Tell(p); };
        scene.Chosen += p => { if (_view.Scene == scene) Chosen(p); };
        Enter(At.Line, scene);
        _after.Clear();
        if (_final && cards.Count > 1) _after.Add("Spin to decide", Spin);
        if (cards.Count > 1 && !_winnings && _window.Together.MayPoll) _after.Add("Let the party vote", () => _window.Together.PollOn("What should we watch?", _line.Select(c => c.Prize.Name)));
        if (!_final && !_winnings) _after.Add(_players > 1 ? "Play this turn again" : "Play again", Round);
        _after.Add(_winnings ? "Back" : "Other games", Hub);
        if (cards.Count == 0) { _downHere = true; _after.Active = true; }
        lock (scene) scene.Start();
    }
    private bool Keeps => _players > 1 && !_final && !_winnings;

    private void Chosen(Prize p)
    {
        if (!Keeps) { Watch(p); return; }
        _kept.Add(p);
        if (++_turn < _players) { Round(); return; }
        _final = true;
        Head("Which one will it be?", "Choose together, or let the wheel decide.");
        var all = _kept.DistinctBy(k => k.Key).ToList();
        if (all.Count == 1) Head("You all want this", "");
        Line([.. all.Select((k, i) => (k, Pose3.Of(new((i - (all.Count - 1) / 2f) * 1.2f, -3, -6), 0, 0, 0, 0.6f)))]);
    }

    private void Spin()
    {
        Tell(null);
        Enter(At.Game, new WheelScene([.. _line.Select(c => c.Prize)], even: true));
        Head("Spin to decide", "");
    }

    /// <summary>Opens the page of a title, with where it can be watched, or plays a video.</summary>
    private async void Watch(Prize p)
    {
        if (p.Title >= 0) { _open(p.Title); return; }
        if (p.Video is not { } video) return;
        if (await _window.Guide.Play(video) is { } wrong && !_closed) Sub(wrong);
    }

    private void Hub()
    {
        _rip.Cancel();
        (_final, _winnings, _turn) = (false, false, 0);
        Tell(null);
        Enter(At.Hub, _ring);
        _head.Text = "Play for what to watch";
        Sub(_said);
        Options();
        Row(1);
    }

    private void ShowWinnings()
    {
        _winnings = true;
        Head("Your winnings", "");
        var all = Winnings.Take(12).ToList();
        Line([.. all.Select((k, i) => (k, Pose3.Of(new((i - (all.Count - 1) / 2f) * 0.8f, -3, -6), 0, 0, 0, 0.6f)))]);
    }

    // ---- What the page says ----

    private void Options()
    {
        var at = _options.Index;
        _options.Clear();
        _options.Add(_players == 1 ? "Players: 1" : $"Players: {_players}, taking turns", () => { _players = _players % 6 + 1; Options(); }, 21);
        _options.Add("New mix", () => { if (_wish.Id == "videos") Choose(_wish); else { _shuffle = Random.Shared.Next(); Refill(true); } }, 21);
        if (_find?.HasHelp == true) _options.Add(_window.Settings.FairHelp ? "Assistant picks: On" : "Assistant picks: Off", () => { _window.Settings.FairHelp = !_window.Settings.FairHelp; _window.Settings.Save(); Options(); if (_window.Settings.FairHelp) Refill(true); }, 21);
        _options.Add($"Crane: {(_machine is { } m ? CraneLook.Of(m).Name : "Another each time")}", () => { _machine = _machine is { } was ? CraneLook.All.SkipWhile(l => l.Kind != was).Skip(1).FirstOrDefault()?.Kind : CraneLook.All[0].Kind; Options(); Row(2); }, 21);
        if (Winnings.Count > 0) _options.Add("Winnings", ShowWinnings, 21);
        _options.Focus(at);
    }

    private void Row(int row)
    {
        _row = row;
        (_wishes.Active, _options.Active) = (row == 0, row == 2);
        for (var i = 0; i < _cards.Count; i++)
        {
            var on = row == 1 && i == _pick;
            var (box, name, mark) = _cards[i];
            box.Background = new SolidColorBrush(on ? Color.FromArgb(240, 0x33, 0x2A, 0x52) : Color.FromArgb(170, 0x16, 0x13, 0x26));
            box.BorderBrush = on ? Ui.Accent : Brushes.Transparent;
            name.Foreground = on ? Ui.Text : Ui.Dim;
            mark.Fill = on ? Ui.Accent : Ui.Dim;
        }
        _about.Text = row switch
        {
            0 => "What do you want to win? Or hold the microphone button and say it.",
            2 when _options.Index == 0 => "Everyone takes a turn and keeps one. Then you choose between those.",
            2 when _find?.HasHelp == true && _options.Index == 2 => "The assistant adds titles that fit what you ask for.",
            2 when _options.Index == (_find?.HasHelp == true ? 3 : 2) => _machine is { } m ? CraneLook.Of(m).How : "The machine for Crane games.",
            2 => " ",
            _ => Toys0[_pick].About,
        };
        Hint();
    }

    private void Tell(Prize? p)
    {
        _on = p;
        if (p is null) { Ui.Animate(_info, OpacityProperty, 0, 160); return; }
        var c = FairFrame.Rare[(int)p.Rarity];
        (_rare.Text, _rare.Foreground) = (p.Rarity.ToString(), new SolidColorBrush(Color.FromRgb((byte)(255 * Math.Min(1, c.X * 0.7f + 0.3f)), (byte)(255 * Math.Min(1, c.Y * 0.7f + 0.3f)), (byte)(255 * Math.Min(1, c.Z * 0.7f + 0.3f)))));
        (_name.Text, _facts.Text, _why.Text) = (p.Name, p.Detail, p.Why);
        Shown();
    }
    private void Tell(string name, string about) { _on = null; (_rare.Text, _name.Text, _facts.Text, _why.Text) = ("", name, about, ""); Shown(); }
    private void Shown()
    {
        foreach (var t in new[] { _rare, _why }) t.Visibility = t.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Ui.Animate(_info, OpacityProperty, 1, 220);
    }

    private void Hint()
    {
        _hints.Child = null;
        if (_at != At.Hub && !_downHere && _view.Scene is { } scene && InHand.With != Hand.Mouse)
        {
            List<(Nav Key, string Does)> all;
            lock (scene) all = [.. scene.Hints];
            static bool Across(Nav k) => k is Nav.Left or Nav.Right;
            if (InHand.With == Hand.Controller)
            {
                static PadButton[] Of(Nav k) => k switch { Nav.Select => [PadButton.South], Nav.Down => [PadButton.Down], Nav.Up => [PadButton.Up], _ => [PadButton.Left, PadButton.Right] };
                if (all.Count > 0) _hints.Child = PadGlyph.Row(InHand.Pad, 28, [.. all.Select(h => (Of(h.Key), h.Does))]);
            }
            else if (all.Count > 0)
            {
                var line = new TextBlock { FontFamily = Ui.Font, FontSize = 20 };
                foreach (var (k, does) in all)
                {
                    if (line.Inlines.Count > 0) line.Inlines.Add("          ");
                    line.Inlines.Add(new System.Windows.Documents.Run(Across(k) ? "←  →" : k == Nav.Down ? "↓" : InHand.Name(k) ?? "OK") { Foreground = Ui.Text, FontWeight = FontWeights.SemiBold });
                    line.Inlines.Add(new System.Windows.Documents.Run("   " + does) { Foreground = Ui.Dim });
                }
                _hints.Child = line;
            }
        }
        _hints.Background = _hints.Child is null ? null : HintBack;
    }
    private static readonly Brush HintBack = new SolidColorBrush(Color.FromArgb(185, 5, 5, 11));

    // ---- Keys, controller, mouse and voice ----

    private void Do(Action<FairScene> what) { if (_view.Scene is { } s) Do(s, what); }
    private static void Do<T>(T scene, Action<T> what) where T : FairScene { lock (scene) what(scene); }

    public override bool OnNav(Nav key)
    {
        Touch();
        if (_at == At.Hub) return InHub(key);
        if (_downHere)
        {
            if (key == Nav.Up && _line.Count > 0) { (_downHere, _after.Active) = (false, false); Hint(); return true; }
            if (key == Nav.Back) { Hub(); return true; }
            return _after.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
        }
        if (_at == At.Line && key == Nav.Down) { _downHere = _after.Active = true; Hint(); return true; }
        var used = false;
        Do(s => used = s.OnNav(key));
        if (used) return true;
        if (key == Nav.Back) { Hub(); return true; }
        return key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
    }

    private bool InHub(Nav key)
    {
        switch (key)
        {
            case Nav.Up when _row > 0: Sounds.Play(Cue.Move); Row(_row - 1); return true;
            case Nav.Down when _row < 2: Sounds.Play(Cue.Move); Row(_row + 1); return true;
            case Nav.Down: return true;
            case Nav.Up: return false;
        }
        if (_row != 1) { var used = (_row == 0 ? _wishes : _options).OnNav(key); if (used && _at == At.Hub) Row(_row); return used || key is Nav.Left or Nav.Right; }
        switch (key)
        {
            case Nav.Left or Nav.Right:
                var to = Math.Clamp(_pick + (key == Nav.Left ? -1 : 1), 0, _cards.Count - 1);
                if (to != _pick) { _pick = to; Sounds.Play(Cue.Move); Row(1); }
                return true;
            case Nav.Select: Play(Toys0[_pick]); return true;
        }
        return false;
    }

    public override void SetActive(bool active) { if (!active) (_wishes.Active, _options.Active) = (false, false); else if (_at == At.Hub) Row(_row); }

    private Vector2 Here(Point p) => new((float)(p.X / Math.Max(1, _wide.ActualWidth) * 2 - 1), (float)(1 - p.Y / Math.Max(1, _wide.ActualHeight) * 2));
    private void Moved(Point p)
    {
        if (Pointer.Hidden) return;
        Touch();
        if (!_pressed) { Do(s => s.Point(Here(p))); return; }
        if (!_pulls && (p - _down).Length < 12) return;
        _pulls = true;
        Do(s => { s.Point(Here(p)); s.Pull(Here(_down), Here(p)); });
    }

    /// <summary>With each picture: a game that takes the stick of a controller gets it.</summary>
    private void Steer()
    {
        if (_view.Scene is not { } scene) return;
        var takes = _window.PagesVisible && _window.KeyPage == this && scene.Sticks;
        _window.Pads.StickFree = takes;
        var stick = takes ? _window.Pads.Stick : default;
        if (stick.Length() < 0.18f) stick = default; else Touch();
        lock (scene) scene.Stick = new(stick.X, -stick.Y);
    }

    SpokenBox? ITakesSpeech.Box => _at == At.Game ? null : new(SpokenField.Words, Ask) { Commands = true, Says = "Say what you want to play for, such as “funny films from the eighties”" };

    /// <summary>The lines of the menu.</summary>
    public IEnumerable<MenuItem> Items()
    {
        if (_on is { } p && _at == At.Line) yield return new(p.Title >= 0 ? "Details" : "Play", () => Watch(p)) { Icon = MenuIcons.About, Value = () => TitleMenus.Short(p.Name) };
        if (_at == At.Line && _line.Count > 1 && _window.Together.MayPoll) yield return new("Let the party vote", () => _window.Together.PollOn("What should we watch?", _line.Select(c => c.Prize.Name))) { Icon = PartyLook.Poll, Help = "Asks everyone to choose between these." };
        if (_at != At.Hub) yield return new("Other games", Hub) { Icon = MenuIcons.Previous };
    }

    internal Browsing Looks() => new(AppId) { Name = Card.Name, Title = _on?.Name ?? (_at == At.Hub ? Card.Name : _toy.Name), Detail = Card.Name };

    // ---- Coming and going ----

    private void Touch() { _touched = Stopwatch.GetTimestamp(); Run(); }
    private void Run()
    {
        if (_closed) return;
        _tick.IsEnabled = IsVisible;
        _view.Runs = IsVisible && _window.PagesVisible && Stopwatch.GetElapsedTime(_touched).TotalSeconds < RestAfter;
        if (!_view.Runs || _window.KeyPage != this) _window.Pads.StickFree = false;
    }
    public override void OnShown() { Touch(); if (_crane is not null && !_closed) FromCrane(); else if (_at == At.Hub) Options(); }
    public override void OnHidden() => _window.Pads.StickFree = false;
    public override void OnLeaving() => _view.Runs = false;

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _tick.Stop();
        _look.Cancel();
        _rip.Cancel();
        _window.Pads.StickFree = false;
        _view.Close();
        if (_view.Scene is IDisposable scene) lock (scene) scene.Dispose();
    }

#if DEBUG
    /// <summary>Plays a game many times without a picture, with somebody who presses at random: how much is won, how good it is, and how long it takes.</summary>
    private static string Trial(string id, List<Prize> prizes)
    {
        var toy = Toys0.First(t => t.Id == id);
        FairScene.Quiet = true;
        const int times = 60;
        var won = new List<IReadOnlyList<(Prize Prize, Pose3 Seen)>>();
        double lasted = 0, longest = 0;
        for (var n = 0; n < times; n++)
        {
            var chance = new Random(n);
            var some = PrizeOdds.Some([.. prizes.Select(p => p.Rarity)], id switch { "darts" => 15, "wheel" => 12, "drop" => 9, "striker" => 6, _ => 3 }, chance).Select(i => prizes[i]).ToList();
            var scene = id == "packs" ? new PackScene(PackKind.All) : toy.Begin!(some);
            var over = false;
            scene.Ended += w => { won.Add(w); over = true; };
            if (scene is PackScene pack) pack.Took += _ => pack.Fill([.. PrizeOdds.Open([.. prizes.Select(p => p.Rarity)], chance).Select(i => prizes[i])]);
            double t = 0, next = 1;
            while (!over && t < 180)
            {
                scene.Step(1 / 60f, 16f / 9);
                scene.Hear();
                t += 1 / 60d;
                if (t < next) continue;
                next = t + 0.3 + chance.NextDouble();
                scene.OnNav(chance.Next(3) == 0 ? Nav.Select : (Nav[])[Nav.Left, Nav.Right, Nav.Up, Nav.Down] is var ways ? ways[chance.Next(4)] : Nav.Up);
            }
            lasted += t;
            longest = Math.Max(longest, t);
            (scene as IDisposable)?.Dispose();
        }
        FairScene.Quiet = false;
        return $"trial {id}: ended {won.Count} of {times}, {lasted / times:0} s each, longest {longest:0} s, won {string.Join(" ", won.GroupBy(w => w.Count).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}, {string.Join(" ", won.SelectMany(w => w).GroupBy(w => w.Prize.Rarity).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}";
    }

    internal Task Still(bool on) => _view.Still(on);
    /// <summary>For scripts: goes to a game at once, or presses on.</summary>
    internal string Try(string arg)
    {
        Touch();
        if (Toys0.FirstOrDefault(t => t.Id == arg) is { } toy) { Hub(); Play(toy); }
        else if (arg.StartsWith("trial ", StringComparison.Ordinal)) return Trial(arg[6..], _prizes);
        else if (arg == "hub") Hub();
        else if (arg.StartsWith("door ", StringComparison.Ordinal)) _ = DoorScene.Save(System.IO.Path.Combine(Settings.Folder, arg[5..]));
        else if (arg == "won") Won([.. _prizes.OrderByDescending(p => p.Rarity).Take(5).Select((p, i) => (p, Pose3.Of(new(i - 2, 0, -5))))]);
        else if (arg.StartsWith("ask ", StringComparison.Ordinal)) Ask(arg[4..]);
        else if (arg.StartsWith("point ", StringComparison.Ordinal)) { var v = arg[6..].Split(' ').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); Do(s => s.Point(new(v[0], v[1]))); }
        return $"fair: {_at} {_toy.Id}, “{_wish.Name}”, {_prizes.Count} prizes ({string.Join(' ', _prizes.GroupBy(p => p.Rarity).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}), on {_on?.Name}, line {_line.Count}, {_view.Describe()}";
    }
#endif
}
