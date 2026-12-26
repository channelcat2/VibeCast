using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What the pages about the needs of a party are drawn with.</summary>
internal static class NeedLook
{
    public const double Wide = 226, Small = 154;
    private static readonly Brush Green = Solid(0x4C, 0xC3, 0x8A);
    private static SolidColorBrush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    /// <summary>The logo of an app on its colours.</summary>
    public static Grid Logo(string app, double wide, double high, double round)
    {
        var clip = new RectangleGeometry(new Rect(0, 0, wide, high), round, round);
        clip.Freeze();
        var mark = ServiceMark.Of(app) is { } m ? m.Draw(wide * 0.62, high * 0.44, Brushes.White) : MenuIcons.Draw(MenuIcons.Pad, high * 0.52, Brushes.White, 1.9);
        (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var fill = AppLook.All.FirstOrDefault(l => (l.App?.Id ?? PartyPlaces.Plex) == app)?.Fill() ?? new LinearGradientBrush(Color.FromRgb(0xB0, 0x3A, 0x8C), Color.FromRgb(0x2B, 0x1E, 0x6B), 45);
        return new Grid { Width = wide, Height = high, Clip = clip, Background = fill, Children = { mark } };
    }

    /// <summary>The colour and the sign of how it stands. Never the colour alone.</summary>
    public static (Brush Tone, string Sign) Sign(string how) => how == HasIs.Ready ? (Green, MenuIcons.Check)
        : how == HasIs.Accept ? (Theming.Accent, MenuIcons.Mail) : HasIs.Lacks(how) ? (Theming.Accent, "M12 5V13.5M12 18.5V18.51") : (Theming.Dim, MenuIcons.Clock);

    public static Border Badge(string drawing, Brush fill, double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = fill, BorderBrush = Theming.Ground, BorderThickness = new Thickness(3),
        Child = Centred(MenuIcons.Draw(drawing, size * 0.5, Theming.OnAccent, 3.2)),
    };

    public static T Centred<T>(T e) where T : FrameworkElement { (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return e; }

    /// <summary>One app: its logo, its name, how it stands, and what a press does.</summary>
    /// <param name="faint">It is not chosen.</param>
    public static FrameworkElement Card(string app, string name, string state, Brush tone, Border? badge, string? press = null, bool faint = false, bool small = false)
    {
        var (wide, high) = small ? (Small, Small * 9 / 16) : (Wide, Wide * 9 / 16);
        var logo = Logo(app, wide, high, 16);
        if (faint) logo.Opacity = 0.45;
        var top = new Grid { Width = wide, Height = high, Children = { logo } };
        if (badge is not null)
        {
            (badge.HorizontalAlignment, badge.VerticalAlignment, badge.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -6, -6));
            top.Children.Add(badge);
        }
        TextBlock Line(string text, double size, Brush ink, bool bold = false) { var t = Ui.Label(text, size, ink, bold, wide); t.TextWrapping = TextWrapping.NoWrap; return t; }
        var all = Ui.Stack(top, Line(name, 22, faint ? Theming.Dim : Ui.Text, true).Margin(2, 10, 0, 0), Line(state, 18, tone).Margin(2, 1, 0, 0));
        if (press is not null)
            all.Children.Add(new LookBorder
            {
                Background = Theming.Accent, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 5, 14, 7), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                Child = Line(press, 19, Theming.OnAccent, true),
            });
        (all.Width, all.Height) = (wide + 8, high + (small ? 68 : 116));
        return all;
    }
}

/// <summary>Starts a party: whom to invite, and what everybody should have for it.</summary>
public sealed class PartyStartScreen : Screen
{
    private const double Side = 110, Width1 = 1724;
    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly PartyStrip _people = new(Width1), _apps = new(Width1);
    private readonly ChipRow _do = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _nobody = Ui.Label("", 22, Theming.Dim, maxWidth: 1300), _help = Ui.Label("Looking for your apps…", 22, Theming.Dim, maxWidth: 1500);
    private readonly HashSet<string> _who = [], _what = [];
    private List<Together.Wanted> _offers = [];
    private int _row = 2;
    private bool _busy, _gone;

