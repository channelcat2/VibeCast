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
    internal void TakeAim()
    {
        if (!CanReact) return;
        ShowFaces(Me);
        Aim.Start(); // Before the reactions go, whose end would give the keyboard back to the page of a service.
        Quick.Close();
    }

    /// <summary>The window of the shots, where it belongs.</summary>
    internal void Show(ShotStage shots, int colour, bool above)
    {
        var dots = System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX;
        var (at, view) = (_window.PointAt(0, 0), _window.ViewSize);
        shots.Ready(colour, _window.UiScale * dots);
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
        AvatarView.TellAll(who, a => { a.Feel(Reaction.Gun); a.Toward(way); });
        Panel.Fly(who, "\U0001F4A5");
        var side = Head(who) is { } from ? Side(from) : 0.5;
        Toys.Shot(side, who == Me);
        if (PageShown) { Page!.Fly(who, "\U0001F4A5"); return; }
        ShowFaces(who);
        Faces.Fly(who, Reaction.Gun);
        Faces.Stage?.Tell(who, a => a.Toward(way));
        _across.Fly(who, Reaction.Gun);
        if (Head(who) is not { } head) return;
        var colour = Who(who)?.Colour ?? 0;
        Show(Shots, colour, Quick.IsOpen || Aim.IsOn);
        Shots.Air(Muzzle(who, head, way), colour);
    }

    /// <summary>One's own character points at what one aims at.</summary>
    internal void Points(Point at)
    {
        if (Me is not { } me || Head(me) is not { } head) return;
        var way = new Vector2((float)(at.X - head.X), (float)(head.Y - at.Y));
        AvatarView.TellAll(me, a => a.Point(way));
        Faces.Stage?.Aim(me, OnStage(at), way, fire: false);
    }

    /// <summary>Fires at a place of the page. False when that was too soon after the ones before.</summary>
    internal bool Fire(Point at)
    {
        if (!CanReact || Me is not { } me || !_shots.Take(Environment.TickCount64)) return false;
        var field = Field;
        var shot = new Shot(me, Math.Round((at.X - field.X) / field.Width, 4), Math.Round((at.Y - field.Y) / field.Height, 4));
        _fired.Enqueue(Environment.TickCount64);
        Hole(shot);
        _link.Say(new Live(Shot.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(shot, ServerClient.Json) });
        return true;
    }

    private void Hears(Live live)
    {
        if (live.Data is not { } data || Shot.Read(data) is not { } shot || !CanReact || !Party!.Members.Contains(shot.From)) return;
        while (_fired.TryPeek(out var at) && Environment.TickCount64 - at > 5000) _fired.Dequeue();
        if (shot.From == Me && _fired.TryDequeue(out _)) return; // It was shown when it was fired.
        if (_window.Settings.PartyFaces && _window.WindowState != WindowState.Minimized) Hole(shot);
    }

    private void Hole(Shot shot)
    {
        var (field, colour) = (Field, Who(shot.From)?.Colour ?? 0);
        var at = new Point(field.X + shot.X * field.Width, field.Y + shot.Y * field.Height);
        if (!PageShown) ShowFaces(shot.From);
        var head = Head(shot.From);
        var way = Vector2.UnitY;
        if (head is { } h)
        {
            way = Vector2.Normalize(new((float)(at.X - h.X), (float)(h.Y - at.Y) + 0.01f));
            AvatarView.TellAll(shot.From, a => a.Shoot(way));
            Faces.Stage?.Aim(shot.From, OnStage(at), way, fire: true);
        }
        Show(Shots, colour, Aim.IsOn || Quick.IsOpen);
        Shots.Hit(head is { } m ? Muzzle(shot.From, m, way) : () => null, at, colour);
        Toys.Hit(Side(at), shot.From == Me);
        if (Aim.IsOn) Aim.Place(); // The mouse is for the crosshair, whatever has come up.
    }
}
