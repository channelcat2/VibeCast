using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>Who may see, write to and invite whom. All of it is decided here, so that it also holds for a VibeCast that shows something else.</summary>
internal sealed partial class Store
{
    private PersonRow? Who(string? id) => id is null ? null : _all.People.Find(p => p.Id == id);
    private static SocialPrefs Prefs(PersonRow p) => p.Social ?? new();
    private static bool Apart(PersonRow a, PersonRow b) => a.Blocked.Contains(b.Id) || b.Blocked.Contains(a.Id);
    private bool Can(PersonRow p, string permission) => Granted(p).Contains(permission);
    public bool Can(string person, string permission) { lock (Gate) return Who(person) is { } p && Can(p, permission); }
    /// <summary>A group that may have no friends has none, so that nothing meant for friends gets to it or from it.</summary>
    private bool Friends(PersonRow a, PersonRow b) => a.Friends.Contains(b.Id) && b.Friends.Contains(a.Id) && Can(a, Permissions.Friends) && Can(b, Permissions.Friends);
    private bool Fits(PersonRow of, PersonRow who, Audience a) => a == Audience.Everyone || a == Audience.Friends && Friends(of, who);
    private bool Shows(PersonRow of, PersonRow to) => Fits(of, to, Prefs(of).Activity) && Can(of, Permissions.Activity);
    private bool Seen(PersonRow of, PersonRow by) => of.Id == by.Id || !Apart(of, by) && Prefs(of).Presence != Presence.Hidden;
    private bool Reaches(PersonRow from, PersonRow to) => !Apart(from, to) && Fits(to, from, Prefs(to).Messages) && Can(from, Permissions.Messages) && Can(to, Permissions.Messages);

    /// <summary>What somebody is told about another one.</summary>
    /// <param name="mine">Everybody who uses the VibeCast that asks.</param>
    /// <param name="party">Who the host of their party is, and whether both are in it. Null when they are in none.</param>
    public Person Shown(string? by, List<string> mine, PersonRow p, bool online, Activity? doing, (string Host, bool Both)? party, bool manages)
    {
        lock (Gate)
        {
            var row = new Person(p.Id, p.Name, p.Face, p.Colour) { Avatar = p.Avatar, Owner = p.Owner, Level = p.Level, Groups = manages ? p.Groups : null, Logins = manages ? [.. p.Accounts.Select(a => a.Service)] : null };
            // Who has not said yet who they are sees that somebody is there, but only those who let everybody see it. Whoever is blocked must not get around that so.
            if (Who(by) is not { } me) return row with { Online = online && Prefs(p).Presence != Presence.Hidden && !mine.Exists(m => Who(m) is { } one && Apart(one, p)) };
            if (me.Id == p.Id) return row with { Online = online, Busy = Prefs(p).Presence == Presence.Busy, Doing = Told(p, doing)?.Text };
            // Those who are together have to know who is there, or their films would not stay in step.
            var seen = online && (Seen(p, me) || party is { Both: true });
            return row with
            {
                Online = seen, Busy = seen && !Apart(p, me) && Prefs(p).Presence == Presence.Busy, Doing = seen && !Apart(p, me) && Shows(p, me) ? Told(p, doing)?.Text : null,
                Bond = me.Blocked.Contains(p.Id) ? Bond.Blocked : Friends(me, p) ? Bond.Friend : !Can(me, Permissions.Friends) ? Bond.None : me.Wishes.Contains(p.Id) ? Bond.Asks : p.Wishes.Contains(me.Id) ? Bond.Asked : Bond.None,
                NoMessages = !Reaches(me, p), NoInvites = !MayInvite(me, p), Entry = party is { Both: false, Host: var host } && seen ? Way(me, p, host) : Entry.None,
            };
        }
    }

    private static Activity? Told(PersonRow p, Activity? doing) => Prefs(p) is { Activity: Audience.Nobody } ? null : Prefs(p).Titles ? doing : doing is null ? null : doing with { Title = null };
    /// <summary>What a VibeCast says of itself is only kept when somebody may see it.</summary>
    public Activity? Kept(string device, Activity? doing) { lock (Gate) return User(device) is { } p && Can(p, Permissions.Activity) ? Told(p, doing) : null; }

    /// <summary>
    /// Whether somebody may have what the owner shares. What lasts hangs on it, so being signed out for a while doesn't count, but whoever can't use the server
    /// or is blocked by the owner has nothing.
    /// </summary>
    public bool Gets(string person, string permission)
    {
        lock (Gate) return Who(person) is { } p && (p.Owner || Can(p, permission) && Can(p, Permissions.Use) && Owner?.Blocked.Contains(person) != true);
    }

