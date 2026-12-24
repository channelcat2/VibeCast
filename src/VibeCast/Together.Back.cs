using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Whoever couldn't open what the party has on gets there by themselves once what was missing is here: a plugin, a sign-in or the host's Plex server.
/// It makes no difference where they got it, in Party setup, in Settings or in the app itself.
/// </summary>
public sealed partial class Together
{
    private const long SignMs = 2000;
    /// <summary>The party's game that couldn't be joined here.</summary>
    private string? _noGame;
    /// <summary>The party's film that wasn't found, and the Plex server that was asked, if any.</summary>
    private (string Item, string? Server)? _notFound;
    /// <summary>The party's film whose service nobody was signed in to here.</summary>
    private string? _signedOut;
    /// <summary>What somebody signs in to for the party while nothing is on.</summary>
    private string? _signing;
    private bool _signed, _asksSign;
    private long _signAt;

    private void StartBack() => _window.Plugins.Changed += () => _window.Dispatcher.BeginInvoke(BackToGame, DispatcherPriority.Background); // With the plugin all there.

    private void BackToGame()
    {
        if (_noGame is null || _window.Ends) return;
        if (Party?.Now?.Item is not { App: PartyItem.Game } on || on.Id != _noGame) { _noGame = null; return; }
        if (Games() != HasIs.Ready) return;
        _noGame = null;
        if (MayGo) Bring(on);
    }

    /// <summary>To what the party has on. Out of a game of their own nobody is pulled, for it may not be saved.</summary>
    private void Bring(PartyItem on)
    {
        _window.PartyLog($"{on.App} works here now, so back to the party");
        if (_window.InGame) Tell(on.By, $"You can open {on.Title} now", "", new(on.App == PartyItem.Game ? "Join game" : "Watch", Go, () => MayGo));
        else Go();
    }

    /// <summary>Looks whether the party's film can be opened here by now.</summary>
    private async Task Regain(PartyItem on)
    {
        if (Host || _watch.With || _opens) return;
        if (on.App == PartyPlaces.Plex)
        {
            if (_notFound is not { } not) return;
            if (not.Item != on.Id) { _notFound = null; return; }
            if (!_window.HasPlex || _window.PlexId == not.Server) return;
            _notFound = null;
            Bring(on);
            return;
        }
        if (_asksSign || SignInSites.Of(on.App) is null || Environment.TickCount64 - _signAt < SignMs) return;
        _asksSign = true;
        try
        {
            var state = (await _window.WebSignIns())?.GetValueOrDefault(on.App)?.State;
            _signAt = Environment.TickCount64;
            if (state == SignInState.SignedOut) (_signedOut, _signed) = (on.Id, false);
            if (state != SignInState.SignedIn || _signedOut != on.Id || Party?.Now?.Item.Id != on.Id || _watch.With) return;
            if (!_signed) { _signed = true; return; } // Its page may still be on its way from the sign-in, so not at the first sight.
            _signedOut = null;
            Bring(on);
        }
        finally { _asksSign = false; }
    }

    /// <summary>Signed in from Party setup, and nothing is on that they would be brought to, so what is left to do shows again.</summary>
    private void Signed(List<PartyHas> now)
    {
        if (_signing is not { } app || now.Find(h => h.App == app)?.Is != HasIs.Ready) return;
        _signing = null;
        if (_window.Web.App?.Id != app || _window.InGame || Party?.Now?.Item.App == app) return;
        if (MayGo) Go(); else OpenSetup();
    }
}
