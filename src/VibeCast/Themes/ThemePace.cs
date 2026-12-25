namespace VibeCast;

/// <summary>What the page does while a theme is behind it: nothing, or it scrolls, or a menu is over it.</summary>
internal enum ThemeUse { Rest, Moving, Menu }

/// <summary>
/// How many pictures a theme draws and how large, so that they come evenly. A graphics card with little to do runs slowly to save power, and the same picture
/// takes it several times as long then. So how long one takes says nothing by itself: only when pictures keep coming too late, there are fewer pixels, and
/// more again when there is time for them.
/// </summary>
internal sealed class ThemePace
{
    /// <summary>What it is drawn at: how high, as a share of 1440 lines, and whether every picture of the screen gets a new one or sixty a second are enough.</summary>
    private readonly record struct Level(double Size, bool All);
    private static readonly Level[] Quick = [new(1.5, true), new(1.25, true), new(1, true), new(0.8, true), new(1, false), new(0.8, false), new(0.64, false), new(0.5, false), new(0.4, false)];
    private static readonly Level[] Calm = [new(1.5, false), new(1.25, false), new(1, false), new(0.8, false), new(0.64, false), new(0.5, false), new(0.4, false)];
    private const int Start = 2, Lines = 1440;

    private Level[] _levels = Calm;
    private int _at = Start, _top;
    private double _beat = 1 / 60.0; // Seconds between two pictures of the screen.
    private double _took, _late, _good, _since, _uneven;
    private readonly int[] _failed = new int[9]; // How often it was too much, for each level.
    private int _from = -1; // Where it was before pictures came too unevenly there.
    private bool _pageLate; // The page itself came late since the last picture.
    private int _row, _heavy; // So many in a row came late, and so many took far longer than there is time.
    private double _real, _debt; // What there really is between two pictures while many in a row are late, and how far everything is behind, in seconds.

    // For the log.
    private int _shown, _slow, _changes, _byPage, _byDrawing;
    private readonly int[] _gaps = new int[4];
    private double _whole;
    private TimeSpan _pausesBefore = GC.GetTotalPauseDuration();
    private double _all, _longest, _worst, _high;

    /// <summary>How evenly the page itself came to the screen.</summary>
    private struct Tally { public int Pages, Late, Busy, After; public double All, Worst; }
    private readonly Tally[] _pages = new Tally[3];
    private double _moved, _stuck, _cost, _most;
    private int _costs;
    /// <summary>The page came late far too often while it moved, and the theme takes much of the time. From then on it holds its picture meanwhile.</summary>
    public bool Strained { get; private set; }

    private Level Now => _levels[_at];
    /// <summary>Few pixels were not enough, so shaders leave out what costs much.</summary>
    public bool Low => Now.Size < 0.7;
    /// <summary>What one picture may take, in seconds.</summary>
    private double Room => Now.All ? _beat : Math.Max(_beat, 1 / 60.0);

    /// <summary>Somebody looks again.</summary>
    public void Begin()
    {
        (_late, _good, _since, _took, _uneven, _real, _debt, _row, _heavy) = (0, 0, 0, 0, 0, 0, 0, 0, 0);
        (_moved, _stuck, Strained) = (0, 0, false); // The page may move better by now.
        _pausesBefore = GC.GetTotalPauseDuration(); // What was before that is not its own.
    }

