using System.Numerics;
using System.Windows;
using VibeCast.Core;

namespace VibeCast;

// Shots: into the air, which is a reaction like the others, and at the picture, where everybody in the party sees the hole.
public sealed partial class Together
{
    private readonly Patience _shots = new(Shot.Most, Shot.EveryMs);
    private readonly Queue<long> _fired = [];
    internal ShotStage Shots { get; } = new();
    internal Aim Aim { get; }

    /// <summary>The crosshair, from the reactions.</summary>
    internal void TakeAim() => Take(laser: false);
    /// <summary>The same with a laser pointer, which shines for as long as the button is held.</summary>
    internal void TakeLaser() => Take(laser: true);

    private void Take(bool laser)
    {
        if (!CanReact || Hushed()) return;
        CloseMenu(); // While it is open every press is its own.
        ShowFaces(Me);
        Aim.Start(laser); // Before the reactions go, whose end would give the keyboard back to the page of a service.
        Quick.Close();
    }

    /// <summary>The window of the shots, where it belongs.</summary>
    internal void Show(ShotStage shots, int colour, bool above)
    {
        shots.Ready(colour, _window.UiScale * System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX);
        Show(shots, above);
    }

    /// <summary>An effect of a popup, at a place of the window from 0 to 1.</summary>
    internal void Happen(string effect, string emoji, Point at, double seconds)
    {
        if (!Shots.ReadyFor(effect, emoji, _window.UiScale * System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX)) return;
        Show(Shots, _shotsAbove && Aim.IsOn);
        Size page = new(_window.ViewSize.Width / _window.UiScale, _window.ViewSize.Height / _window.UiScale);
        Shots.Celebrate(effect, new(at.X * page.Width, at.Y * page.Height), page, emoji, seconds);
    }

    private void Show(ShotStage shots, bool above)
    {
        var dots = System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX;
        var (at, view) = (_window.PointAt(0, 0), _window.ViewSize);
        (_shotsAbove, _shotsAt) = (above, Environment.TickCount64);
        if (!_afterShots.IsEnabled) _afterShots.Start();
        shots.ShowAt(new System.Windows.Interop.WindowInteropHelper(_window).Handle, (int)Math.Round(at.X * dots), (int)Math.Round(at.Y * dots), (int)(view.Width * dots), (int)(view.Height * dots), above);
    }

    private bool _shotsAbove;
    private long _shotsAt;
    private readonly System.Windows.Threading.DispatcherTimer _afterShots = new() { Interval = TimeSpan.FromMilliseconds(500) };

    /// <summary>
    /// What a shot is told by, on a page as high as the window: 16:9 around the middle, as wide as the picture. So a hole is at the same place of a film
    /// for all, also when one has it with black bars and another fills a wide screen with it.
    /// </summary>
    private Rect Field
    {
        get
        {
            var (s, view) = (_window.UiScale, _window.ViewSize);
            var (w, h) = (view.Width / s, view.Height / s);
            var wide = _window.Frame.Width / s;
            if (_window.Playback.Active) wide = Math.Max(wide, Math.Min(w, h * _window.Playback.Shape));
            return new((w - wide) / 2, (h - wide * 9 / 16) / 2, wide, wide * 9 / 16);
        }
    }

    /// <summary>From the places of the characters to those of the shots, whose page begins at the edge of the window.</summary>
    private Point OnPage(Point p) => new(p.X + _window.Frame.Left / _window.UiScale, p.Y + _window.Frame.Bottom / _window.UiScale - 1080);

    private Point OnStage(Point p) { var by = OnPage(default); return new(p.X - by.X, p.Y - by.Y); }

    private Point? Head(string who) => _window.InGame && _places?.TryGetValue(who, out var at) == true ? OnPage(at) : (Faces.HeadOf(who) ?? _across.HeadOf(who)) is { } head ? OnPage(head) : null;

    /// <summary>Asked again and again by the thread of the shots, until the gun is up.</summary>
    private Func<(Point At, double Way)?> Muzzle(string who, Point head, Vector2 way)
    {
        if (_window.InGame && _places?.ContainsKey(who) == true || Faces.Stage is not { IsOpen: true } stage || PartyStage.Broken) return () => (new(head.X + 64 * way.X, head.Y - 64 * way.Y), Math.Atan2(-way.Y, way.X)); // A page or an icon doesn't say where it is.
        var by = OnPage(default);
        return () => stage.MuzzleOf(who) is { } gun ? (new(gun.At.X + by.X, gun.At.Y + by.Y), gun.Way) : null;
    }

    /// <summary>Where on the screen that is, for the ears.</summary>
    private double Side(Point p) => p.X * _window.UiScale / Math.Max(1, _window.ViewSize.Width);

    /// <summary>Somebody fires into the air.</summary>
    private void Wild(string who)
    {
        var way = Avatar.IntoTheAir(Random.Shared); // The same wherever this character is seen.
        var left = way with { X = -way.X };
        TellEach(who, (a, right) => { a.Feel(Reaction.Gun); a.Toward(right ? left : way); });
        var side = Head(who) is { } from ? Side(from) : 0.5;
        Toys.Shot(side, who == Me);
        ShowFaces(who);
        Faces.Fly(who, Reaction.Gun);
        Faces.Stage?.Tell(who, a => a.Toward(way));
        // Whoever sits beside that takes cover, or most of them.
        foreach (var other in Crowd()) if (other.Id != who && Random.Shared.Next(4) > 0) { AvatarView.TellAll(other.Id, v => v.Cower()); Faces.Stage?.Tell(other.Id, a => a.Cower()); }
        _across.Fly(who, Reaction.Gun);
        if (Head(who) is not { } head) return;
        if (AtRight(head)) way = left;
        var colour = Who(who)?.Colour ?? 0;
        Show(Shots, colour, Quick.IsOpen || Aim.IsOn);
        Shots.Air(Muzzle(who, head, way), colour);
    }

