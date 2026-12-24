using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast;
using VibeCast.Core;

// AvatarShots <out.png> <what>
//   all [size]              everybody as they sit there
//   moods <id> [size]       one of them with every reaction, and in everything it does
//   feels <id> [size]     one of them with everything that somebody in a party can send
//   gun <id> [size]        firing into the air, and then aiming
//   poke <id> [size] [names]   everything that one can do to another: a line for whoever does it, and one for whoever it is done to
//   film <id> <mood|act> [size]   one movement, picture after picture
//   steps <id> [size]      standing, walking, looking along a shelf, and sitting down
//   hats|outfits|faces [ids] [size]   everything of one kind, on these characters in turn
//   fit <clothes> [size]   the same clothes on everybody
//   wear <id:clothes,...> [size]   these
//   change <id:clothes> <id:clothes> [size] [from] [step]   changing from one to the other, picture after picture
//   clip <seconds> <size> <look>look>look,...>   writes <out.png> as raw pictures of 30 a second beside each other, each with all of its looks one after the other
//   check                   whether everything can be put on and is worn after the change. Draws nothing
//   pace [people] [size] [dressed]   how long the drawing takes
//   each [size]             one file for each of them in the folder <out.png>, with nothing behind it, for the page of phones
var (file, what) = (args[0], args.Length > 1 ? args[1] : "all");
var (device, context) = AvatarPainter.OwnDevice()!.Value;
using var painter = new AvatarPainter(device, context);
int Size(int at, int otherwise) => args.Length > at ? int.Parse(args[at]) : otherwise;
string[] moods = ["\u2764", "\U0001F602", "\U0001F44D", "\U0001F62E", "\U0001F525", "\U0001F44F", "\U0001F622", "\U0001F389", "\U0001F44B"];
var clock = Stopwatch.StartNew();

void Save(List<(Avatar Who, double At, float Turn, float Glow, AvatarFrame Frame)> all, int across, int w, int h)
{
    // Each at its own moment, so they are drawn one after the other and put beside each other.
    var rows = (all.Count + across - 1) / across;
    var sheet = new byte[across * w * rows * h * 4];
    var one = new byte[w * h * 4];
    Task.WaitAll([.. all.Select(a => a.Who.Whole).Distinct().Select(id => AvatarPainter.Warm(id))]);
    Console.WriteLine($"made in {clock.ElapsedMilliseconds} ms");
    var now = 0.0;
    for (var i = 0; i < all.Count; i++)
    {
        var a = all[i];
        now += 1;
        for (var t = 0.0; t < a.At; t += 0.4) a.Who.Step(now + t);
        painter.Draw([new(a.Who, 0, 0, w, h, a.Frame, a.Turn, a.Glow)], w, h, now + a.At);
        painter.Read(one);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (from, to) = ((y * w + x) * 4, ((i / across * h + y) * across * w + i % across * w + x) * 4);
                for (var c = 0; c < 3; c++) sheet[to + c] = (byte)Math.Min(255, one[from + c] + (255 - one[from + 3]) * new[] { 52, 40, 36 }[c] / 255);
                sheet[to + 3] = 255;
            }
    }
    var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(across * w, rows * h, 96, 96, PixelFormats.Bgra32, null, sheet, across * w * 4)) } };
    using var s = File.Create(file);
    png.Save(s);
}

