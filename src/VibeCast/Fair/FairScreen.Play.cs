using System.Numerics;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The packs, the games, and what is won.</summary>
internal sealed partial class FairScreen
{
    private readonly Dictionary<string, Task<Filled>> _packs = [];
    private CancellationTokenSource _look = new();
    private PackKind? _pack;
    private FairGame? _game;
    private List<Prize> _filled = [];
    private readonly HashSet<string> _seen = [];
    private IReadOnlyList<(Prize Prize, Pose3 Seen)> _line = [];
    private int _go; // Each step to another place makes what still loads for the old one void.
    private bool _final, _winnings;

    // ---- Choosing and making packs ----

    private List<PackKind> Kinds => [PackKind.Make, .. OwnHere, PackKind.Mix, .. _find?.Kinds() ?? [.. PackKind.All.Where(k => k.Wish.Kind != PrizeKind.Game)]];

    private void Home() => Home(null);
    private void Home(string? wrong)
    {
        ++_go;
        (_final, _winnings, _line) = (false, false, []);
        var kinds = Kinds;
        var at = kinds.FindIndex(k => k.Id == _pack?.Id);
        var scene = Tickets(kinds, at > 0 ? at : kinds.IndexOf(PackKind.Mix));
        Enter(At.Home, scene);
        if (wrong is null) Head(HomeHead(), "Or say what you feel like, and it becomes a ticket.");
        else Head("Your ticket couldn't be made", wrong, bad: true);
        lock (scene) scene.Start();
    }

    private TicketScene Tickets(IReadOnlyList<PackKind> kinds, int on, bool make = false)
    {
        var scene = new TicketScene(kinds, on, make, k => _find?.Marks(k) ?? []);
        scene.Picked += k => { if (_view.Scene == scene && _at != At.Table) Tell(k); }; // On the table their names are below them.
        scene.Took += k => { if (_view.Scene == scene) Take(k); };
        return scene;
    }

    private void Take(PackKind k)
    {
        if (k.Id == PackKind.Make.Id) { Write(); return; }
        if (_at != At.Table && Group && Place(k)) return;
        if (_at == At.Table && !MayShoot) { Head(_head.Text, _shooter is null ? "Press Take a shot, and the light picks who plays." : $"{NameOf(_shooter)} is playing now."); return; }
        Choose(k);
    }

    private void Write()
    {
        WriteScreen? page = null;
        var pad = new WordPad("Such as “heist films from the nineties”", "Make it", 120, false, text => { if (page is not null && _window.Page == page) _window.CloseScreen(); Ask(text); });
        _window.Open(page = new WriteScreen("What do you want to play for?", Ui.Label("Anything you like. Or hold the microphone button and say it.", 20, Ui.Dim), pad));
    }

