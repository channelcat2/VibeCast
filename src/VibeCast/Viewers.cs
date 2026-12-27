using System.IO;
using System.Windows;
using VibeCast.Core;

namespace VibeCast;

internal static class ViewerLooks
{
    /// <summary>More would not fit beside each other.</summary>
    public const int Most = 8;

    /// <summary>What the server is told of them.</summary>
    public static Profile Profile(this Viewer v) => new(v.Name, Faces.Near(v.Avatar), v.Colour) { Avatar = v.Avatar };
    public static void Look(this Viewer v, Profile p) => (v.Name, v.Avatar, v.Colour) = (p.Name, Avatar.LookOf(p.Avatar, p.Face), p.Colour);
    public static AvatarView Face(this Viewer v, double size) => new(v.Avatar, v.Colour, size, size) { Frame = AvatarFrame.Head, Rate = 30 };
    /// <summary>An app has a sign-in of its own for them, and not the one of the first profile.</summary>
    public static bool Shares(this Viewer v, string app) => !v.IsFirst && !v.Own.Contains(app);
}

/// <summary>The profiles: who watches now, and changing to somebody else without starting VibeCast again.</summary>
public sealed partial class MainWindow
{
    private readonly WhoPage _whoPage;
    internal WhoPage Who => _whoPage;

    /// <summary>Whoever was here before there were profiles becomes the first one, with everything where it is.</summary>
    public Viewer FirstViewer()
    {
        if (Settings.Viewers.Find(v => v.IsFirst) is { } there) return there;
        Settings.KeepOriginal();
        var first = new Viewer { Id = Viewer.First };
        if (Link.Me is { } me) first.Look(new(me.Name, me.Face, me.Colour) { Avatar = me.Avatar });
        else first.Look(ProfileSetup.Fresh(this, _who?.Name.Split('@')[0] is { Length: > 0 } plex ? plex : Environment.UserName));
        Settings.Viewers.Insert(0, first);
        Settings.ViewerNow = first.Id;
        Settings.Save();
        Link.Rebind();
        return first;
    }

    /// <summary>The page with everybody to choose from.</summary>
    public void AskWho(Viewer? at = null)
    {
        if (_closing || Settings.Viewers.Count < 2 || !Together.MayLeave()) return;
        EndHomeward();
        _escape.Close();
        _keyboard.Close();
        Preview.Stop();
        _whoPage.Open(at);
    }

    public void AddViewer() => Open(new ProfileSetup(this));

    /// <summary>The page over all others goes. The home page rises when nobody has seen it yet.</summary>
    internal void ShowsHomeAgain(Action? entered)
    {
        if (!_atHome || _playback.Active || _closing) return;
        if (entered is not null) entered();
        else if (!_home.IsVisible) { _home.Enter(); PrepareWeb(); }
        else _home.Reload();
    }

    private bool _changing;

    /// <summary>Somebody else watches from now on. Everything of whoever did leaves the screen first.</summary>
    internal async Task ChangeViewer(Viewer to)
    {
        if (_changing || _closing || to == Settings.Now) return;
        _changing = true;
        try
        {
            _turn++;
            EndHomeward();
            await _playback.Stop(false);
            Together.Corner.Close();
            LeavePlugin();
            (_atHome, _homeDepth, _backToPage, _barFocused) = (true, 0, false, false);
            _connecting.Cancel(); // Nothing that is still on its way may show up for somebody else.
            _connected = false;
            _web.Afresh();
            ScreenBack();
            SoundBack();
            _ui.Visibility = Visibility.Collapsed;

            Settings.Change(to);
            var folder = Settings.FolderOf(to);
            Directory.CreateDirectory(folder);
            _shelf.Open(Path.Combine(folder, "continue.json"));
            _history.Open(Path.Combine(folder, "history.json"));
            (_who, _people, _plexAddresses, Server) = (null, [], [], null!);
            _web.Subtitles = Settings.Subtitles;
            _playback.UseSubtitles();
            _playback.UseFilter();
            _filtering.UseWebFilter();
            Link.Rebind();
            Plugins.SayProfile();
            ForgetHome();
            _home.Afresh();
            Connect();
            SettingsChanged();
        }
        finally { _changing = false; }
    }