switch (what)
{
    case "all":
    {
        var w = Size(2, 240);
        Save([.. Avatar.All.Select((a, i) => (new Avatar(a.Id, i) { Act = AvatarAct.Idle }, 0.7, 0f, 0f, AvatarFrame.Whole))], 8, w, w * 5 / 4);
        break;
    }
    case "some":
    {
        var w = Size(3, 480);
        Save([.. args[2].Split(',').Select((a, i) => (new Avatar(a, i * 3 + 1) { Act = AvatarAct.Idle }, 0.7, i % 2 * 0.5f, 0f, AvatarFrame.Whole))], 4, w, w * 5 / 4);
        break;
    }
    case "hats" or "outfits" or "faces":
    {
        var (ids, w) = (args.Length > 2 ? args[2].Split(',') : ["fox"], Size(3, 240));
        var on = what == "hats" ? WearOn.Head : what == "outfits" ? WearOn.Body : WearOn.Face;
        Save([.. Wardrobe.For(on).Select((g, i) => (new Avatar(Wardrobe.With(ids[i % ids.Length], on, g.Id), i) { Act = AvatarAct.Idle }, 0.7, 0f, 0f, AvatarFrame.Whole))], 8, w, w * 5 / 4);
        break;
    }
    case "fit":
    {
        var w = Size(3, 240);
        Save([.. Avatar.All.Select((a, i) => (new Avatar(a.Id + ":" + args[2], i) { Act = AvatarAct.Idle }, 0.7, 0f, 0f, AvatarFrame.Whole))], 8, w, w * 5 / 4);
        break;
    }
    case "wear":
    {
        var w = Size(3, 480);
        Save([.. args[2].Split(',').Select((a, i) => (new Avatar(a, i * 3 + 1) { Act = AvatarAct.Idle }, 0.7, 0f, 0f, AvatarFrame.Whole))], 4, w, w * 5 / 4);
        break;
    }
    case "change":
    {
        var (w, from, step) = (Size(4, 220), Size(5, 0) / 100.0, Size(6, 14) / 100.0);
        Task.WaitAll(AvatarPainter.Warm(args[2]), AvatarPainter.Warm(args[3]));
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        for (var i = 0; i < 24; i++)
        {
            var a = new Avatar(args[2], 6) { Act = AvatarAct.Idle };
            for (var t = 0.0; t < 1; t += 1 / 60.0) a.Step(100 * i + t);
            a.Wear(args[3]);
            for (var t = 1.0; t < 1 + from + i * step; t += 1 / 60.0) a.Step(100 * i + t);
            all.Add((a, 0, 0, 0, AvatarFrame.Whole));
        }
        Save(all, 8, w, w * 5 / 4);
        break;
    }
    case "moods":
    {
        var (id, w) = (args[2], Size(3, 300));
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        foreach (var act in Enum.GetValues<AvatarAct>()) all.Add((new Avatar(id, 6) { Act = act, Screen = act is AvatarAct.Watch or AvatarAct.Play ? new(0.7f, 0.4f) : default }, act == AvatarAct.Away ? 3.2 : 1.2, 0, act == AvatarAct.Watch ? 0.8f : 0, AvatarFrame.Whole));
        foreach (var m in moods) { var a = new Avatar(id, 6) { Act = AvatarAct.Watch }; a.Feel(m); all.Add((a, 0.9, 0, 0, AvatarFrame.Whole)); }
        Save(all, 5, w, w * 5 / 4);
        break;
    }
    case "feels":
    {
        var (id, w) = (args[2], Size(3, 200));
        Save([.. VibeCast.Core.Reaction.All.Select(m => { var a = new Avatar(id, 6) { Act = AvatarAct.Watch }; a.Feel(m); return (a, 1.3, 0f, 0f, AvatarFrame.Whole); })], 12, w, w * 5 / 4);
        break;
    }
    case "act":
    {
        // One after the other: every act of one character, each at some of its moments. With "left" at the end as at the right edge of the screen.
        var (id, w, left) = (args[2], Size(3, 200), args[^1] == "left");
        var which = args.Length > 4 && args[4] != "left" ? args[4].Split(',') : [.. VibeCast.Core.EmojiAct.All.Values.Select(a => a.Name)];
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        foreach (var act in VibeCast.Core.EmojiAct.All.Values.Where(a => which.Contains(a.Name)))
        {
            var began = Stopwatch.GetTimestamp();
            AvatarThings.Wait(act.Emoji, left);
            Console.WriteLine($"{act.Name}: made in {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0} ms");
            for (var i = 0; i < 8; i++)
            {
                var a = new Avatar(id, 6) { Act = AvatarAct.Watch, Leftward = left };
                var now = 100.0 * i;
                a.Step(now);
                a.Feel(act.Emoji);
                for (var t = 0.0; t < act.Seconds * (i + 0.6) / 8.2; t += 1 / 60.0) a.Step(now + t);
                all.Add((a, 0, left ? 0.36f : -0.36f, 0, AvatarFrame.Whole));
            }
        }
        Save(all, 8, w, w * 5 / 4);
        break;
    }
    case "poke":
    {
        var (id, w) = (args[2], Size(3, 200));
        AvatarThings.Wait(Avatar.Hammer);
        AvatarPainter.Warm(id).Wait();
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        foreach (var kind in Pokes.All.Where(k => args.Length < 5 || args[4].Split(',').Contains(k.Id)))
            foreach (var gets in new[] { false, true })
                for (var i = 0; i < 8; i++)
                {
                    var a = new Avatar(id, 6) { Act = AvatarAct.Watch };
                    a.Step(100.0 * i);
                    if (gets) a.Gets(kind, -1); else a.Does(kind, 1);
                    for (var t = 0.0; t < (gets ? 2.0 : kind.Seconds) * (i + 0.6) / 8.2; t += 1 / 60.0) a.Step(100.0 * i + t);
                    all.Add((a, 0, 0, 0, AvatarFrame.Whole));
                }
        Save(all, 8, w, w * 5 / 4);
        break;
    }
    case "wild":
    {
        // Single shots into the air, a line for each, from the press on.
        var (id, w) = (args[2], Size(3, 200));
        AvatarPainter.Warm(id).Wait();
        AvatarThings.Wait(Avatar.Hammer);
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        for (var line = 0; line < 9; line++)
            for (var i = 0; i < 12; i++)
            {
                var a = new Avatar(id, line + 1) { Act = AvatarAct.Watch, Looked = -0.36f };
                a.Step(1000);
                if (line == 8) a.Cower();
                // The shots before it make each line another one.
                var t = 1000.0;
                for (var before = 0; line < 8 && before <= line; before++)
                {
                    a.Shoot(null);
                    for (var end = t + (before < line ? 2.6 : 0.06 + i * 0.13); t < end; t += 1 / 60.0) a.Step(t);
                }
                if (line == 8) for (var end = t + 0.05 + i * 0.13; t < end; t += 1 / 60.0) a.Step(t);
                all.Add((a, 0, 0, -0.36f, AvatarFrame.Whole));
            }
        Save(all, 12, w, w * 5 / 4);
        break;
    }
    case "gun":
    {
        var (id, w) = (args[2], Size(3, 240));
        AvatarPainter.Warm(id).Wait();
        // How far gun and arm are off the way that was asked for, in degrees, from both sides somebody is looked at.
        foreach (var turn in new[] { -0.36f, 0f, 0.3f })
            for (var d = -30; d <= 210; d += 20)
            {
                var a = new Avatar(id, 6) { Act = AvatarAct.Watch, Looked = turn };
                var shot = new AvatarShot(a, 0, 0, 400, 500, AvatarFrame.Whole, turn);
                var leaves = -1.0;
                a.Step(1000); a.Shoot(new(MathF.Cos(d * MathF.PI / 180), MathF.Sin(d * MathF.PI / 180)));
                for (var t = 0.0; t < 0.6; t += 1 / 60.0) { a.Step(1000 + t); if (!a.Loaded) { leaves = t; break; } }
                var arm = AvatarPainter.Seen(shot, a.Bones[Bone.Pad].Translation) - AvatarPainter.Seen(shot, a.GunArm);
                double Off(double angle) => Math.IEEERemainder(-angle * 180 / Math.PI - d, 360);
                Console.WriteLine($"turn {turn,5}: {d,4} degrees, gun off by {Off(AvatarPainter.Points(shot)):0.0}, arm by {Off(Math.Atan2(arm.Y, arm.X)):0.0}, after {leaves * 1000:0} ms");
            }
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        for (var i = 0; i < 24; i++)
        {
            var a = new Avatar(id, 6) { Act = i % 2 == 0 ? AvatarAct.Watch : AvatarAct.Play };
            var end = i < 16 ? 0.05 + i * 0.12 : 0.5;
            for (var (t, next) = (0.0, 0.0); t < end; t += 1 / 60.0)
            {
                if (i >= 16) { a.Looked = -0.36f; a.Point(new(MathF.Cos((i - 16) * 0.42f), MathF.Sin((i - 16) * 0.42f))); }
                else if (t >= next) { a.Looked = -0.36f; a.Shoot(null); next += 0.3; }
                a.Step(100 * i + t);
            }
            all.Add((a, 0, -0.36f, 0, AvatarFrame.Whole));
        }
        Save(all, 8, w, w * 5 / 4);
        break;
    }
    case "film":
    {
        var (id, w) = (args[2], Size(4, 220));
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        for (var i = 0; i < 16; i++)
        {
            var a = new Avatar(id, 6);
            if (Enum.TryParse<AvatarAct>(args[3], out var act)) a.Act = act; else { a.Act = AvatarAct.Watch; a.Feel(moods[int.Parse(args[3])]); }
            all.Add((a, 0.05 + i * 0.22, 0, 0, AvatarFrame.Whole));
        }
        Save(all, 8, w, w * 5 / 4);
        break;
    }
    case "steps":
    {
        var (id, w) = (args[2], Size(3, 300));
        AvatarPainter.Warm(id).Wait();
        var all = new List<(Avatar, double, float, float, AvatarFrame)>();
        void One(Avatar a, float seconds, float speed, float turn)
        {
            for (var t = 0f; t < seconds; t += 1 / 60f) { a.Walk(speed / 60); a.Step(t); }
            all.Add((a, 0, turn, 0, AvatarFrame.Whole));
        }
        Avatar New(AvatarAct act = AvatarAct.Idle, Vector2 at = default) => new(id, 6) { Standing = true, Seated = false, Act = act, Screen = at };
        One(New(), 1, 0, 0); One(New(), 1, 0, 1.2f); One(New(), 1, 0, 3.1f);
        for (var i = 0; i < 7; i++) One(New(), 1 + i * 0.075f, 3, 1.35f);
        for (var i = 0; i < 5; i++) One(New(AvatarAct.Browse, new(i % 2 == 0 ? -0.8f : 0.8f, 0.7f)), 1 + i * 1.3f, 0, i < 3 ? 0.5f : 2.8f);
        for (var i = 0; i < 5; i++) { var a = New(); for (var t = 0f; t < 1; t += 1 / 60f) a.Step(t); (a.Standing, a.Act) = (false, AvatarAct.Play); for (var t = 1f; t < 1 + i * 0.09f; t += 1 / 60f) a.Step(t); all.Add((a, 0, 0.9f, 0, AvatarFrame.Whole)); }
        Save(all, 5, w, w * 5 / 4);
        break;
    }
    case "check":
    {
        Parallel.ForEach(Wardrobe.All, g => AvatarCloset.Make(g.Id));
        _ = AvatarCloset.Cloud.Value;
        var wrong = 0;
        void Wrong(bool ok, string text) { if (!ok) { wrong++; Console.WriteLine(text); } }
        foreach (var g in Wardrobe.All)
        {
            var a = new Avatar("fox", 1);
            var look = $"{a.Id}:{g.Id}";
            a.Step(1);
            a.Wear(look);
            a.Step(1.1);
            Wrong(a.Changing, $"{look} doesn't change");
            for (var t = 1.1; t < 6; t += 0.05) a.Step(t);
            Wrong(!a.Changing && a.Whole == look, $"{look} ends as {a.Whole}, changing {a.Changing}");
        }
        // Whoever changes again before the change is over ends in what was chosen last.
        var last = new Avatar("frog:king.bee", 1);
        last.Step(1);
        last.Wear("frog:cake.robe");
        for (var t = 1.0; t < 1.5; t += 0.05) last.Step(t);
        last.Wear("frog:shark");
        for (var t = 1.5; t < 12; t += 0.05) last.Step(t);
        Wrong(!last.Changing && last.Whole == "frog:shark", $"the last choice ends as {last.Whole}");
        string Longest(WearOn on) => Wardrobe.For(on).MaxBy(g => g.Id.Length)!.Id;
        foreach (var (id, _) in Avatar.All) Wrong($"{id}:{Longest(WearOn.Head)}.{Longest(WearOn.Body)}.{Longest(WearOn.Face)}".Length <= 40, $"{id} is too long for the server");
        Console.WriteLine($"{wrong} wrong of {Wardrobe.All.Count}");
        break;
    }
    case "clip":
    {
        var (seconds, w) = (double.Parse(args[2]), int.Parse(args[3]));
        var looks = args[4].Split(',').Select(p => p.Split('>')).ToList();
        Task.WaitAll([.. looks.SelectMany(l => l).Select(l => AvatarPainter.Warm(l))]);
        var who = looks.Select((l, i) => new Avatar(l[0], i * 3 + 1) { Act = AvatarAct.Idle }).ToList();
        var (wide, h) = (w * who.Count, w * 5 / 4);
        var one = new byte[wide * h * 4];
        using var raw = File.Create(file);
        for (var f = 0; f < seconds * 30; f++)
        {
            var t = f / 30.0;
            // Each a little after the one before.
            foreach (var (i, a) in who.Index()) if (t - 0.8 - i * 0.35 is >= 0 and var on && (int)(on / 3.9) + 1 is var n && n < looks[i].Length) a.Wear(looks[i][n]);
            painter.Draw([.. who.Select((a, i) => new AvatarShot(a, i * w, 0, w, h))], wide, h, 10 + t);
            painter.Read(one);
            raw.Write(one);
        }
        Console.WriteLine($"{wide}x{h}");
        break;
    }
    case "each":
    {
        var w = Size(2, 192);
        Directory.CreateDirectory(file);
        Task.WaitAll([.. Avatar.All.Select(a => AvatarPainter.Warm(a.Id))]);
        var one = new byte[w * w * 4];
        foreach (var (i, a) in Avatar.All.Index())
        {
            var who = new Avatar(a.Id, i) { Act = AvatarAct.Idle };
            for (var t = 0.0; t < 0.7; t += 0.1) who.Step(i * 2 + t);
            painter.Draw([new(who, 0, 0, w, w, AvatarFrame.Head, 0, 0)], w, w, i * 2 + 0.7);
            painter.Read(one);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(w, w, 96, 96, PixelFormats.Pbgra32, null, one, w * 4)) } };
            using var s = File.Create(Path.Combine(file, a.Id + ".png"));
            png.Save(s);
        }
        break;
    }
    case "pace":
    {
        var (people, w) = (Size(2, 8), Size(3, 300));
        string[] wear = args.Length > 4 ? ["shark.lobster.stache", "wizard.robe.beard", "cake.holiday.snorkel", "ufo.dino.stars", "burger.hotdog", "disco.box.disguise", "viking.knight", "antlers.sweater.clown"] : [""];
        var all = Enumerable.Range(0, people).Select(i => new Avatar(Wardrobe.Dress(Avatar.All[i].Id, wear[i % wear.Length]), i) { Act = i % 2 == 0 ? AvatarAct.Play : AvatarAct.Watch }).ToList();
        Task.WaitAll([.. all.Select(a => AvatarPainter.Warm(a.Whole))]);
        Console.WriteLine($"made in {clock.ElapsedMilliseconds} ms");
        var shots = all.Select((a, i) => new AvatarShot(a, i * w, 0, w, w * 5 / 4)).ToList();
        var into = new byte[people * w * w * 5 / 4 * 4];
        for (var i = 0; i < 60; i++) painter.Draw(shots, people * w, w * 5 / 4, i / 60.0);
        painter.Read(into);
        if (args.Length > 4 && args[4] == "changing") foreach (var a in all) a.Wear(a.Id + ":party.bee.stars");
        clock.Restart();
        for (var i = 0; i < 150; i++) painter.Draw(shots, people * w, w * 5 / 4, 1 + i / 60.0);
        var said = clock.Elapsed.TotalMilliseconds / 150;
        painter.Read(into);
        Console.WriteLine($"{people} people of {w}: {said:0.00} ms of the processor and {clock.Elapsed.TotalMilliseconds / 150:0.00} ms in all for each picture");
        break;
    }
}