    /// <summary>Somebody said or typed what they want: a ticket is printed for it, before their eyes.</summary>
    private async void Ask(string said)
    {
        if (string.IsNullOrWhiteSpace(said) || _closed) return;
        if (_find is not { } find) { _early = said; Head(_head.Text, "Loading…"); return; }
        var go = ++_go;
        if (_sheet.Visibility == System.Windows.Visibility.Visible) CloseSheet();
        var kind = PackKind.Of(find.Read(said), from: find.Sources);
        _making = kind;
        _packs.Remove(kind.Id); // Asked for once more, there may be something else in it.
        var scene = Tickets([PackKind.Make, kind, .. Kinds.Skip(1).Where(k => k.Id != kind.Id)], 1, make: true);
        Enter(At.Make, scene);
        Tell((Prize?)null);
        var helps = _window.Settings.FairHelp && find.HasHelper;
        Head("Making your ticket", helps ? $"The Assistant is finding “{Cut(SpokenChange.Last(said))}”…" : $"Looking for “{Cut(SpokenChange.Last(said))}”…");
        var filled = await Get(kind);
        if (_closed || go != _go) return;
        if (filled.How == Helped.TakenBack) { TakeBack(); Head("Okay, never mind", "Choose a ticket, or say what you feel like."); return; }
        if (filled.All.Count == 0)
        {
            _packs.Remove(kind.Id);
            Toys.Play("fair-miss", 0.5, 0.8f, 1);
            var why = string.Join(' ', new[] { filled.Said, filled.Wrong }.OfType<string>());
            Home(why);
            find.Aloud($"Your ticket couldn't be made. {why}");
            return;
        }
        var made = PackKind.Of(kind.Wish, filled.Name, FairPrizes.Belongs(kind, filled.All)) with { About = $"“{Cut(SpokenChange.Last(said))}”  ·  {Counts(filled.All)}" };
        _packs.Remove(kind.Id);
        _packs[made.Id] = Task.FromResult(filled);
        AddOwn(made);
        _making = made;
        scene.Sealed += k =>
        {
            if (_view.Scene != scene || go != _go) return;
            (_pack, _making) = (k, null);
            Enter(At.Home, scene);
            // Both count: that nobody understood it, and that something else came in its place.
            var how = filled.How == Helped.Failed ? $"{filled.Said ?? "The Assistant didn't answer."}{(filled.Wrong is null ? " This was found by its words only." : "")}" : filled.Wrong is null ? How(filled.How) : "";
            var line = $"{how} {filled.Wrong}".Trim();
            Head("Your ticket is ready", line, bad: filled.How == Helped.Failed || filled.Wrong is not null);
            if (filled.How == Helped.Failed || filled.Wrong is not null) find.Aloud(line);
            Tell(k);
        };
        lock (scene) scene.Seal(made);
    }

    /// <summary>"Never mind", or Back: the ticket that is being made is forgotten, and no longer worked on. False when there is none.</summary>
    internal bool TakeBack()
    {
        if (_early is not null) { _early = null; return true; }
        if (_at != At.Make) return false;
        _asking?.Cancel();
        if (_making is { } made)
        {
            // While it is being printed it is among the kept ones already.
            if (_own.RemoveAll(o => o.Id == made.Id) > 0) KeepOwn();
            _packs.Remove(made.Id);
            _making = null;
        }
        if (Group && Waits is null) Table(); else Home(); // Whoever still needs a ticket chooses again.
        return true;
    }
    private CancellationTokenSource? _asking;
    private PackKind? _making;

    private static string Cut(string s) => s.Trim() is var t && t.Length > 60 ? t[..58].TrimEnd() + "…" : t;
    private static string How(Helped how) => how switch
    {
        Helped.Yes => "Picked by the Assistant.",
        Helped.Nobody => "Found by its words only. With the Assistant plugin set up, it understands what you mean.",
        _ => "Found by its words only, as Assistant picks is off.",
    };
    private static string Counts(List<Prize> all) => string.Join(", ", all.GroupBy(p => p.Title < 0 ? p.Video is { Kind: PickKind.Game } ? 3 : 2 : p.Kind == CraneKindOf.Series ? 1 : 0).OrderBy(g => g.Key)
        .Select(g => $"{g.Count()} {(g.Key, g.Count() == 1) switch { (0, true) => "film", (0, _) => "films", (1, _) => "series", (2, true) => "video", (2, _) => "videos", (_, true) => "game", _ => "games" }}"));

    /// <summary>What is in a pack. It is looked for once, until something about it is changed.</summary>
    private Task<Filled> Get(PackKind k)
    {
        if (_packs.TryGetValue(k.Id, out var there) && !there.IsCanceled && !there.IsFaulted) return there;
        return _packs[k.Id] = Fill(k.Wish.Asked.Length > 0 ? (_asking = CancellationTokenSource.CreateLinkedTokenSource(_look.Token)).Token : _look.Token);
        async Task<Filled> Fill(CancellationToken ct)
        {
            var find = await Found;
            var asked = k.Wish.Asked.Length > 0;
            try
            {
                return await find.FillAsync(k.Wish, Random.Shared.Next(), asked && _window.Settings.FairHelp, k.From, ct);
            }
            catch (WishTakenBack) { return new([], Helped.TakenBack, "", null); }
            catch (OperationCanceledException) { return new([], Helped.Not, "", "Cancelled."); }
        }
    }