    public PartyStartScreen(MainWindow window)
    {
        (_window, _together) = (window, window.Together);
        var all = Ui.Stack(Ui.Label("Start a party", 52, bold: true), Ui.Label("Watch films and play games together. Everyone uses their own accounts.", 24, Theming.Dim).Margin(2, 2, 0, 0),
            Ui.Label("Who's coming?", 28, bold: true).Margin(2, 30, 0, 6), _nobody.Margin(2, 4, 0, 0), _people.Margin(-12, 0, 0, 0),
            Ui.Label("What should everyone have?", 28, bold: true).Margin(2, 22, 0, 2), _help.Margin(2, 0, 0, 10), _apps.Margin(-12, 0, 0, 0), _do.Margin(0, 26, 0, 0));
        (all.HorizontalAlignment, all.VerticalAlignment, all.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Center, new Thickness(Side, 0, 0, 0));
        Children.Add(all);
        _do.Add("Start party", Start, 26).Icon(MenuIcons.Check);
        _do.Add("Cancel", window.CloseScreen, 26).Icon(MenuIcons.Previous);
        foreach (Chip c in _do.Children) c.CornerRadius = new CornerRadius(14);
        _people.Clicked += i => { Go(0); _people.Focus(i); _people.Choose(); };
        _apps.Clicked += i => { Go(1); _apps.Focus(i); _apps.Choose(); };
        _do.Clicked += () => Go(2);
        _together.Changed += Fill;
        Fill();
        Go(_people.Count > 0 ? 0 : 2);
        Look();
    }

    private async void Look()
    {
        _offers = await _together.Offers();
        if (_gone) return;
        foreach (var o in _offers.Where(_together.Suggested)) _what.Add(o.Need.App);
        _help.Text = "VibeCast helps everyone set up what you choose. Anyone who is missing something can still join.";
        Fill();
    }

    private string _shown = "";
    private void Fill()
    {
        var people = _window.Link.People.Where(p => p.Id != _window.Link.Me?.Id).OrderByDescending(p => p.Online).ThenBy(p => p.Name).ToList();
        var now = $"{string.Join('|', people)}#{string.Join('|', _who)}#{string.Join('|', _what)}#{_offers.Count}";
        if (now == _shown) return;
        _shown = now;
        _nobody.Text = people.Count == 0 ? "No one else is on your server yet. You can start the party now and invite people later." : "";
        _nobody.Visibility = people.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _people.Fill(people.Select(p => (Face(p), p.Id, (Action)(() => { if (!_who.Remove(p.Id)) _who.Add(p.Id); Fill(); }))));
        _apps.Fill(_offers.Select(o =>
        {
            var (app, on) = (o.Need.App, _what.Contains(o.Need.App));
            var state = o.Is == HasIs.Ready ? "You have this" : app == PartyItem.Game && o.Is == HasIs.Missing ? "Not installed" : HasIs.Say(o.Is);
            return (NeedLook.Card(app, HasIs.Short(o.Need), state, Theming.Dim, on ? NeedLook.Badge(MenuIcons.Check, Theming.Accent, 44) : NeedLook.Badge(MenuIcons.Plus, Theming.Dim, 44), faint: !on, small: true), app, (Action)(() => { if (!_what.Remove(app)) _what.Add(app); Fill(); }));
        }));
        Go(_row);
    }

