using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Several people play: everyone puts a ticket on the table, a light picks who takes a shot, and what they keep stays there until all choose. On one couch they
/// take turns with the remote. In a party everybody has their own VibeCast, and each tells the others what lies in front of them.
/// </summary>
internal sealed partial class FairScreen
{
    private int _players = 1, _shot;
    private bool _alone, _lights, _done = true;
    private string? _shooter, _changes;
    private string _last = "", _shownPeople = "", _shownPacks = "";
    /// <summary>The pack of each, by who they are: a number on the couch, an id in a party.</summary>
    private readonly Dictionary<string, PackKind> _table = [];
    private readonly Dictionary<string, int> _shots = [];
    private readonly List<(string Who, Prize Prize)> _kept = [];
    private readonly StackPanel _people = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 168), IsHitTestVisible = false };

    private bool PartyPlays => _window.Together.Party is { Members.Count: > 1, Follows: not null };
    private bool InParty => PartyPlays && !_alone;
    private bool Group => InParty || _players > 1;
    private List<string> Seats => InParty ? [.. _window.Together.Party!.Members] : [.. Enumerable.Range(1, _players).Select(n => $"{n}")];
    private string NameOf(string id) => InParty ? _window.Together.Name(id) : $"Player {id}";
    private string Me => _window.Together.Me;
    /// <summary>It is the turn of somebody in front of this screen.</summary>
    private bool MayShoot => _shooter is { } s && !_done && !_lights && (!InParty || s == Me);
    private string? Waits => _changes ?? (InParty ? _table.ContainsKey(Me) ? null : Me : Seats.FirstOrDefault(s => !_table.ContainsKey(s)));

    /// <summary>Others play now.</summary>
    private void Fresh()
    {
        _table.Clear();
        _shots.Clear();
        _kept.Clear();
        (_shooter, _changes, _done) = (null, null, true);
        CloseSheet();
        Options();
        Home();
        Everyone();
    }

    private string HomeHead() => !Group ? "What do you want to play for?" : InParty ? "Put your ticket on the table" : Waits is { } w ? $"{NameOf(w)}, what do you want to play for?" : "What do you want to play for?";

    /// <returns>False when no one still needs one.</returns>
    private bool Place(PackKind k)
    {
        if (Waits is not { } who) return false;
        _table[who] = k;
        _changes = null;
        Toys.Play("fair-land", 0.5, 0.9f, 1);
        _pack = null;
        if (!InParty && Waits is not null) Home(); else Table();
        return true;
    }

    // ---- The table ----

    private void Table()
    {
        ++_go;
        (_final, _winnings, _line, _shownPacks, _shownPeople) = (false, false, [], "", "");
        Lay(true);
        ShowPeople();
        TableHead();
        TableChips();
    }

    /// <summary>The tickets that lie there, in the order of those who brought them.</summary>
    private void Lay(bool always)
    {
        var packs = Seats.Where(_table.ContainsKey).Select(s => _table[s]).DistinctBy(k => k.Id).ToList();
        var now = string.Join(" ", packs.Select(p => p.Id));
        if (!always && now == _shownPacks) return;
        _shownPacks = now;
        var down = _downHere;
        if (packs.Count == 0) { lock (_ring) _ring.Set([]); Enter(At.Table, _ring); }
        else
        {
            var scene = Tickets(packs, packs.Count / 2);
            Enter(At.Table, scene);
            lock (scene) scene.Start();
        }
        Tell((Prize?)null);
        _downHere = _after.Active = always ? !MayShoot : down;
        Hint();
    }

    private void TableHead()
    {
        if (_at != At.Table || _lights) return;
        if (_shooter is { } s && !_done) { if (MayShoot) Head(InParty ? "It's your shot" : $"{NameOf(s)}, it's your shot", "Take any ticket from the table."); else Head($"{NameOf(s)} is taking a shot", Status(s)); return; }
        var waits = Seats.Where(x => !_table.ContainsKey(x)).Select(NameOf).ToList();
        Head("The table is set", _kept.Count > 0 ? $"Kept so far: {string.Join(", ", _kept.TakeLast(4).Select(k => k.Prize.Name))}" : waits.Count > 0 ? $"Still without a ticket: {string.Join(", ", waits)}" : "Press Take a shot, and the light picks who plays.");
    }

    private void TableChips()
    {
        var at = _after.Index;
        _after.Clear();
        _after.Add("Take a shot", Shoot).Icon(MenuIcons.Throw);
        _after.Add(InParty ? _table.ContainsKey(Me) ? "Change my ticket" : "Choose my ticket" : "Change a ticket", Change).Icon(MenuIcons.Plus);
        if (_kept.Count > 0) _after.Add($"Choose what to watch ({_kept.DistinctBy(k => k.Prize.Key).Count()})", Final).Icon(MenuIcons.Play);
        if (_kept.Count > 0 && !InParty) _after.Add("Start over", Fresh).Icon(MenuIcons.Reload);
        _after.Focus(Math.Min(at, _after.Children.Count - 1));
    }

    private void Change()
    {
        // On the couch each press goes to the next one's pack.
        _changes = InParty ? Me : Seats[(Seats.IndexOf(_lastChanged ?? "") + 1) % Seats.Count];
        _lastChanged = _changes;
        Home();
    }
    private string? _lastChanged;

    private void Final()
    {
        _final = true;
        var all = _kept.Select(k => k.Prize).DistinctBy(p => p.Key).TakeLast(8).ToList();
        Line([.. all.Select((k, i) => (k, Fan(i, all.Count, 1.2f)))], all.Count == 1 ? "This is what you won" : "Which one will it be?", all.Count == 1 ? "" : "Choose together, or let the wheel decide.");
    }

    private void Keep(Prize? p)
    {
        if (p is not null && _shooter is { } who) _kept.Add((who, p));
        (_done, _last) = (true, "");
        Table();
        Said();
    }

    // ---- The light that picks who plays ----

    private void Shoot()
    {
        if (_lights || _table.Count == 0) return;
        if (_shooter is { } s && !_done && InParty && s != Me && StillThere(s)) { Head(_head.Text, $"{NameOf(s)} has to finish first."); return; }
        // Whoever had the fewest turns comes first.
        var fewest = Seats.Min(x => _shots.GetValueOrDefault(x));
        var some = Seats.Where(x => _shots.GetValueOrDefault(x) == fewest && (!InParty || x == Me || StillThere(x))).ToList();
        if (some.Count == 0) some = [InParty ? Me : Seats[0]];
        _shot++;
        Light(some[Random.Shared.Next(some.Count)]);
        Said();
    }
    private bool StillThere(string id) => _window.Link.BrowsingOf(id) is { App: AppId };

    private async void Light(string who)
    {
        (_shooter, _done, _lights) = (who, false, true);
        _shots[who] = _shots.GetValueOrDefault(who) + 1;
        var shot = _shot;
        if (_at is At.Home or At.Make) Table();
        if (_at == At.Table)
        {
            Head("Who takes the shot?", "");
            var seats = Seats;
            var steps = seats.Count * 3 + Math.Max(0, seats.IndexOf(who));
            for (var i = 0; i <= steps; i++)
            {
                Lit(i % seats.Count, false);
                Toys.Play("fair-tick", 0.2 + 0.6 * (i % seats.Count) / Math.Max(1, seats.Count - 1), 0.8f, 1 + i * 0.02f);
                await Task.Delay(60 + 260 * i * i / Math.Max(1, steps * steps));
                if (_closed || shot != _shot) return;
            }
            Lit(Math.Max(0, seats.IndexOf(who)), true);
            Toys.Play("fair-win", 0.5, 0.9f, 1);
        }
        _lights = false;
        if (_at != At.Table) return;
        (_downHere, _after.Active) = (!MayShoot, !MayShoot && !_onPills);
        TableHead();
        Hint();
        Said();
    }

    private void Lit(int at, bool stays)
    {
        for (var i = 0; i < _people.Children.Count; i++)
        {
            var on = i == at;
            if (_people.Children[i] is not Border { RenderTransform: ScaleTransform size } b) continue;
            b.BorderBrush = on ? Ui.Accent : Brushes.Transparent;
            b.Background = new SolidColorBrush(on ? Color.FromArgb(230, 0x4A, 0x38, 0x14) : Color.FromArgb(190, 0x17, 0x13, 0x28));
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(size, p, on ? stays ? 1.14 : 1.06 : 1, on ? 90 : 160);
        }
    }

    private void ShowPeople()
    {
        var seats = Seats;
        var now = string.Join("\n", seats.Select(s => $"{s} {NameOf(s)} {_table.GetValueOrDefault(s)?.Name} {_kept.Count(k => k.Who == s)}"));
        if (now == _shownPeople) return;
        _shownPeople = now;
        _people.Children.Clear();
        foreach (var s in seats)
        {
            FrameworkElement face = InParty && _window.Together.Who(s) is { } who ? Faces.Of(who, 58)
                : new Border { Width = 58, Height = 58, CornerRadius = new(29), Background = new SolidColorBrush(FairColour(s)), Child = NeedLook.Centred(Ui.Label(InParty ? "?" : s, 30, bold: true)) };
            var won = _kept.Count(k => k.Who == s);
            var pack = _table.GetValueOrDefault(s);
            var words = Ui.Stack(Ui.Label(NameOf(s), 22, bold: true, maxWidth: 190), Ui.Label(pack is null ? "Choosing a ticket…" : pack.Name, 18, pack is null ? Ui.Dim : Ui.Accent, maxWidth: 190));
            if (won > 0) words.Children.Add(Ui.Label(won == 1 ? "1 prize kept" : $"{won} prizes kept", 16, Ui.Dim));
            words.VerticalAlignment = VerticalAlignment.Center;
            _people.Children.Add(new Border
            {
                CornerRadius = new(20), Padding = new(14, 10, 20, 10), Margin = new(8, 0, 8, 0), BorderThickness = new(3), BorderBrush = Brushes.Transparent, Background = new SolidColorBrush(Color.FromArgb(190, 0x17, 0x13, 0x28)),
                RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { face.Margin(0, 0, 14, 0), words } },
            });
        }
        if (_shooter is { } on && !_done && !_lights) Lit(seats.IndexOf(on), true);
    }
    private static Color FairColour(string seat) => (seat.Length > 0 ? seat[0] % 6 : 0) switch { 0 => Color.FromRgb(0xC2, 0x1E, 0x5A), 1 => Color.FromRgb(0x1B, 0x66, 0xE0), 2 => Color.FromRgb(0x0E, 0x8A, 0x6A), 3 => Color.FromRgb(0xC7, 0x6A, 0x0E), 4 => Color.FromRgb(0x7A, 0x2B, 0xE0), _ => Color.FromRgb(0x8A, 0x3B, 0x2A) };

    // ---- What the others are told, and what they tell ----

    private const string TablePlace = "table";
    private string _told2 = "";
    private void Said()
    {
        if (!PartyPlays) return;
        var now = Looks();
        var say = $"{now.Place} {now.Item} {now.Title} {now.Detail}";
        if (say == _told2) return;
        _told2 = say;
        _window.Together.SeeNow();
    }

    internal Browsing Looks()
    {
        var doing = _at switch
        {
            At.Rip => $"Rips a pack: {_pack?.Name}", At.Game when _tried is { } t => $"{t.Game.Name}, {t.Left} {(t.Left == 1 ? t.Game.Tries.One : t.Game.Tries.More)} left", At.Games => $"Chooses a game for {_pack?.Name}",
            At.Make => "Makes a ticket", _ => _on?.Name ?? Card.Name,
        };
        if (_crane is { } c) doing = c.Playing ? $"{CraneLook.Of(c.Kind).Name}, {c.Left} {(c.Left == 1 ? "try" : "tries")} left" : "Chooses a crane machine";
        if (!InParty) return new(AppId) { Name = Card.Name, Title = Short(doing, 190), Detail = Card.Name };
        static string Safe(string s) => s.Replace('|', '/');
        var pack = Sent(_table.GetValueOrDefault(Me));
        var kept = string.Join(",", _kept.Where(k => k.Who == Me && k.Prize.Code.Length > 0).TakeLast(3).Select(k => $"{k.Prize.Code}:{(int)k.Prize.Rarity}"));
        return new(AppId)
        {
            Name = Card.Name, Title = Short(doing, 190), Detail = _last.Length > 0 ? Short($"Won {_last}", 118) : Card.Name, Place = TablePlace,
            Item = $"1|{_shot}|{_shooter}|{(_done ? 1 : 0)}|{Short(Safe(pack), 90)}|{(kept.Length <= 110 ? kept : "")}",
        };
    }
    private static string Short(string s, int most) => s.Length > most ? s[..(most - 1)] + "…" : s;
    private string Status(string who) => _window.Link.BrowsingOf(who) is { App: AppId } b ? b.Detail is { } d && d != Card.Name ? $"{b.Title}  ·  {d}" : b.Title ?? "" : "Waiting for them to come back…";

    private void Heard(string who) { if (who != Me) Everyone(); }

    /// <summary>What everybody in the party has in front of them.</summary>
    private void Everyone()
    {
        if (_closed || !InParty) return;
        foreach (var gone in _table.Keys.Except(Seats).ToList()) _table.Remove(gone);
        var (turn, shooter) = (_shot, _shooter);
        foreach (var id in Seats.Where(s => s != Me).Order(StringComparer.Ordinal))
        {
            if (_window.Link.BrowsingOf(id) is not { App: AppId, Place: TablePlace, Item: { } item } || item.Split('|') is not ["1", var shot, var by, var done, var pack, var kept]) continue;
            if (Pack(pack) is { } k) { if (_table.GetValueOrDefault(id)?.Id != k.Id) _table[id] = k; } else _table.Remove(id);
            if (int.TryParse(shot, out var n) && by.Length > 0 && (n > turn || n == turn && string.CompareOrdinal(by, shooter) < 0)) (turn, shooter) = (n, by);
            if (n == _shot && id == _shooter && done == "1" && !_lights) _done = true;
            foreach (var one in kept.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (one.Split(':') is [var code, var rare] && int.TryParse(rare, out var r) && r is >= 0 and <= 4 && _find?.OfCode(code, (Rarity)r) is { } p && _kept.All(x => x.Who != id || x.Prize.Key != p.Key)) _kept.Add((id, p));
        }
        if (turn != _shot || shooter != _shooter)
        {
            _shot = turn;
            if (shooter is not null && Seats.Contains(shooter)) Light(shooter);
        }
        if (_at != At.Table) return;
        if (!_lights) { Lay(false); ShowPeople(); TableHead(); }
        if (_keptShown != _kept.Count) { _keptShown = _kept.Count; TableChips(); }
    }
    private int _keptShown;

    /// <summary>The pack that somebody else means. One they wished for is made here again, of the same words.</summary>
    private PackKind? Pack(string id) => id.Length == 0 ? null : id[0] != '~' ? PackKind.All.Append(PackKind.Mix).FirstOrDefault(k => k.Id == id)
        : _own.FirstOrDefault(o => o.Id == id) ?? _theirs.GetValueOrDefault(id) ?? (_find is { } f ? _theirs[id] = Theirs(f, id) : null);
    /// <summary>What the others are told of a ticket. Many sources would leave no room for the words.</summary>
    private static string Sent(PackKind? k) => k is null ? "" : k.From.Count > 3 ? "~" + k.Wish.Asked : k.Id;
    private PackKind Theirs(FairPrizes find, string id) { var (asked, from) = PackKind.Asks(id); return PackKind.Of(find.Read(asked), from: from); }
    private readonly Dictionary<string, PackKind> _theirs = [];

    private string TableState => $"group {Group} party {InParty}, table [{string.Join(", ", _table.Select(t => $"{NameOf(t.Key)}={t.Value.Name}"))}], shot {_shot} by {(_shooter is { } s ? NameOf(s) : "nobody")} done {_done}, kept [{string.Join(", ", _kept.Select(k => k.Prize.Name))}]";
}