    /// <summary>The page comes to the screen, so long after the time before.</summary>
    /// <param name="busy">So much of that its thread was busy, in seconds.</param>
    /// <param name="after">The time before brought a new picture of the theme.</param>
    public void Beat(double gone, ThemeUse use = ThemeUse.Rest, double busy = 0, bool after = false)
    {
        if (gone is > 0 and < 1)
        {
            ref var t = ref _pages[(int)use];
            var late = gone > _beat * 1.6 && gone > 0.012;
            t.Pages++; t.All += gone; t.Worst = Math.Max(t.Worst, gone);
            if (late) (t.Late, t.Busy, t.After, _pageLate) = (t.Late + 1, t.Busy + (busy > gone * 0.6 ? 1 : 0), t.After + (after ? 1 : 0), true);
            // Longer than that is the page making something new, and no theme.
            if (use == ThemeUse.Moving && !Strained && gone < 0.1)
            {
                // What was long ago counts less and less.
                (_moved, _stuck) = (_moved * 0.995 + 1, _stuck * 0.995 + (late ? 1 : 0));
                Strained = _moved > 60 && _stuck > _moved * 0.15 && _took > Room * 0.35; // One that stands still is seen, so a few late ones are no reason.
            }
        }
        // Some are left out now and then, and none comes early.
        if (gone is > 0.0035 and < 0.05) _beat += (gone - _beat) * (gone < _beat ? 0.2 : 0.01);
    }

    /// <summary>Whether it is time for the next one.</summary>
    /// <param name="pause">Since the last one, in seconds.</param>
    public bool Due(double pause, bool fluent)
    {
        var levels = fluent && _beat < 0.0125 ? Quick : Calm;
        if (levels != _levels) (_levels, _at, _from) = (levels, Math.Min(_at, Start), -1);
        return pause > (Every - 0.5) * _beat;
    }

    /// <summary>Each picture stays for so many of the screen's, and always for as many: 60 of 120, 72 of 144 and 50 of 100, but never some for one and some for two.</summary>
    private int Every => Now.All ? 1 : Math.Max(1, (int)Math.Round(1 / 60.0 / _beat));

    /// <summary>
    /// How much later the next picture shows everything, in seconds: as long as this one is meant to stay. What there was between two of them until now is
    /// no measure: after one that came late, what moves would leap ahead once and hang back once more. That way it only waits for a moment. When they
    /// keep coming slower than they are meant to, it follows that, or everything would be in slow motion.
    /// </summary>
    public double Step
    {
        get
        {
            var plan = Every * _beat;
            if (_real > plan) return _real;
            // What it is behind it makes up for unseen, and faster only when that gets more and more.
            return plan + Math.Clamp(_debt * 0.1, -plan * 0.02, plan * Math.Max(0.02, Math.Pow(_debt / plan / 6, 2)));
        }
    }

    /// <summary>How many lines it draws on a page that has so many.</summary>
    /// <param name="fine">Whether more than 1440 are worth it.</param>
    public double High(double page, bool fine)
    {
        _top = fine && page > Lines * 1.3 ? 0 : fine && page > Lines * 1.05 ? 1 : Start;
        _at = Math.Max(_at, _top);
        return _high = Math.Min(page, Math.Min(page, Lines) * Now.Size);
    }