    private FrameworkElement Face(Person p)
    {
        var on = _who.Contains(p.Id);
        var face = PartyLook.Member(p, 104, p.Online ? PartyIs.Nothing : PartyIs.Offline);
        face.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = on ? NeedLook.Badge(MenuIcons.Check, Theming.Accent, 42) : NeedLook.Badge(MenuIcons.Plus, Theming.Dim, 42);
        (badge.HorizontalAlignment, badge.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
        var top = new Grid { Width = 136, Children = { face, badge } };
        var name = Ui.Label(p.Name, 21, on ? Ui.Text : Theming.Dim, true, 150);
        var state = Ui.Label(p.Online ? "Online" : "Offline", 17, Theming.Dim);
        name.TextWrapping = TextWrapping.NoWrap;
        name.HorizontalAlignment = state.HorizontalAlignment = HorizontalAlignment.Center;
        var all = Ui.Stack(top, name.Margin(0, 6, 0, 0), state);
        all.Width = 156;
        return all;
    }

    private async void Start()
    {
        if (_busy) return;
        if (_offers.Count == 0) return; // It is still looking.
        _busy = _together.Starting = true;
        try
        {
            if (!await _together.SetNeeds([.. _offers.Where(o => _what.Contains(o.Need.App)).Select(o => o.Need)])) return;
            foreach (var p in _who) await _together.Bring(p);
            if (_who.Count > 0) _together.Note.Show(null, _who.Count == 1 ? $"Invitation sent to {_together.Name(_who.First())}" : $"{_who.Count} invitations sent", "You'll see here when they join.");
            if (!_gone) _window.CloseScreen();
        }
        finally { _busy = _together.Starting = false; }
    }

    private void Go(int row)
    {
        if (row == 0 && _people.Count == 0 || row == 1 && _apps.Count == 0) row = 2;
        _row = row;
        (_people.Active, _apps.Active, _do.Active) = (row == 0, row == 1, row == 2);
    }

    public override bool OnNav(Nav key)
    {
        if (key is Nav.Up or Nav.Down)
        {
            var before = _row;
            var to = _row + (key == Nav.Up ? -1 : 1);
            if (to == 1 && _apps.Count == 0) to += key == Nav.Up ? -1 : 1;
            if (to is >= 0 and <= 2 && !(to == 0 && _people.Count == 0)) Go(to);
            if (_row != before) Sounds.Play(Cue.Move);
            return true;
        }
        return _row switch { 0 => _people.OnNav(key), 1 => _apps.OnNav(key), _ => _do.OnNav(key) || key is Nav.Left or Nav.Right };
    }

    public override void Close() { _gone = true; _together.Changed -= Fill; }
    internal string Describe() => $"start page row={_row} who={string.Join(',', _who.Select(_together.Name))} what={string.Join(',', _what)} offers={string.Join(',', _offers.Select(o => $"{o.Need.App}:{o.Is}"))}";
}

/// <summary>What everybody in the party has and lacks: the steps for whoever is here, and below them everyone at a glance.</summary>
public sealed class PartySetupScreen : Screen
{
    private const double Side = 110, Across = 1700, RowHigh = 92, NameWide = 330, SignsWide = 1000;
    private const int MostRows = 4;
    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly TextBlock _about = Ui.Label("", 25, Theming.Dim, maxWidth: 1500), _help = Ui.Label("", 22, Theming.Dim, maxWidth: 1500), _everyone = Ui.Label("Everyone", 28, bold: true);
    private readonly PartyStrip _steps = new(Across);
    private readonly StackPanel _heads = new() { Orientation = Orientation.Horizontal }, _lines = new();
    private readonly TranslateTransform _slide = new();
    private readonly ChipRow _do = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly List<(string Who, Border Box, Action? Do)> _people = [];
    private readonly Canvas _seen = new() { ClipToBounds = true, Width = Across, HorizontalAlignment = HorizontalAlignment.Left };
    private List<PartyNeed> _needs = [];
    private string _shown = "";
    private int _row, _person;
    private bool _moved;

    public PartySetupScreen(MainWindow window)
    {
        (_window, _together) = (window, window.Together);
        _lines.RenderTransform = _slide;
        _seen.Children.Add(_lines);
        var all = Ui.Stack(Ui.Label("Party setup", 52, bold: true), _about.Margin(2, 2, 0, 0), _steps.Margin(-12, 22, 0, 0), _help.Margin(2, 4, 0, 0), _everyone.Margin(2, 22, 0, 0), _heads.Margin(NameWide + 98, -22, 0, 6), _seen, _do.Margin(0, 22, 0, 0));
        (all.HorizontalAlignment, all.VerticalAlignment, all.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Center, new Thickness(Side, 0, 0, 0));
        _help.Height = 60;
        Children.Add(all);
        _steps.Clicked += i => { Go(0); _steps.Focus(i); Explain(); _steps.Choose(); };
        _do.Clicked += () => Go(2);
        _together.Changed += Fill;
        Fill();
        Go(0);
    }

