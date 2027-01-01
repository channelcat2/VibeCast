using System.Net;

namespace VibeCast.Core;

/// <summary>Gives somebody of a VibeCast server their share of the owner's Plex server, or takes it back. A share that was there before is neither changed nor removed.</summary>
public static class PlexGiving
{
    /// <param name="making">Says that it is about to be given. False when it is no longer wanted.</param>
    /// <returns>How it went, for the server.</returns>
    public static async Task<ConnectDone> Do(PlexSharing plex, ConnectJob job, string serverName, Func<Task<bool>> making, CancellationToken ct = default)
    {
        var (server, account) = (job.Key!, job.Account!);
        bool Is(string name, string email) => string.Equals(name, account, StringComparison.OrdinalIgnoreCase) || string.Equals(email, account, StringComparison.OrdinalIgnoreCase);
        var begun = false;
        try
        {
            var share = (await plex.PeopleAsync(server, ct).ConfigureAwait(false)).Find(p => Is(p.Name, p.Email));
            var sent = share is null ? (await plex.SentAsync(serverName, ct).ConfigureAwait(false)).Find(s => Is(s.To, s.Email)) : null;
            if (!job.Give)
            {
                if (!job.Ours) return new(ConnectDone.Done);
                if (share is not null) await plex.RemoveAsync(server, share, ct).ConfigureAwait(false);
                else if (sent is not null) await plex.CancelAsync(sent, ct).ConfigureAwait(false);
                return new(ConnectDone.Done);
            }
            if ((share is not null || sent is not null) && !job.Ours) return new(ConnectDone.Before);
            if (share is not null)
            {
                if (share.All || !share.Libraries.SetEquals(job.Libraries!)) await plex.ChangeAsync(server, share, job.Libraries!, ct).ConfigureAwait(false);
                return new(ConnectDone.Done);
            }
            if (sent is not null) return new(ConnectDone.Done);
            if (!await making().ConfigureAwait(false)) return new(ConnectDone.Failed) { Nothing = true };
            begun = true;
            await plex.ShareAsync(server, account, job.Libraries!, ct).ConfigureAwait(false);
            return new(ConnectDone.Done);
        }
        catch (HttpRequestException e)
        {
            // With an answer, Plex has certainly not shared it. Without one it may have.
            return new(ConnectDone.Failed) { Why = e.StatusCode == HttpStatusCode.NotFound && job.Give ? $"Plex doesn't know the account {account}." : PlexSharing.Why(e.StatusCode), Nothing = !job.Ours && (!begun || e.StatusCode is >= (HttpStatusCode)400 and < (HttpStatusCode)500) };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(ConnectDone.Failed) { Why = PlexSharing.Why(null), Nothing = !job.Ours && !begun }; }
    }
}