    /// <summary>The sources, the rule or the luck are others now.</summary>
    /// <param name="all">What was in the packs is no longer right. Otherwise only its rarity changes.</param>
    private void Changed(bool all)
    {
        if (all)
        {
            _look.Cancel();
            _look = new();
            // A ticket with sources of its own stays as it is.
            foreach (var (id, t) in _packs.ToList()) if (!t.IsCompletedSuccessfully || PackKind.Asks(id).From.Count == 0) _packs.Remove(id);
        }
        else if (_find is { } find) foreach (var t in _packs.Values) if (t.IsCompletedSuccessfully) find.Rate(t.Result.All);
        Options();
    }

    // ---- Choosing a game ----

    private async void Choose(PackKind k)
    {
        var go = ++_go;
        (_pack, _final, _winnings, _filled) = (k, false, false, []);
        Tell((Prize?)null);
        lock (_ring) _ring.Set([]);
        Enter(At.Games, _ring);
        _gameAbout.Text = _games.On?.About ?? "";
        _since = System.Diagnostics.Stopwatch.GetTimestamp();
        Head(k.Name, "Collecting the prizes…");
        var filled = await Get(k);
        if (_closed || go != _go || _at != At.Games) return;
        _filled = filled.All;
        if (filled.All.Count == 0) _packs.Remove(k.Id); // The next time it may be found.
        lock (_ring) _ring.Set(filled.All);
        Head(k.Name, bad: filled.All.Count == 0, line: filled.All.Count == 0 ? filled.Wrong ?? "Nothing was found." : $"{Counts(filled.All)} to win. Choose how you want to play for them.{(filled.Wrong is { } w ? " " + w : "")}");
    }

    /// <summary>Those that have not been seen here yet, as places in a list.</summary>
    private HashSet<int> Taken(List<Prize> of) => [.. Enumerable.Range(0, of.Count).Where(i => _seen.Contains(of[i].Key))];

    private async void Play(FairGame game)
    {
        var go = ++_go;
        var pack = _pack ??= PackKind.Mix;
        var task = Get(pack);
        PackScene? rip = null;
        if (game.Begin is null && game.Id != "crane") rip = Rip(pack, game);
        var filled = await task;
        if (_closed || go != _go) return;
        _filled = filled.All;
        if (filled.All.Count < game.Needs)
        {
            Toys.Play("fair-miss", 0.5, 0.8f, 1);
            if (rip is not null) Choose(pack);
            Head(pack.Name, bad: true, line: filled.All.Count == 0 ? filled.Wrong! : $"There is too little to win for {game.Name}. Choose another game or another ticket.");
            return;
        }
        _game = game;
        Tell((Prize?)null);
        var luck = PrizeRules.Luck(_window.Settings.FairLuck);
        var rarity = filled.All.Select(p => p.Rarity).ToList();
        if (rip is not null) { lock (rip) rip.Fill([.. PrizeOdds.Open(rarity, Random.Shared, Taken(filled.All), luck).Select(i => filled.All[i])]); return; }
        Sounds.Play(Cue.Select);
        List<Prize> some = [.. PrizeOdds.Some(rarity, game.Places, Random.Shared, Taken(filled.All), luck).Select(i => filled.All[i])];
        if (game.Begin is null) { Cranes(some); return; }
        Enter(At.Game, game.Begin(some));
        Head(Turn(game.Name), pack.Name);
    }

    private PackScene Rip(PackKind pack, FairGame game)
    {
        _game = game;
        Tell((Prize?)null);
        var scene = new PackScene(pack);
        scene.Shown += p => { if (_view.Scene == scene) { Tell(p); Got(p); } };
        Enter(At.Rip, scene);
        Head(Turn(pack.Name), "Five cards");
        return scene;
    }
    private string Turn(string name) => Group && _shooter is { } s ? $"{NameOf(s)}: {name}" : name;
    private void Got(Prize p) { _seen.Add(p.Key); _last = p.Name; Said(); }