    private void Fill()
    {
        if (_together.Party is not { Needs: { } needs } party) { _about.Text = "The party is over."; return; }
        var host = _together.IsHost;
        _about.Text = needs.Count == 0 ? host ? "Choose what everyone should have, and VibeCast helps them set it up." : "The host hasn't asked for anything." : _together.NeedsSummary is { Length: > 0 } s ? s : "Checking what everyone has…";
        var now = $"{host}#{string.Join('|', needs)}#{string.Join('|', party.Members.Select(m => $"{_together.Who(m)} {_together.MayAddToPlex(m)} {string.Join(' ', needs.Select(n => _together.IsOf(m, n.App)))}"))}#{string.Join('|', needs.Select(n => _together.BusyWith(n.App)))}";
        if (now == _shown) return;
        _shown = now;
        // What is missing comes first. The order only changes while nobody moves in it.
        if (!_moved || needs.Count != _needs.Count || !needs.All(_needs.Contains)) _needs = [.. needs.OrderByDescending(n => HasIs.Lacks(_together.MineIs(n.App)))];
        _steps.Fill(_needs.Select(n =>
        {
            var how = _together.MineIs(n.App);
            var (tone, sign) = NeedLook.Sign(how);
            var busy = _together.BusyWith(n.App);
            var press = busy is null && how is not (HasIs.Access or HasIs.Unknown) ? _together.Step(n)?.Label : null;
            return (NeedLook.Card(n.App, HasIs.Short(n), busy ?? (how == HasIs.Ready ? "Ready" : how == HasIs.Access ? $"Waiting for {_together.Name(party.Host)}" : how == HasIs.Unknown ? "Checking…" : HasIs.Say(how)), busy is null ? tone : Ui.Text, NeedLook.Badge(busy is null ? sign : MenuIcons.Clock, tone, 44), press),
                n.App, (Action)(() => { if (_together.BusyWith(n.App) is null) _together.Step(n)?.Do(); }));
        }));
        if (!_moved) _steps.Focus(Math.Max(0, _needs.FindIndex(n => HasIs.Lacks(_together.MineIs(n.App)) && _together.MineIs(n.App) != HasIs.Access)));
        FillPeople(party);
        FillButtons(host);
        Go(_row);
    }

    private double Column => Math.Min(150, SignsWide / Math.Max(1, _needs.Count));