    /// <summary>One's own character points at what one aims at.</summary>
    internal void Points(Point at)
    {
        if (Me is not { } me) return;
        if (_window.Settings.PartyFaces && !Faces.IsOpen && !_across.IsOpen) ShowFaces(me); // It stays for as long as one aims.
        Points(me, at, fire: false);
        var (now, field) = (Environment.TickCount64, Field);
        var aim = new Shot(me, Math.Round((at.X - field.X) / field.Width, 3), Math.Round((at.Y - field.Y) / field.Height, 3));
        if (now - _aimedAt < (aim == _aimed ? Shot.StillMs : Shot.AimMs)) return;
        (_aimed, _aimedAt) = (aim, now);
        _link.Say(new Live(Shot.Aiming) { Data = System.Text.Json.JsonSerializer.SerializeToElement(aim, ServerClient.Json) });
    }
    private Shot? _aimed;
    private long _aimedAt;

    /// <summary>Somebody else aims somewhere.</summary>
    private void Watches(Live live)
    {
        if (live.Data is not { } data || Shot.Read(data) is not { } aim || aim.From == Me || Silenced(aim.From) || !CanReact || !Party!.Members.Contains(aim.From) || !_window.Settings.PartyFaces || _window.WindowState == WindowState.Minimized) return;
        ShowFaces(aim.From);
        Points(aim.From, At(aim), fire: false);
    }

    private Point At(Shot shot) { var field = Field; return new(field.X + shot.X * field.Width, field.Y + shot.Y * field.Height); }

    /// <summary>Somebody's character points at a place of the page or fires at it, wherever it can be seen.</summary>
    /// <returns>Where its head is and which way that place is from there, or null when it can't be seen.</returns>
    private (Point Head, Vector2 Way)? Points(string who, Point at, bool fire)
    {
        Vector2 From(Point p) => Vector2.Normalize(new((float)(at.X - p.X), (float)(p.Y - at.Y) + 0.01f));
        (Point, Vector2)? seen = null;
        foreach (var v in AvatarView.Seen(who))
        {
            // Each from its own place, for a page shows them somewhere else than a film does.
            if ((Middle(v) ?? Head(who)) is not { } middle) continue;
            var turned = From(middle);
            v.Tell(a => { if (fire) a.Shoot(turned); else a.Point(turned); });
            seen ??= (middle, turned);
        }
        if (Head(who) is not { } head) return seen;
        var way = From(head);
        Avatar.TellAll(who, a => { if (fire) a.Shoot(way); else a.Point(way); });
        Faces.Stage?.Aim(who, OnStage(at), way, fire);
        return (head, way);
    }

    private Point? Middle(FrameworkElement v)
    {
        try { var p = v.TransformToAncestor(_window).Transform(new(v.ActualWidth / 2, v.ActualHeight * 0.45)); return new(p.X / _window.UiScale, p.Y / _window.UiScale); }
        catch (InvalidOperationException) { return null; } // In a window of its own.
    }

    /// <summary>Fires at a place of the page. False when that was too soon after the ones before.</summary>
    internal bool Fire(Point at)
    {
        if (!CanReact || Me is not { } me || Hushed() || !_shots.Take(Environment.TickCount64)) return false;
        var field = Field;
        var shot = new Shot(me, Math.Round((at.X - field.X) / field.Width, 4), Math.Round((at.Y - field.Y) / field.Height, 4));
        _fired.Enqueue(Environment.TickCount64);
        Hole(shot);
        _link.Say(new Live(Shot.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(shot, ServerClient.Json) });
        return true;
    }

    private void Hears(Live live)
    {
        if (live.Data is not { } data || Shot.Read(data) is not { } shot || Silenced(shot.From) || !CanReact || !Party!.Members.Contains(shot.From)) return;
        while (_fired.TryPeek(out var at) && Environment.TickCount64 - at > 5000) _fired.Dequeue();
        if (shot.From == Me && _fired.TryDequeue(out _)) return; // It was shown when it was fired.
        if (_window.Settings.PartyFaces && _window.WindowState != WindowState.Minimized) Hole(shot);
    }

    private void Hole(Shot shot)
    {
        var (at, colour) = (At(shot), Who(shot.From)?.Colour ?? 0);
        ShowFaces(shot.From);
        var gun = Points(shot.From, at, fire: true);
        Show(Shots, colour, Aim.IsOn || Quick.IsOpen);
        Shots.Hit(gun is { } g ? Muzzle(shot.From, g.Head, g.Way) : () => null, at, colour);
        Toys.Shot(gun is { } from ? Side(from.Head) : 0.5, shot.From == Me);
        Toys.Hit(Side(at), shot.From == Me);
        if (Aim.IsOn) Aim.Place(); // The mouse is for the crosshair, whatever has come up.
    }
}