    /// <summary>One is on the screen, so many seconds after the one before, and it took so many milliseconds to draw.</summary>
    public void Shown(double pause, double took)
    {
        if (pause > 0.5) return; // Somebody was away.
        var (room, late, page) = (Room, pause > Room * 1.5, _pageLate);
        _pageLate = false;
        _took += (took / 1000 - _took) * (_took == 0 ? 1 : 0.05);
        (_shown, _all, _longest, _worst) = (_shown + 1, _all + pause, Math.Max(_longest, pause), Math.Max(_worst, took));
        _gaps[Math.Clamp((int)Math.Round(pause / _beat), 1, 4) - 1]++;
        if (Now.All) _whole += pause;
        if (late) { _slow++; if (page) _byPage++; else if (took / 1000 > room * 0.8) _byDrawing++; }
        _since += pause;
        // One long pause is no slower pace, but several in a row are, also right after a change. Then everything goes on at its real speed and not in slow motion.
        _row = pause > Every * _beat * 1.5 ? _row + 1 : 0;
        // As soon as they come in time again it goes on as planned, or it would race.
        var plan = Every * _beat;
        if (_row >= 4) (_real, _debt) = (Math.Max(_real, plan) + (pause - Math.Max(_real, plan)) * 0.35, 0);
        else (_real, _debt) = (0, _since < Settles ? 0 : Math.Max(-plan, _debt + Math.Min(pause, plan * 3) - Step));
        // Far too much for this card: at once to the size that fits, instead of step by step.
        _heavy = took / 1000 > room * 1.8 ? _heavy + 1 : 0;
        if (_heavy >= 6 && _at < _levels.Length - 1)
        {
            var to = _at;
            do _failed[to++]++; while (to < _levels.Length - 1 && Needs(to) > 0.85);
            Go(to);
            return;
        }
        if (_since < Settles) return; // The first ones after a change say nothing.
        // It is the card only when drawing takes that long, and not when the page itself was busy.
        _late = late && took / 1000 > room * 0.8 ? _late + pause : Math.Max(0, _late - pause * 0.25);
        if (_late > 1.2 && _at < _levels.Length - 1) { _failed[_at]++; Go(_at + 1); return; }
        // Whatever holds them up: when not every picture of a fast screen gets a new one, every second one looks smoother, as that comes evenly.
        // When the page itself came late, fewer pictures would not help.
        _uneven += ((late && !page ? 1 : 0) - _uneven) * Math.Min(1, pause / 3);
        if (Now.All && _since > 4 && _uneven > 0.05) { var from = _at; while (Now.All) _failed[_at++]++; Go(_at); _from = from; return; }
        if (_at <= _top) return;
        // Up again when that would leave a good deal of time: to where it was, as another size is a moment of standing still.
        // One step at once to the best one, for each is seen.
        var up = _from >= 0 ? _from : _at - 1;
        while (_from < 0 && up > _top && _levels[up - 1].All == Now.All && _failed[up - 1] == 0 && Needs(up - 1) < 0.6) up--;
        var next = _levels[up];
        _good = Needs(up) < 0.6 && !late ? _good + pause : Math.Max(0, _good - pause * 3);
        // The first time it is quick about it. Going from sixty to all of them is seen most, so that is tried only once more.
        if (_good > (_failed[up] > 0 ? 25 * _failed[up] : _changes == 0 ? 1 : 5) && _failed[up] < (next.All && !Now.All ? 2 : 3)) Go(up);
    }
    private const double Settles = 1.2;
    /// <summary>How much of its time a picture would take there, going by what one takes now.</summary>
    private double Needs(int level) => _took * Math.Pow(_levels[level].Size / Now.Size, 2) / (_levels[level].All ? _beat : Math.Max(_beat, 1 / 60.0));

    private void Go(int to) { _from = -1; (_at, _late, _good, _since, _took, _uneven, _real, _debt, _row, _heavy) = (to, 0, 0, 0, 0, 0, 0, 0, 0, 0); _changes++; }

    // ---- Each second that was not good, for the log ----

    /// <summary>What a beat of the page without a new picture waited for.</summary>
    public enum Wait { Drawing, Reading, Asking }
    private readonly int[] _waits = new int[3];
    private double _second, _content;
    private int _inSecond, _beats, _told;
    public void Waited(Wait on) => _waits[(int)on]++;
    /// <summary>So much further is what the next picture shows.</summary>
    public void Goes(double seconds) => _content += seconds;

    /// <summary>One more beat of the page, and maybe a new picture with it. Gives a line when a second is over that was not good.</summary>
    public string? Second(double gone, bool picture)
    {
        if (gone is <= 0 or > 1) { Fresh(); return null; }
        (_second, _beats, _inSecond) = (_second + gone, _beats + 1, _inSecond + (picture ? 1 : 0));
        if (_second < 1) return null;
        var (planned, speed) = (_second / (Every * _beat), _content / _second);
        // The first hundred of them, then one of twenty.
        var bad = (_inSecond < planned * 0.85 || speed is < 0.85 or > 1.15) && (++_told < 100 || _told % 20 == 0);
        var said = !bad ? null : FormattableString.Invariant(
            $"slow second: {_inSecond} pictures of {planned:0}, the page came {_beats} times, everything moved at {speed * 100:0} % of its speed, {_high:0} lines, {_took * 1000:0.0} ms each; waited for the drawing {_waits[0]}, for Windows to read the last one {_waits[1]}, to ask {_waits[2]} times");
        Fresh();
        return said;
        void Fresh() { (_second, _content, _inSecond, _beats) = (0, 0, 0, 0); Array.Clear(_waits); }
    }

