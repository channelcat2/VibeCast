using VibeCast.Core;

namespace VibeCast;

/// <summary>What a party needs of Plex: whether the host's server is there for somebody, and sharing it, always after a press of its owner.</summary>
public sealed partial class MainWindow
{
    /// <summary>A test copy with VIBECAST_SIGNIN=1 signs in to the stand-in with a code, as people do, instead of being there at once.</summary>
    private static readonly bool SignsIn = Environment.GetEnvironmentVariable("VIBECAST_SIGNIN") == "1" && Environment.GetEnvironmentVariable("VIBECAST_SERVER") is not null;

    /// <summary>Whoever is signed in on Plex here, of whom the host needs the name. Null when nobody is.</summary>
    internal async Task<string?> PlexNameAsync(CancellationToken ct)
    {
        if (Token is not { } token) return null;
        if (_named?.Token != token) _named = (token, (await _account.GetUserAsync(token, ct)).Username);
        return _named?.Name;
    }
    private (string Token, string? Name)? _named;

    /// <summary>The server in use is that of whoever is signed in, so they can share it. Null when it can't be found out.</summary>
    internal async Task<PlexResource?> OwnPlexAsync(CancellationToken ct = default)
    {
        if (Token is not { } token || PlexId is not { } id) return null;
        try { return (await _account.GetServersAsync(token, ct)).Find(s => s.Owned && s.ClientIdentifier == id); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return null; }
    }

    /// <summary>For the account that is signed in here. A test copy only gets it with the stand-in, so that it can never touch a real server.</summary>
    internal PlexSharing? Sharing()
    {
        if (Token is not { } token) return null;
#if DEBUG
        return Environment.GetEnvironmentVariable("VIBECAST_SERVER") is { } dev ? new(_http, Settings.ClientId, token, dev) : null;
#else
        return new(_http, Settings.ClientId, token);
#endif
    }

    /// <summary>How it stands with the host's Plex server here.</summary>
    internal async Task<PlexIs> PlexForParty(PartyNeed need, CancellationToken ct)
    {
        if (Token is null) return new(HasIs.SignIn);
        var name = await PlexNameAsync(ct);
        if (need.Key is null) return new(_connected ? HasIs.Ready : HasIs.Unknown, name);
        if (_connected && PlexId == need.Key) return new(HasIs.Ready, name);
        if ((await _account.GetServersAsync(Token!, ct)).Exists(s => s.ClientIdentifier == need.Key)) return new(HasIs.Switch, name);
        return Sharing() is { } s && PlexSharing.For(await s.InvitationsAsync(ct), need.Name) is { } call ? new(HasIs.Accept, name, call) : new(HasIs.Access, name);
    }

    /// <summary>Signs in to Plex from the page of a party, and comes back to it.</summary>
    internal void SignInForParty(Action then) => Open(new SignInScreen(_account, async t =>
    {
        Settings.ProtectedToken = Settings.Protect(t);
        Settings.Save();
        Connect();
        await Settle();
        if (!_closing) then();
    }));

    /// <summary>Uses that server from now on. The one before is back when the party is over.</summary>
    internal async Task<bool> UsePlexForParty(string server)
    {
        if (PlexId == server && _connected) return true;
        var before = Settings.PlexBefore ?? Settings.ServerId;
        // plex.tv may need a moment until a server that was just shared is in its list.
        for (var i = 0; i < 5 && !_closing; i++)
        {
            if (Token is not { } token) return false;
            if ((await _account.GetServersAsync(token)).Exists(s => s.ClientIdentifier == server)) { ChangePlex(server, before == server ? null : before); break; }
            await Task.Delay(1200);
        }
        await Settle();
        return PlexId == server && _connected;
    }

    // ---- What the owner of the server shares, see Connecting ----

    internal Connecting Connecting { get; private set; } = null!;
    internal bool Closing_ => _closing;
    internal bool PlexSignedIn => Token is not null;
    internal string? PlexToken => Token;
    internal async Task<List<PlexResource>> PlexServers() => Token is { } token ? await _account.GetServersAsync(token) : [];
    internal async Task<bool> SeesPlex(string server) => (await PlexServers()).Exists(s => s.ClientIdentifier == server);
    /// <summary>The home page is in front and nobody is doing anything, so a question may come up.</summary>
    internal bool AtRest => HomeInFront && PlexSettled && !InGame && !_whoPage.IsOpen && !_upkeep.Card.IsOpen && !_upkeep.List.IsOpen && _welcome is not { IsOpen: true } && Environment.TickCount64 - _lastInput > 1500;
    /// <summary>Plex is there, or it is clear that it won't be for now. Its first page closes all others, so none may open before that.</summary>
    private bool PlexSettled => _connected || _stack.LastOrDefault() is SignInScreen or MessageScreen { Asks: true };
    /// <summary>Another Plex server closes the pages of Plex, so only while nobody is at one that says something.</summary>
    internal bool MayChangePlex => Settings.PlexBefore is null && Shows && (_atHome || Page is MessageScreen);

    internal void SignInToShared(Action then) => Open(new SignInScreen(_account, async t =>
    {
        Settings.ProtectedToken = Settings.Protect(t);
        Settings.Save();
        Connect(); // To their own server, when they have one.
        await Settle();
        if (_closing) return;
        if (!_connected && !_atHome) GoHome();
        then();
    }));

    /// <summary>Uses that Plex server from now on. Says whether it is there.</summary>
    internal async Task<bool> UseShared(string server)
    {
        if (Settings.PlexBefore is not null) Settings.PlexBefore = server; // After the party.
        else ChangePlex(server, null);
        await Settle();
        return _connected;
    }

    /// <summary>The party is over, so their own server is back, unless a film of the other one is still on.</summary>
    internal void OwnPlexAgain()
    {
        if (Settings.PlexBefore is not { } own || _playback.Active) return;
        ChangePlex(own, null);
    }

    private void ChangePlex(string server, string? before)
    {
        (Settings.ServerId, Settings.ServerUri, Settings.ProtectedServerToken, Settings.PlexBefore) = (server, null, null, before);
        Settings.Save();
        Connect();
    }

    /// <summary>Waits until Plex is there, or until it is clear that it won't be.</summary>
    private async Task Settle()
    {
        var busy = _connecting;
        for (var i = 0; i < 100 && !_connected && !_closing && busy == _connecting && !(i > 5 && _stack.Count > 0 && _stack.Peek() is MessageScreen { Asks: true }); i++) await Task.Delay(100);
    }
}

/// <summary>How it stands with the host's Plex server for whoever is here.</summary>
/// <param name="Is">One of <see cref="HasIs"/>.</param>
/// <param name="Account">What they are called at Plex. Members of a home that somebody else manages have no such name.</param>
/// <param name="Invitation">The one that waits for them.</param>
internal sealed record PlexIs(string Is, string? Account = null, PlexInvitation? Invitation = null);
