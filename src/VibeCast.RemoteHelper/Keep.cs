using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VibeCast.RemoteHelper;

/// <summary>What the helper remembers across a restart of the PC. Only administrators can write there.</summary>
public interface IStore
{
    string? Read(string name);
    /// <summary>Null takes it away.</summary>
    void Write(string name, string? value);
    IEnumerable<string> Names { get; }
}

/// <summary>A remote that answered once, so that it is known by its address from then on.</summary>
/// <param name="Address">As Windows' Bluetooth messages have it.</param>
public sealed class KnownRemote
{
    public string Address = "", Label = "";
    public int First, Last;
}

/// <summary>The helper's settings and remotes.</summary>
public sealed class Keep
{
    private const string Remote = "Remote ", Woken = "Wake was off ";
    private readonly IStore _store;
    public Keep(IStore store) => _store = store;

    /// <summary>The Home button starts VibeCast, so the helper goes on listening while VibeCast is closed.</summary>
    public bool Starts { get => _store.Read("Home starts") == "1"; set => _store.Write("Home starts", value ? "1" : null); }
    /// <summary>The remotes may wake the PC.</summary>
    public bool Wakes { get => _store.Read("Wakes") == "1"; set => _store.Write("Wakes", value ? "1" : null); }

    /// <summary>The remote's address in 12 digits, as Windows has it in the names of its devices. Anything shorter could mean other devices.</summary>
    public static bool IsLabel(string s) => s.Length == 12 && s.All(Uri.IsHexDigit);

    public List<KnownRemote> Remotes => _store.Names.Where(n => n.StartsWith(Remote)).Select(n => Parse(n.Substring(Remote.Length), _store.Read(n))).OfType<KnownRemote>().ToList();

    private static KnownRemote? Parse(string address, string? value) => value?.Split(' ') is { Length: 3 } w && IsLabel(w[2]) && int.TryParse(w[0], NumberStyles.HexNumber, null, out var first) && int.TryParse(w[1], NumberStyles.HexNumber, null, out var last)
        ? new() { Address = address, First = first, Last = last, Label = w[2] } : null;

    public void Add(KnownRemote r) { if (IsLabel(r.Label)) _store.Write(Remote + r.Address, $"{r.First:X4} {r.Last:X4} {r.Label}"); }
    public void Forget(string label) { foreach (var r in Remotes.Where(r => r.Label == label)) _store.Write(Remote + r.Address, null); }

    /// <summary>Devices that could not wake the PC before.</summary>
    // Values in the registry may have backslashes in their names, so the device's name can be used as it is.
    public List<string> Changed => _store.Names.Where(n => n.StartsWith(Woken)).Select(n => n.Substring(Woken.Length)).ToList();
    public void AddChanged(string device) => _store.Write(Woken + device, "1");
    public void RemoveChanged(string device) => _store.Write(Woken + device, null);
}
