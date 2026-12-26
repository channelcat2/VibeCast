#if DEBUG
using VibeCast.Core;

namespace VibeCast;

internal sealed partial class FairScreen
{
    /// <summary>Plays a game many times without a picture, with somebody who presses at random: how much is won, how good it is, and how long it takes.</summary>
    private static string Trial(string id, List<Prize> prizes)
    {
        var toy = FairGame.All.First(t => t.Id == id);
        FairScene.Quiet = true;
        const int times = 60;
        var won = new List<IReadOnlyList<(Prize Prize, Pose3 Seen)>>();
        double lasted = 0, longest = 0;
        for (var n = 0; n < times; n++)
        {
            var chance = new Random(n);
            var some = PrizeOdds.Some([.. prizes.Select(p => p.Rarity)], toy.Places, chance).Select(i => prizes[i]).ToList();
            var scene = id == "packs" ? new PackScene(PackKind.All[0]) : toy.Begin!(some);
            var over = false;
            scene.Ended += w => { won.Add(w); over = true; };
            if (scene is PackScene pack) pack.Fill([.. PrizeOdds.Open([.. prizes.Select(p => p.Rarity)], chance).Select(i => prizes[i])]);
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
    /// <summary>For scripts: goes somewhere at once, or presses on.</summary>
    internal string Try(string arg)
    {
        Touch();
        var (what, rest) = arg.IndexOf(' ') is > 0 and var i ? (arg[..i], arg[(i + 1)..]) : (arg, "");
        if (FairGame.All.FirstOrDefault(t => t.Id == what) is { } game) { if (rest.Length > 0) _pack = PackKind.All.FirstOrDefault(k => k.Id == rest) ?? _pack; Play(game); }
        else switch (what)
        {
            case "trial": return Trial(rest, _filled);
            case "home": Home(); break;
            case "pack": Take(rest == "make" ? PackKind.Make : _own.Concat(PackKind.All).FirstOrDefault(k => k.Id == rest || k.Wish.Asked == rest) ?? PackKind.Mix); break;
            case "door": _ = DoorScene.Save(System.IO.Path.Combine(Settings.Folder, rest)); break;
            case "won": Won([.. _filled.OrderByDescending(p => p.Rarity).Take(5).Select((p, n) => (p, Pose3.Of(new(n - 2, 0, -5))))]); break;
            case "ask": Ask(rest); break;
            case "sources": ShowSources(); break;
            case "rarity": ShowRarity(); break;
            case "players": if (int.TryParse(rest, out var n)) { _players = n; Fresh(); } else ShowPlayers(); break;
            case "table": Table(); break;
            case "from": _window.Settings.FairFrom = [.. rest.Split(' ')]; Changed(true); Home(); break;
            case "deal": return _pack is { } deals && Get(deals) is { IsCompletedSuccessfully: true, Result: var from } ? string.Join("\n", Enumerable.Range(0, int.Parse(rest)).Select(_ => "   pack: " + string.Join(" / ", from.Open(new HashSet<int>(), PrizeLuck.Normal).Select(p => $"{p.Rarity} {p.Name}")))) : "nothing to deal";
            case "list": return string.Join("\n", _filled.OrderByDescending(p => p.Rarity).Select(p => $"   {p.Rarity}: {p.Name} | {p.Detail} | {p.Why} | {p.Reason}"));
            case "point": var v = rest.Split(' ').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); Do(s => s.Point(new(v[0], v[1]))); break;
        }
        return $"fair: {_at} {_game?.Id}, pack {_pack?.Id}, {_filled.Count} prizes ({string.Join(' ', _filled.GroupBy(p => p.Rarity).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}), on {_on?.Name}, line {_line.Count}, “{_head.Text}” “{_sub.Text}”, {(_view.Scene is PackScene p2 ? p2.Describe() : _view.Scene is TicketScene t2 ? t2.Describe() : "")}, {TableState}, tiles {(_sheet.Visibility == System.Windows.Visibility.Visible ? _choices : _games).Describe()}, {_view.Describe()}";
    }
}
#endif
