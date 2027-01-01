namespace VibeCast.Core;

/// <summary>
/// Finds out which remotes need the remote helper, because Windows throws their buttons away. Nobody can be asked about that, and Windows doesn't say so.
/// But a remote that is in use, while none of its arrows ever arrives by way of Windows, is one of them. Knows nothing of which button was pressed.
/// </summary>
/// <param name="kept">What is known about each remote, by its address. Kept in the settings.</param>
public sealed class RemoteSigns(Dictionary<string, int> kept)
{
    /// <summary>So many signs are enough. A remote that works sends an arrow or OK long before that.</summary>
    public const int Enough = 3;
    private const int Works = -1;
    private const long ApartMs = 60000;
    private readonly Dictionary<(string, RemoteSign), long> _last = [];

    /// <summary>An arrow or OK came by way of Windows, so this remote never needs the helper.</summary>
    /// <returns>Whether that is news.</returns>
    public bool Delivered(string remote)
    {
        if (kept.GetValueOrDefault(remote) == Works) return false;
        kept[remote] = Works;
        return true;
    }

    /// <summary>The remote is in use, as something else of it shows. The same kind counts once a minute.</summary>
    /// <returns>Whether that is news.</returns>
    public bool Seen(string remote, RemoteSign sign, long now)
    {
        if (_last.TryGetValue((remote, sign), out var at) && now - at < ApartMs) return false;
        _last[(remote, sign)] = now;
        return Raise(remote, kept.GetValueOrDefault(remote) + 1);
    }

    /// <summary>Somebody was asked to press every button, and no arrow came by way of Windows.</summary>
    /// <param name="heard">Something else of the remote did arrive, so they did press buttons.</param>
    public bool Tested(string remote, bool heard) => Raise(remote, heard ? Enough : Enough - 1);

    private bool Raise(string remote, int to)
    {
        var was = kept.GetValueOrDefault(remote);
        to = Math.Min(to, Enough);
        if (was == Works || to <= was) return false;
        kept[remote] = to;
        return true;
    }

    public bool Needs(string remote) => kept.GetValueOrDefault(remote) >= Enough;
    public void Forget(string remote) => kept.Remove(remote);
}

/// <summary>What shows that a remote is in use: a button that has another way to VibeCast, the microphone, or that it woke up.</summary>
public enum RemoteSign { Button, Voice, Woke }

/// <summary>What to ask about the remote helper.</summary>
public enum HelperQuestion { None, Install, Update }

public static class HelperQuestions
{
    /// <summary>Each is asked once: whether to install it, and for each newer version whether to replace the old one. Both make Windows ask for an administrator.</summary>
    /// <param name="running">The version of the helper that answered, if one did.</param>
    /// <param name="newest">The one that came with this VibeCast.</param>
    /// <param name="asked">The newest version somebody was asked about, or changed in the settings. 1 when one was there already, and 0 when there never was any.</param>
    /// <param name="needed">A remote here needs it.</param>
    /// <param name="alone">Home is to open VibeCast, or the remote to wake the PC.</param>
    public static HelperQuestion Next(bool installed, int? running, int newest, int asked, bool needed, bool alone) =>
        !installed ? asked == 0 && needed ? HelperQuestion.Install : HelperQuestion.None
        : running is { } v && v < newest && asked < newest && (v < 3 && needed || v < 4 && alone) ? HelperQuestion.Update // What the older ones lack, see RemoteHelper.Newest.
        : HelperQuestion.None;
}