    private void FillPeople(Party party)
    {
        _heads.Children.Clear();
        _lines.Children.Clear();
        _people.Clear();
        _everyone.Visibility = _heads.Visibility = _seen.Visibility = _needs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var n in _needs) _heads.Children.Add(new Grid { Width = Column, Children = { NeedLook.Centred(NeedLook.Logo(n.App, 72, 42, 9)) } });
        foreach (var id in party.Members)
        {
            if (_together.Who(id) is not { } who) continue;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new Grid { Width = 84, Children = { NeedLook.Centred(Faces.Of(who, 60)) } });
            var name = Ui.Label(_together.Name(id), 24, bold: true, maxWidth: NameWide - 20);
            var state = Ui.Label(party.Host == id && _together.LackingOf(id).Count == 0 ? $"Host  ·  {_together.Standing(id)}" : _together.Standing(id), 18, Theming.Dim, maxWidth: NameWide - 20);
            name.TextWrapping = state.TextWrapping = TextWrapping.NoWrap;
            var words = Ui.Stack(name, state);
            (words.Width, words.VerticalAlignment) = (NameWide, VerticalAlignment.Center);
            line.Children.Add(words);
            foreach (var n in _needs)
            {
                var (tone, sign) = NeedLook.Sign(_together.IsOf(id, n.App));
                var badge = NeedLook.Badge(sign, tone, 40);
                System.Windows.Automation.AutomationProperties.SetName(badge, $"{HasIs.Short(n)}: {HasIs.Say(_together.IsOf(id, n.App))}");
                line.Children.Add(new Grid { Width = Column, Children = { NeedLook.Centred(badge) } });
            }
            Action? act = null;
            if (_together.MayAddToPlex(id))
            {
                act = () => _together.AddToPlex(id);
                line.Children.Add(new LookBorder { Background = Theming.Accent, CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 7, 18, 9), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Label("Add to Plex", 21, Theming.OnAccent, true) });
            }
            else if (id != _window.Link.Me?.Id) act = () => _window.ShowMenu(null, () => _together.ForPerson(id), who.Name);
            var box = new LookBorder { Child = line, Height = RowHigh - 6, Width = Across - 10, Margin = new Thickness(0, 0, 0, 6), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(18), Background = Theming.Panel, Padding = new Thickness(8, 0, 12, 0), Cursor = Cursors.Hand };
            var at = _people.Count;
            box.MouseLeftButtonUp += (_, e) => { e.Handled = true; _person = at; Go(1); act?.Invoke(); };
            _people.Add((id, box, act));
            _lines.Children.Add(box);
        }
        _seen.Height = Math.Min(MostRows, _people.Count) * RowHigh;
        _person = Math.Clamp(_person, 0, Math.Max(0, _people.Count - 1));
    }

    private void FillButtons(bool host)
    {
        var at = _do.Children.Count > 0 ? ((Chip)_do.Children[_do.Index]).Label : null;
        _do.Clear();
        _do.Add("Done", _window.CloseScreen, 24).Icon(MenuIcons.Check);
        if (_needs.Count > 0) _do.Add("Check again", _together.CheckNow, 24).Icon(MenuIcons.Reload);
        if (host) _do.Add("Change what's needed", () => _window.ShowMenu(null, _together.Wants, "What everyone should have"), 24).Icon(MenuIcons.Settings);
        foreach (Chip c in _do.Children) c.CornerRadius = new CornerRadius(14);
        _do.Focus(Math.Max(0, _do.Children.Cast<Chip>().ToList().FindIndex(c => c.Label == at)));
    }

    private void Explain() => _help.Text = _row == 0 && _steps.Index < _needs.Count ? _together.Step(_needs[_steps.Index])?.Help ?? (_together.MineIs(_needs[_steps.Index].App) == HasIs.Ready ? $"{HasIs.Short(_needs[_steps.Index])} is ready." : "") : "";

    private void Go(int row)
    {
        if (row == 0 && _steps.Count == 0 || row == 1 && _people.Count == 0) row = 2;
        _row = row;
        (_steps.Active, _do.Active) = (row == 0, row == 2);
        for (var i = 0; i < _people.Count; i++)
        {
            var on = row == 1 && i == _person;
            (_people[i].Box.BorderBrush, _people[i].Box.Background) = (on ? Theming.Accent : Brushes.Transparent, on ? Theming.PanelHigh : Theming.Panel);
        }
        Ui.Animate(_slide, TranslateTransform.YProperty, -Math.Clamp(_person - 1, 0, Math.Max(0, _people.Count - MostRows)) * RowHigh, 200);
        Explain();
    }

    public override bool OnNav(Nav key)
    {
        if (key is Nav.Up or Nav.Down)
        {
            var (before, person, down) = (_row, _person, key == Nav.Down);
            if (_row == 1 && _person + (down ? 1 : -1) is var to && to >= 0 && to < _people.Count) { _person = to; Go(1); }
            else if (_row == 0 && down) { _person = 0; Go(1); }
            else if (_row == 1) Go(down ? 2 : _steps.Count > 0 ? 0 : 1);
            else if (_row == 2 && !down && _people.Count > 0) { _person = _people.Count - 1; Go(1); }
            if ((_row, _person) != (before, person)) Sounds.Play(Cue.Move);
            _moved = true;
            return true;
        }
        if (_row == 0 && key is Nav.Left or Nav.Right) _moved = true;
        var used = _row switch { 0 => _steps.OnNav(key), 1 => Press(key), _ => _do.OnNav(key) || key is Nav.Left or Nav.Right };
        Explain();
        return used;
    }

    private bool Press(Nav key)
    {
        if (key is not (Nav.Select or Nav.Menu)) return key is Nav.Left or Nav.Right;
        _people[_person].Do?.Invoke();
        return true;
    }

    public override void OnShown() { _together.CheckNow(); Fill(); }
    public override void Close() => _together.Changed -= Fill;
    internal string Describe() => $"setup page row={_row} person={_person} about={_about.Text} help={_help.Text} mine={string.Join(',', _needs.Select(n => $"{n.App}:{_together.MineIs(n.App)}"))} everyone={string.Join(" | ", _people.Select(p => $"{_together.Name(p.Who)}: {_together.Standing(p.Who)}{(_together.MayAddToPlex(p.Who) ? " +plex" : "")}"))}";
}