    /// <summary>Removes a profile with everything it has on this PC. The first one stays, for the others share its sign-ins.</summary>
    public async Task RemoveViewer(Viewer who)
    {
        if (who.IsFirst || !Settings.Viewers.Contains(who)) return;
        if (Settings.Now == who) await ChangeViewer(FirstViewer());
        if (Settings.Now == who) return;
        Settings.Viewers.Remove(who);
        if (Settings.Viewers.Count == 1) Settings.AskWho = true;
        Settings.Save();
        _home.BuildChips();
        if (who.Own.Any(a => a != "plex")) await _web.Erase("viewer-" + who.Id);
        try { if (Directory.Exists(Settings.FolderOf(who))) Directory.Delete(Settings.FolderOf(who), true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { InputLog.Note($"The folder of a profile could not be deleted: {e.Message}"); }
    }

    /// <summary>Whether they use the sign-in of the first profile in that app, or one of their own.</summary>
    public void Share(Viewer who, string app, bool share)
    {
        if (who.IsFirst || who.Shares(app) == share) return;
        if (share) who.Own.Remove(app); else who.Own.Add(app);
        if (app == "plex")
        {
            var to = share ? PlexOf(FirstViewer()) : [];
            if (who == Settings.Now)
            {
                (Settings.ProtectedToken, Settings.ProtectedHomeToken, Settings.ServerId, Settings.ServerUri, Settings.ProtectedServerToken) = (
                    (string?)to[nameof(Settings.ProtectedToken)], (string?)to[nameof(Settings.ProtectedHomeToken)], (string?)to[nameof(Settings.ServerId)],
                    (string?)to[nameof(Settings.ServerUri)], (string?)to[nameof(Settings.ProtectedServerToken)]);
                (_who, _people) = (null, []);
                Settings.Save();
                Connect();
                return;
            }
            who.Kept ??= [];
            foreach (var name in PlexSettings) who.Kept[name] = to[name]?.DeepClone();
        }
        else if (who == Settings.Now) _web.Afresh(app);
        Settings.Save();
    }

    private static readonly string[] PlexSettings =
        [nameof(Settings.ProtectedToken), nameof(Settings.ProtectedHomeToken), nameof(Settings.ServerId), nameof(Settings.ServerUri), nameof(Settings.ProtectedServerToken)];

    /// <summary>The Plex sign-in of a profile.</summary>
    internal System.Text.Json.Nodes.JsonObject PlexOf(Viewer who)
    {
        var all = who == Settings.Now ? Personal.Take(Settings) : who.Kept ?? [];
        return new(PlexSettings.Select(n => KeyValuePair.Create(n, all[n]?.DeepClone())));
    }

    /// <summary>The people of the Plex home, for choosing who a new profile is there.</summary>
    internal IReadOnlyList<PlexUser> PlexHome => _people;
    internal PlexUser? PlexUserNow => _who;

    /// <summary>Signs a profile in to Plex as somebody of the Plex home. Says what was wrong, or null.</summary>
    internal async Task<string?> PlexAs(Viewer who, PlexUser user, string? pin)
    {
        var main = Settings.Unprotect(Settings.ProtectedHomeToken) ?? Token;
        if (main is null) return "Sign in to Plex again.";
        try
        {
            if (await _account.SwitchUserAsync(main, user, pin) is not { } token) return pin is null ? "Plex denied access." : "Incorrect PIN.";
            who.Kept ??= [];
            (who.Kept[nameof(Settings.ProtectedHomeToken)], who.Kept[nameof(Settings.ProtectedToken)], who.Kept[nameof(Settings.ProtectedServerToken)]) = (Settings.Protect(main), Settings.Protect(token), null);
            return null;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return "Plex isn't responding. Check the internet connection."; }
    }

    /// <summary>The lines about profiles in the menu of VibeCast's own pages.</summary>
    private IEnumerable<MenuItem> ViewerItems()
    {
        if (Settings.Viewers.Count > 1)
            yield return new("Switch profile", () => AskWho(), Then.Leave) { Icon = MenuIcons.Person, Value = () => Settings.Now?.Name ?? "", Help = "Choose who's watching. Each profile has its own home page, history and sign-ins." };
        else if (_atHome)
            yield return new("Add profile", AddViewer, Then.Leave) { Icon = MenuIcons.Person, Help = "For someone else who uses VibeCast, with their own home page, history and sign-ins." };
    }
}
