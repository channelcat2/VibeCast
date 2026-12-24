using System.Numerics;
using System.Windows;
using VibeCast.Core;

namespace VibeCast;

// Laser pointers: whoever holds the button shines at a place of the picture, and everybody in the party sees it there.
public sealed partial class Together
{
    private Laser? _shone;
    private long _shoneAt;

    /// <summary>One points at that place of the page with one's own laser pointer, and it shines or not.</summary>
    internal void Shine(Point at, bool lit)
    {
        if (Me is not { } me) return;
        if (lit && (!CanReact || Hushed())) lit = false;
        if (!PageShown && _window.Settings.PartyFaces && !Faces.IsOpen && !_across.IsOpen) ShowFaces(me);
        var hand = Lights(me, at, lit);
        if (lit)
        {
            if (Shots.Hidden) Show(Shots, Who(me)?.Colour ?? 0, true);
            Shots.Shine(me, hand, at, Who(me)?.Colour ?? 0, own: true);
        }
        else Shots.Dark(me);

        // While it is dark, the others only see where the character points.
        var (now, field) = (Environment.TickCount64, Field);
        var laser = new Laser(me, Math.Round((at.X - field.X) / field.Width, 4), Math.Round((at.Y - field.Y) / field.Height, 4), lit);
        if (!lit && _shone is not { On: true }) return;
        if (lit && _shone is { On: true } && now - _shoneAt < (laser == _shone ? Laser.StillMs : Laser.MoveMs)) return;
        // Far beside the picture the message would say nothing.
        if (Math.Abs(laser.X - 0.5) > 1 || Math.Abs(laser.Y - 0.5) > 1) laser = laser with { X = Math.Clamp(laser.X, -0.5, 1.5), Y = Math.Clamp(laser.Y, -0.5, 1.5) };
        (_shone, _shoneAt) = (laser, now);
        _link.Say(new Live(Laser.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(laser, ServerClient.Json) });
    }

    /// <summary>Somebody else shines somewhere, or no longer.</summary>
    private void Lights(Live live)
    {
        if (live.Data is not { } data || Laser.Read(data) is not { } laser || laser.From == Me && Aim.IsOn) return; // From one's own phone it comes here too.
        if (!laser.On) { Shots.Dark(laser.From); return; }
        if (Silenced(laser.From) || !CanReact || !Party!.Members.Contains(laser.From) && !IsGuest(laser.From) || !_window.Settings.PartyFaces || _window.WindowState == WindowState.Minimized) { Shots.Dark(laser.From); return; }
        if (!PageShown) ShowFaces(laser.From);
        var (at, colour) = (At(new Shot(laser.From, laser.X, laser.Y)), Who(laser.From)?.Colour ?? 0);
        var hand = Lights(laser.From, at, true);
        if (Shots.Hidden) Show(Shots, colour, Aim.IsOn || Quick.IsOpen);
        Shots.Shine(laser.From, hand, at, colour, own: false);
        if (Aim.IsOn) Aim.Place(); // The mouse is for the crosshair, whatever has come up.
    }

    /// <summary>Somebody's character points its laser pointer there.</summary>
    /// <returns>Where the beam begins when it ends at a place, or null while that can't be seen. For the thread that draws it.</returns>
    private Func<Point, Point?> Lights(string who, Point at, bool lit)
    {
        Vector2 From(Point p) => Vector2.Normalize(new((float)(at.X - p.X), (float)(p.Y - at.Y) + 0.01f));
        Point? seen = null;
        foreach (var v in AvatarView.Seen(who))
        {
            if ((Middle(v) ?? Head(who)) is not { } middle) continue;
            var turned = From(middle);
            v.Tell(a => a.Shine(turned, lit));
            seen ??= middle;
        }
        if (Head(who) is { } head)
        {
            var way = From(head);
            Avatar.TellAll(who, a => a.Shine(way, lit));
            Faces.Stage?.Shine(who, OnStage(at), way, lit);
            if (!(_window.InGame && _places?.ContainsKey(who) == true) && Faces.Stage is { IsOpen: true } stage && !PartyStage.Broken)
            {
                var by = OnPage(default);
                return _ => stage.MuzzleOf(who) is { } end ? new Point(end.At.X + by.X, end.At.Y + by.Y) : null;
            }
            seen = head;
        }
        if (seen is not { } begins) return static _ => null;
        // A page or an icon doesn't say where the hand is.
        return to => { var way = to - begins; return way.Length < 80 ? null : begins + way * (64 / way.Length); };
    }
}
