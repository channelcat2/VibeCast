using System.Windows;
using VibeCast.Core;

namespace VibeCast;

// Emojis that a character acts out with a thing in its hands: what is heard then, and what flies over the screen.
public sealed partial class Together
{
    private readonly Dictionary<string, (string What, long Until, object Mark)> _acts = [];

    /// <summary>What a character begins to act out now. Null for the other emojis, and while it is still at the same one.</summary>
    private EmojiAct? ActsOut(Reaction r)
    {
        var now = Environment.TickCount64;
        if (!EmojiAct.All.TryGetValue(r.What, out var act)) { _acts.Remove(r.From); return null; }
        if (_acts.TryGetValue(r.From, out var on) && on.What == r.What && now < on.Until) return null;
        _acts[r.From] = (r.What, now + (long)(act.Seconds * 1000), new());
        return act;
    }

    /// <summary>The same where no character of theirs can tell when it is so far: on a page, or as an icon.</summary>
    private async void Cues(string who, EmojiAct act)
    {
        if (who != Me && !_window.Settings.PartyFaces) return;
        var (mark, began) = (_acts[who].Mark, System.Diagnostics.Stopwatch.GetTimestamp());
        foreach (var (at, what) in act.Cues)
        {
            var wait = at * 1000 - System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            if (wait > 1) await Task.Delay((int)wait);
            if (!_acts.TryGetValue(who, out var now) || now.Mark != mark || !CanReact) return;
            if (Head(who) is { } head) Happens(who, what, new(head.X + 36, head.Y - 6), new(head.X, head.Y + 8));
            else Toys.Cue(what, 0.5, who == Me);
        }
    }

    private void Happens(string who, string cue, Point thing, Point mouth)
    {
        if (!CanReact) return;
#if DEBUG
        Dev.Mark($"cue {cue}");
#endif
        Toys.Cue(cue, Side(thing), who == Me);
        var dots = System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX;
        if (_window.WindowState == WindowState.Minimized || !Shots.Ready(cue, _window.UiScale * dots)) return;
        // Some come twenty times a second, and the window is there already.
        var above = Quick.IsOpen || Aim.IsOn;
        if (Shots.Hidden || above != _shotsAbove || Environment.TickCount64 - _shotsAt > 400) Show(Shots, Who(who)?.Colour ?? 0, above);
        var s = _window.UiScale;
        Shots.Act(cue, thing, mouth, new(_window.ViewSize.Width / s, _window.ViewSize.Height / s));
    }
}