    private bool MayInvite(PersonRow from, PersonRow to) => !Apart(from, to) && Fits(to, from, Prefs(to).Invites);
    public bool MayInvite(string from, string to) { lock (Gate) return Who(from) is { } a && Who(to) is { } b && MayInvite(a, b); }
    public bool Reaches(string from, string to) { lock (Gate) return Who(from) is { } a && Who(to) is { } b && Reaches(a, b); }
    /// <summary>Somebody wants nothing from another one. Guests with a phone are not on the server, so nobody can block those.</summary>
    public bool Blocks(string who, string whom) { lock (Gate) return Who(who)?.Blocked.Contains(whom) == true; }
    /// <summary>Whether somebody may know that another one is there.</summary>
    public bool Sees(string? by, string? whom) { lock (Gate) return Who(whom) is not { } p || (Who(by) is { } me ? Seen(p, me) : Prefs(p).Presence != Presence.Hidden); }

    /// <summary>How one gets into the party of somebody: as its host lets others in. To ask, one has to know that they are in one.</summary>
    private Entry Way(PersonRow me, PersonRow to, string host)
    {
        if (!Seen(to, me) || Who(host) is not { } h || Apart(h, me)) return Entry.None;
        return Seen(h, me) && Fits(h, me, Prefs(h).Join) ? Entry.Open : Shows(to, me) ? Entry.Ask : Entry.None;
    }
    public Entry Way(string me, string to, string host) { lock (Gate) return Who(me) is { } a && Who(to) is { } b ? Way(a, b, host) : Entry.None; }

    public SocialPrefs? SocialOf(string? person) { lock (Gate) return Who(person) is { } p ? Prefs(p) : null; }

    private void Put(PersonRow p) => _all.People[_all.People.FindIndex(o => o.Id == p.Id)] = p;
    public void Set(string person, SocialPrefs prefs) { lock (Gate) if (Who(person) is { } p) { Put(p with { Social = prefs.Clean() }); Save(); } }

    private const string Gone = "That person is no longer on the server.";
    /// <summary>These say what is wrong, or give null when it is done.</summary>
    public (int Status, string Why)? Befriend(string me, string whom)
    {
        lock (Gate)
        {
            if (Who(me) is not { } a || Who(whom) is not { } b || me == whom) return (404, Gone);
            if (!Can(a, Permissions.Friends)) return (403, "Your group can't add friends on this server.");
            if (a.Blocked.Contains(whom)) return (409, $"Unblock {b.Name} first.");
            // Whoever is blocked is not told so.
            if (b.Blocked.Contains(me) || !Can(b, Permissions.Friends)) return (403, $"{b.Name} can't be added right now.");
            if (a.Friends.Contains(whom)) return null;
            if (a.Wishes.Contains(whom))
            {
                Put(a with { Wishes = [.. a.Wishes.Where(w => w != whom)], Friends = [.. a.Friends, whom] });
                Put(b with { Wishes = [.. b.Wishes.Where(w => w != me)], Friends = [.. b.Friends.Where(f => f != me), me] });
            }
            else if (!b.Wishes.Contains(me)) Put(b with { Wishes = [.. b.Wishes, me] });
            else return null;
            Save();
            return null;
        }
    }

    public void Unfriend(string me, string whom) { lock (Gate) { Part(me, whom); Save(); } }
    private void Part(string a, string b)
    {
        foreach (var (one, other) in new[] { (a, b), (b, a) })
            if (Who(one) is { } p) Put(p with { Friends = [.. p.Friends.Where(f => f != other)], Wishes = [.. p.Wishes.Where(w => w != other)] });
    }

    public (int Status, string Why)? Block(string me, string whom, bool on)
    {
        lock (Gate)
        {
            if (Who(me) is null || me == whom) return (404, Gone);
            if (on && Who(whom) is null) return (404, Gone);
            if (on) Part(me, whom);
            var p = Who(me)!;
            List<string> rest = [.. p.Blocked.Where(b => b != whom)];
            Put(p with { Blocked = on ? [.. rest, whom] : rest });
            Save();
            return null;
        }
    }

    /// <summary>Nobody remembers somebody who was removed.</summary>
    private void ForgetIn(string id)
    {
        foreach (var p in _all.People.Where(p => p.Friends.Contains(id) || p.Wishes.Contains(id) || p.Blocked.Contains(id)).ToList())
            Put(p with { Friends = [.. p.Friends.Where(f => f != id)], Wishes = [.. p.Wishes.Where(w => w != id)], Blocked = [.. p.Blocked.Where(b => b != id)] });
    }
}