    // ---- The crane machines, which have a page of their own ----

    private static int _machine = Random.Shared.Next(CraneLook.All.Length);
    private FairCranes? _crane;
    private readonly List<Prize> _caught = [];

    private void Cranes(List<Prize> all)
    {
        var some = all.DistinctBy(p => p.Key).ToDictionary(p => p.Key);
        _caught.Clear();
        var page = _crane = new(_window, [.. some.Values.Select(p => new CranePrize(p.Key, p.Name)
        {
            About = p.Detail, Rarity = (CraneRarity)p.Rarity, Form = CraneForm.Auto, Kind = p.Kind, Year = p.Year, Story = p.Story.Length > 0 ? p.Story : null, Detail = p.Line.Length > 0 ? p.Line : null,
        })], _machine)
        {
            Cover = (p, ct) => Cover(some[p.Id], ct), Player = Group && _shooter is { } s ? NameOf(s) : null, Turned = Said,
            Caught = g => { if (_caught.All(c => c.Key != g.Id)) { _caught.Add(some[g.Id]); Got(some[g.Id]); } },
        };
        _window.Open(page);
        if (_window.Page != page) { _crane = null; Choose(_pack!); } // Such as in a party whose host decides.
    }

    /// <summary>Back from the machines, after the last try or before the first.</summary>
    private void FromCrane()
    {
        var (began, page) = (_crane!.Left < FairCranes.Most, _crane);
        (_machine, _crane) = (Array.FindIndex(CraneLook.All, l => l.Kind == page.Kind), null);
        if (!began) { Choose(_pack!); return; }
        Won([.. _caught.Select((p, i) => (p, Fan(i, _caught.Count, 1.2f)))]);
    }
    private static Pose3 Fan(int i, int of, float gap) => Pose3.Of(new((i - (of - 1) / 2f) * gap, -3, -6), 0, 0, 0, 0.6f);

    private static async Task<byte[]?> Cover(Prize p, CancellationToken ct)
    {
        // The picture of its card has the sign of its app or console already.
        var front = p.Box is { } box ? await box(ct).ConfigureAwait(false) : await p.Poster(ct).ConfigureAwait(false) is { IsFrozen: true } plain ? FairArt.Jpeg(plain) : null;
        if (front is { Length: > 0 }) return p.Mark is { } mark ? await FairArt.Stamped(front, mark, ct).ConfigureAwait(false) : front;
        if (await p.Picture.LoadAsync(ct).ConfigureAwait(false) is not { } pixels) return null;
        return FairArt.Jpeg(BitmapSource.Create(FairPainter.Wide, FairPainter.High, 96, 96, PixelFormats.Bgr32, null, pixels, FairPainter.Wide * 4));
    }

    // ---- What was won ----

    private void Won(IReadOnlyList<(Prize Prize, Pose3 Seen)> won)
    {
        // A pack that is nearly used up gets others the next time. One that somebody wished for stays, as it took its time.
        if (_pack is { Wish.Asked: "" } p0 && _filled.Count > 0 && Taken(_filled).Count * 2 > _filled.Count) _packs.Remove(p0.Id);
        if (won.Count == 0) { Line([], "Nothing won this time", "Another try costs nothing."); return; }
        foreach (var (p, _) in won) { Winnings.RemoveAll(w => w.Key == p.Key); Winnings.Insert(0, p); }
        if (Winnings.Count > 40) Winnings.RemoveRange(40, Winnings.Count - 40);
        if (_final) { Line([won[0]], "This is it", "The wheel has decided."); return; }
        if (Group) Line(won, won.Count > 1 ? "Keep one for the table" : "You won this", "In the end you all choose between what was kept.");
        else Line(won, won.Count > 1 ? "Choose your prize" : "You won this", "");
    }

