namespace VibeCast.Core;

/// <summary>
/// Compares what the reader of controllers hears with what Windows itself says is held. On 2026-12-26 a setting of Windows kept every press from the
/// reader for a day, while Windows knew of all of them. When that happens again, for whatever reason, what Windows says counts instead, and the first
/// press that went unheard is made up for.
/// </summary>
public sealed class SecondEar
{
    /// <summary>The reader is usually first. It gets this long before a press counts as unheard.</summary>
    public const int PatienceMs = 150;
    private uint _was, _open;
    private long _since;

    /// <summary>The reader hears nothing, and what Windows says is used instead.</summary>
    public bool Deaf { get; private set; }

    /// <summary>What is held, a bit for each <see cref="PadButton"/>.</summary>
    /// <param name="own">What the reader says, of all controllers together.</param>
    /// <param name="windows">What Windows says.</param>
    /// <returns>What has to be added to what the reader says.</returns>
    public uint Next(uint own, uint windows, long now)
    {
        var down = windows & ~_was;
        _was = windows;
        // It hears something after all. It may call a button by another name, so any will do.
        if (own != 0) { (Deaf, _open) = (false, 0); return 0; }
        if (Deaf) return windows;
        if (down != 0 && _open == 0) (_open, _since) = (down, now);
        if (_open == 0 || now - _since < PatienceMs) return 0;
        var late = _open; // It may have been let go of already.
        (Deaf, _open) = (true, 0);
        return windows | late;
    }

    /// <summary>What is held now was meant for something else, such as a game that was in front.</summary>
    public void Skip(uint windows) => (_was, _open) = (windows, 0);
}
