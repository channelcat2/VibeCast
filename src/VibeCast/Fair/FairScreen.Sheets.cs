using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What can be set: where prizes come from, what makes them rare, and who plays.</summary>
internal sealed partial class FairScreen
{
    private readonly Border _sheet = new() { Background = new SolidColorBrush(Color.FromArgb(212, 7, 5, 16)), Visibility = Visibility.Collapsed };
    private readonly TextBlock _sheetHead = Centred(Ui.Label("", 46, bold: true)), _sheetSub = Centred(Ui.Label("", 23)), _sheetFoot = Centred(Ui.Label("", 24, Ui.Accent, true)), _sheetNote = Centred(Ui.Label("", 19, Ui.Dim));
    private readonly FairTiles _choices = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _shows = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private Action? _closes;

    private UIElement SheetBody()
    {
        var all = Ui.Stack(_sheetHead, _sheetSub.Margin(0, 8, 0, 26), _choices, _shows.Margin(0, 22, 0, 0), _sheetFoot.Margin(0, 20, 0, 0), _sheetNote.Margin(0, 8, 0, 30));
        (all.VerticalAlignment, all.HorizontalAlignment) = (VerticalAlignment.Center, HorizontalAlignment.Center);
        _sheet.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _sheet.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_sheet.IsMouseDirectlyOver) CloseSheet(); };
        _choices.Clicked += Touch;
        return all;
    }

    private void OpenSheet(string head, string about, Action? closes)
    {
        _choices.Clear();
        _shows.Children.Clear();
        (_sheetHead.Text, _sheetSub.Text, _sheetFoot.Text, _sheetNote.Text, _closes) = (head, about, "", "", closes);
        _sheet.Opacity = 0;
        foreach (var e in Under) Ui.Animate(e, OpacityProperty, 0, 150); // Only the packs shine through.
        _sheet.Visibility = Visibility.Visible;
        Ui.Animate(_sheet, OpacityProperty, 1, 200);
        Toys.Play("fair-open", 0.5, 0.35f, 1.3f);
    }
    private UIElement[] Under => [_bar, _signBox, _told, _games, _people, _after];
    private void SheetReady(int row, int at) { _choices.Focus(row, at); _choices.Active = true; Hint(); }

    private void CloseSheet()
    {
        if (_sheet.Visibility != Visibility.Visible) return;
        _sheet.Visibility = Visibility.Collapsed;
        _choices.Active = false;
        foreach (var e in Under) Ui.Animate(e, OpacityProperty, 1, 200);
        var then = _closes;
        _closes = null;
        then?.Invoke();
        Hint();
    }

    // ---- The buttons at the top ----

    private void Options()
    {
        var at = _pills.Index;
        _pills.Clear();
        var from = _find?.Sources ?? PrizeSources.Of(_window.Settings.FairFrom, []);
        _pills.Add(SourcesSay(), ShowSources, 21).Show(Icons(from));
        _pills.Add(RuleName, ShowRarity, 21).Show(Gems(Rarity.Rare, 15));
        _pills.Add(InParty ? "Party" : _players == 1 ? "1 player" : $"{_players} players", ShowPlayers, 21).Icon(_players > 1 || InParty ? MenuIcons.People : MenuIcons.Person);
        if (Winnings.Count > 0) _pills.Add("Winnings", ShowWinnings, 21).Icon(MenuIcons.Heart);
        _pills.Focus(Math.Min(at, _pills.Children.Count - 1));
    }
    private string NameOfApp(string id) => _find?.There().FirstOrDefault(t => t.Id == id).Name ?? id;
    private string SourcesSay() => PrizeSources.Says(_find?.Sources ?? [PrizeSources.Video], NameOfApp);
    private string RuleName => PrizeRules.All.First(r => r.Rule == PrizeRules.Rule(_window.Settings.FairRule)).Name;

    /// <summary>The first few of the chosen ones, one over the other.</summary>
    private StackPanel Icons(IReadOnlyList<string> from)
    {
        var all = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var some = from.SelectMany(f => PrizeSources.Groups.Contains(f) ? _find?.There().Select(t => t.Id).Where(t => PrizeSources.Has([f], t)) ?? [] : [f]).Distinct().Take(4).ToList();
        for (var i = 0; i < some.Count; i++) { var one = Icon(some[i], 34); one.Margin = new(i == 0 ? 0 : -10, 0, 0, 0); all.Children.Add(one); }
        if (some.Count == 0) all.Children.Add(MenuIcons.Draw(MenuIcons.Screen, 26, Ui.Text));
        return all;
    }
    /// <summary>The sign of an app on its colours, as a disc.</summary>
    private Grid Icon(string id, double size)
    {
        if (_window.Plugins.Apps.FirstOrDefault(a => a.Id == id) is not { } app) return NeedLook.Logo(id, size, size, size / 2);
        var mark = app.Look.Mark(size * 0.5);
        (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return new() { Width = size, Height = size, Clip = new EllipseGeometry(new Rect(0, 0, size, size)), Background = app.Look.Fill(), Children = { mark } };
    }

    // ---- Where prizes come from ----

    private void ShowSources()
    {
        if (_find is not { } find) return;
        var there = find.There();
        var before = string.Join(",", find.Sources);
        OpenSheet("Where should prizes come from?", "Take everything, or pick your own mix.", () => { Changed(before != string.Join(",", find.Sources)); if (_at == At.Home && before != string.Join(",", find.Sources)) { if (_pack is { From.Count: > 0 } own && !find.Shows(own)) _pack = null; Home(); } });
        var games = there.Any(t => PrizeSources.IsGame(t.Id));
        List<(string Id, string Name, string Mark, string About)> groups = [(PrizeSources.Video, "All video", MenuIcons.Film, "Films, series and videos, wherever they are.")];
        if (games) { groups.Insert(0, (PrizeSources.Everything, "Everything", FairWay.Ticket, "Films, series, videos and your own games.")); groups.Add((PrizeSources.Games, "All games", MenuIcons.Pad, "Only games you have.")); }
        FairTile Tile(string id, string name, FrameworkElement icon, double wide, double high, string about) => new(Ui.Stack(Mid(icon), Centred(Ui.Label(name, 21, bold: true, maxWidth: wide - 20)).Margin(0, 12, 0, 0)), wide, high, () =>
        {
            _window.Settings.FairFrom = PrizeSources.Toggle(find.Sources, id);
            _window.Settings.Save();
            var on = find.Sources.Contains(id);
            Toys.Play(on ? "fair-pick" : "fair-slide", 0.5, 0.8f, on ? 1.1f : 0.8f);
            _choices.Paint();
            Say();
        }, () => find.Sources.Contains(id)) { About = about };
        _choices.Row(groups.Select(g => Tile(g.Id, g.Name, g.Id == PrizeSources.Everything ? Shape(g.Mark, 46, Ui.Accent) : MenuIcons.Draw(g.Mark, 46, Ui.Accent), 260, 142, g.About)));
        foreach (var some in there.Chunk(there.Count > 14 ? 8 : 7)) _choices.Row(some.Select(t => Tile(t.Id, t.Name, Icon(t.Id, 78), 190, 168, "")), some[0] == there[0] ? "Or choose any of these" : null);
        Say();
        SheetReady(0, Math.Max(0, groups.FindIndex(g => find.Sources.Contains(g.Id))));

        void Say()
        {
            var from = find.Sources;
            _sheetFoot.Text = from.Any(PrizeSources.Groups.Contains) ? groups.First(g => g.Id == from[0]).About : $"Prizes come from {string.Join(", ", from.Select(NameOfApp))}.";
            _sheetNote.Text = "A ticket you made keeps its own source, and shows here only with that one. What is on a service comes from JustWatch.";
        }
        static FrameworkElement Mid(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }
    }

    // ---- What makes something rare ----

    private int _dealt;
    private void ShowRarity()
    {
        if (_find is not { } find) return;
        OpenSheet("What makes a prize rare?", "The better a prize scores among the others, the rarer it is.", () => Changed(false));
        var s = _window.Settings;
        _choices.Row(PrizeRules.All.Select(r => new FairTile(Centred(Ui.Label(r.Name, 23, bold: true)), 232, 74, () => { s.FairRule = r.Rule.ToString(); Done(); }, () => PrizeRules.Rule(s.FairRule) == r.Rule) { About = r.About }));
        _choices.Row(PrizeRules.Lucks.Select(l => new FairTile(Centred(Ui.Label(l.Name, 23, bold: true)), 232, 74, () => { s.FairLuck = l.Luck.ToString(); Done(); }, () => PrizeRules.Luck(s.FairLuck) == l.Luck)), "How often do rare ones come?");
        Deal();
        SheetReady(0, Math.Max(0, Array.FindIndex(PrizeRules.All, r => r.Rule == PrizeRules.Rule(s.FairRule))));

        void Done() { s.Save(); Toys.Play("fair-deal", 0.5, 0.8f, 1); _choices.Paint(); Deal(); }
        void Deal()
        {
            var (turn, luck) = (++_dealt, PrizeRules.Luck(s.FairLuck));
            _sheetFoot.Text = PrizeRules.All.First(r => r.Rule == PrizeRules.Rule(s.FairRule)).About + ".";
            _sheetNote.Text = "Games have no ratings here, so for them it is mostly luck, their year or whether you have played them.";
            _shows.Children.Clear();
            var i = 0;
            foreach (var p in find.Examples())
            {
                var tone = Tone(p.Rarity);
                var picture = new Border { Width = 150, Height = 225, CornerRadius = new(12), BorderBrush = tone, BorderThickness = new(4), Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x18, 0x30)) };
                var card = Ui.Stack(picture, Gems(p.Rarity, 14).Margin(0, 10, 0, 0), Centred(Ui.Label(p.Rarity.ToString(), 20, tone, true)).Margin(0, 2, 0, 0), Centred(Ui.Label(p.Name, 18, bold: true, maxWidth: 216)), Centred(Ui.Label(p.Reason, 16, Ui.Dim, maxWidth: 216)), Centred(Ui.Label(PrizeRules.Odds(luck, p.Rarity), 17, Ui.Text)).Margin(0, 6, 0, 0));
                picture.HorizontalAlignment = HorizontalAlignment.Center;
                (card.Width, card.Margin) = (224, new(6, 0, 6, 0));
                var from = new TranslateTransform();
                (card.RenderTransform, card.Opacity) = (from, 0);
                Ui.Animate(card, OpacityProperty, 1, 260, 0, 70 * i);
                Ui.Move(from, TranslateTransform.YProperty, 0, 420, 70 * i, 60, new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.6 });
                _shows.Children.Add(card);
                i++;
                _ = Load(p, picture, turn);
            }
        }
        async Task Load(Prize p, Border to, int turn)
        {
            try { if (await p.Poster(_look.Token) is { } b && turn == _dealt && !_closed) to.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; }
            catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { } // Its name stands below.
        }
    }

    // ---- Who plays ----

    private void ShowPlayers()
    {
        OpenSheet("Who is playing?", "With more than one, everyone picks a ticket. Then the light chooses who takes a shot.", null);
        var party = PartyPlays;
        List<FairTile> all = [.. Enumerable.Range(1, 6).Select(n => new FairTile(Ui.Stack(Centred(Ui.Label($"{n}", 46, bold: true)), Centred(Ui.Label(n == 1 ? "Just me" : "On this couch", 17, Ui.Dim))), 176, 136, () => { (_players, _alone) = (n, true); Fresh(); }, () => !InParty && _players == n))];
        if (party) all.Insert(0, new(Ui.Stack(Middle(MenuIcons.Draw(MenuIcons.People, 44, Ui.Accent)), Centred(Ui.Label("The party", 21, bold: true)).Margin(0, 10, 0, 0)), 200, 136, () => { (_players, _alone) = (1, false); Fresh(); }, () => InParty));
        _choices.Row(all);
        SheetReady(0, party ? InParty ? 0 : _players : _players - 1);
        static FrameworkElement Middle(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }
    }
}