    /// <summary>There is enough for a line in the log: once a minute.</summary>
    public bool Full => _all > 60;

    /// <summary>What a picture took of the time of the page itself, in milliseconds.</summary>
    public void Cost(double ms) { _costs++; _cost += ms; _most = Math.Max(_most, ms); }

    /// <summary>What the card itself needed for one, and its clock when that was asked for.</summary>
    public void Card(double ms, int clock)
    {
        (_cards, _card, _cardMost) = (_cards + 1, _card + ms, Math.Max(_cardMost, ms));
        if (clock > 0) (_slowest, _fastest) = (_slowest == 0 ? clock : Math.Min(_slowest, clock), Math.Max(_fastest, clock));
    }
    private int _cards, _slowest, _fastest;
    private double _card, _cardMost;

    /// <summary>What it was like since the last time, when there was enough of it.</summary>
    public string? Said()
    {
        var said = _all > 3 || _pages.Sum(p => p.All) > 3 ? Describe() + Pages() + Gaps() : null;
        Array.Clear(_pages);
        (_costs, _cost, _most) = (0, 0, 0);
        (_cards, _card, _cardMost, _slowest, _fastest) = (0, 0, 0, 0, 0);
        (_shown, _slow, _changes, _all, _longest, _worst) = (0, 0, 0, 0, 0, 0);
        (_byPage, _byDrawing, _whole, _pausesBefore) = (0, 0, 0, GC.GetTotalPauseDuration());
        Array.Clear(_gaps);
        return said;
    }

    /// <summary>After how many pictures of the screen the next one came, and what held up those that were late.</summary>
    private string Gaps() => _shown == 0 ? "" : FormattableString.Invariant(
        $"; after 1, 2, 3 and more pictures of the screen: {string.Join(", ", _gaps)}; for each one {_whole / Math.Max(0.001, _all) * 100:0} % of the time; late by the page {_byPage}, by drawing {_byDrawing}, otherwise {_slow - _byPage - _byDrawing}; memory cleared for {(GC.GetTotalPauseDuration() - _pausesBefore).TotalMilliseconds:0} ms");

    private string Pages()
    {
        var all = "";
        for (var i = 0; i < 3; i++)
            if (_pages[i] is { Pages: > 0 } p)
                all += FormattableString.Invariant($"; {(ThemeUse)i switch { ThemeUse.Rest => "page at rest", ThemeUse.Moving => "page moving", _ => "menu open" }}: {p.Pages} pictures, {p.Late} late, the worst {p.Worst * 1000:0} ms{(p.Late == 0 ? "" : FormattableString.Invariant($", its thread busy for {p.Busy} of those, {p.After} right after a new one"))}");
        return all + (Strained ? "; the theme holds still while the page moves" : "");
    }

    public string Describe() => FormattableString.Invariant(
        $"{_high:0} lines, {_shown / Math.Max(0.001, _all):0.0} pictures a second on a screen with {1 / _beat:0}, {_took * 1000:0.0} ms each, at most {_worst:0.0}{(_cards == 0 ? "" : FormattableString.Invariant($" (the card {_card / _cards:0.0}, at most {_cardMost:0.0}{(_fastest == 0 ? "" : $", at {_slowest} to {_fastest} MHz")})"))}, {_slow} of {_shown} late, longest {_longest * 1000:0} ms, {_changes} changes of size, {_cost / Math.Max(1, _costs):0.00} ms of the page, at most {_most:0.0}");
}