    private void Line(IReadOnlyList<(Prize Prize, Pose3 Seen)> cards, string head, string line)
    {
        ++_go;
        _line = cards;
        Tell((Prize?)null);
        var keeps = Group && !_final && !_winnings;
        var scene = new LineScene(cards) { Does = keeps ? "Keep" : null! };
        scene.Picked += p => { if (_view.Scene == scene) Tell(p); };
        scene.Chosen += p => { if (_view.Scene == scene) { if (keeps) Keep(p); else Watch(p); } };
        Enter(At.Line, scene);
        Head(head, line);
        _after.Clear();
        if (_final && cards.Count > 1) _after.Add("Spin to decide", Spin).Icon(MenuIcons.Restart);
        if (cards.Count > 1 && !_winnings && _window.Together.MayPoll) _after.Add("Let the party vote", Vote).Icon(PartyLook.Poll);
        if (!_final && !_winnings && !Group) { _after.Add("Play again", () => Play(_game!)).Icon(MenuIcons.Restart); _after.Add("Another game", () => Choose(_pack!)).Icon(MenuIcons.Pad); }
        if (keeps && cards.Count == 0) _after.Add("Back to the table", () => Keep(null));
        _after.Add(Group ? "Table" : _winnings ? "Done" : "Another ticket", () => { if (Group && !keeps) Table(); else if (keeps) Keep(null); else Home(); }).Icon(MenuIcons.Previous);
        if (keeps && cards.Count == 0) _after.Children.RemoveAt(_after.Children.Count - 1);
        if (cards.Count == 0) { _downHere = _after.Active = true; Hint(); }
        lock (scene) scene.Start();
    }
    private void Vote() => _window.Together.PollOn("What should we watch?", _line.Select(c => c.Prize.Name));

    private void Spin()
    {
        ++_go;
        Tell((Prize?)null);
        _game = FairGame.All.First(g => g.Id == "wheel");
        Enter(At.Game, new WheelScene([.. _line.Select(c => c.Prize)], even: true));
        Head("Spin to decide", "");
    }

    /// <summary>Opens the page of a title, with where it can be watched, plays a video or starts a game.</summary>
    private async void Watch(Prize p)
    {
        if (p.Title >= 0) { _open(p.Title); return; }
        if (p.Video is not { } video) return;
        if (await _window.OverPage(p.Start ?? (() => _window.Guide.Play(video))) is not { } wrong) return;
        VlcEngine.Log($"fair: {p.Key} didn't open: {wrong}");
        if (!_closed) Head(_head.Text, _line.Count > 1 ? $"{wrong} Choose another prize." : wrong);
    }

    private void ShowWinnings()
    {
        _winnings = true;
        var all = Winnings.Take(12).ToList();
        Line([.. all.Select((k, i) => (k, Fan(i, all.Count, 0.8f)))], "Your winnings", "They stay here until VibeCast closes.");
    }

    // ---- The menu ----

    public IEnumerable<MenuItem> Items()
    {
        if (_on is { } p && _at == At.Line) yield return new(p.Title >= 0 ? "Details" : "Play", () => Watch(p)) { Icon = MenuIcons.About, Value = () => TitleMenus.Short(p.Name) };
        if (_at == At.Line && _line.Count > 1 && _window.Together.MayPoll) yield return new("Let the party vote", Vote) { Icon = PartyLook.Poll, Help = "Asks everyone to choose between these." };
        yield return new("Make your own ticket", Write) { Icon = MenuIcons.Plus, Help = "Say or type what you want to play for." };
        yield return new("Prizes from", ShowSources) { Icon = MenuIcons.Screen, Value = SourcesSay };
        yield return new("Rarity", ShowRarity) { Icon = MenuIcons.Heart, Value = () => RuleName };
        if (_find?.HasHelper == true) yield return new("Assistant picks", () => { _window.Settings.FairHelp = !_window.Settings.FairHelp; _window.Settings.Save(); }, Then.Stay) { Icon = MenuIcons.Microphone, On = () => _window.Settings.FairHelp, Help = "The Assistant works out what you mean when you ask for something." };
        if (_at is not (At.Home or At.Table)) yield return new("Other tickets", () => { if (Group) Table(); else Home(); }) { Icon = MenuIcons.Previous };
    }
}
