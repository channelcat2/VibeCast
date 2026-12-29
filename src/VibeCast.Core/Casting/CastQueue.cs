using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>What the phone wants to be played, one after the other. The phone keeps the list, and sends all of it whenever it changes.</summary>
public sealed partial class CastQueue
{
    private const int Most = 5000;
    private string[] _ids = [];

    public string? Current { get; private set; }
    /// <summary>Where the current one is in the list, or -1.</summary>
    public int Index { get; private set; } = -1;
    public string List { get; private set; } = "";
    public string Params { get; private set; } = "";
    public string Token { get; private set; } = "";
    public int Count => _ids.Length;

    public string? Next => Index >= 0 && Index + 1 < _ids.Length ? _ids[Index + 1] : null;
    public string? Previous => Index > 0 ? _ids[Index - 1] : null;

    /// <summary>A new list, and what to play of it. False when there is nothing to play.</summary>
    public bool Set(LoungeMessage m)
    {
        Take(m);
        Token = Plain(m.Text("ctt"));
        var at = (int)(m.Number("currentIndex") ?? -1);
        var id = m.Text("videoId");
        if (!Id().IsMatch(id)) id = at >= 0 && at < _ids.Length ? _ids[at] : _ids.FirstOrDefault() ?? "";
        if (id == "") { Clear(); return false; }
        if (_ids.Length == 0) _ids = [id];
        Current = id;
        // The same song can be in it twice.
        Index = at >= 0 && at < _ids.Length && _ids[at] == id ? at : Array.IndexOf(_ids, id);
        return true;
    }

    /// <summary>Something was added, removed or moved. False when what plays is not in it any more, and has to stop.</summary>
    public bool Update(LoungeMessage m)
    {
        Take(m);
        if (_ids.Length == 0) { Clear(); return false; }
        if (Current is null) return true;
        Index = Index >= 0 && Index < _ids.Length && _ids[Index] == Current ? Index : Array.IndexOf(_ids, Current);
        return Index >= 0;
    }

    public string? Go(int way)
    {
        if ((way > 0 ? Next : Previous) is not { } id) return null;
        Index += way > 0 ? 1 : -1;
        Token = "";
        return Current = id;
    }

    /// <summary>Somebody at the screen, or YouTube itself, went on to this one.</summary>
    public void Saw(string id)
    {
        if (id == Current) return;
        Current = id;
        Token = "";
        Index = Next == id ? Index + 1 : Previous == id ? Index - 1 : Array.IndexOf(_ids, id);
    }

    public void Clear() { (_ids, Current, Index) = ([], null, -1); List = Params = Token = ""; }

    private void Take(LoungeMessage m)
    {
        List = Plain(m.Text("listId"));
        Params = Plain(m.Text("params"));
        _ids = [.. m.Text("videoIds").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(i => Id().IsMatch(i)).Take(Most)];
    }

    /// <summary>These only go back to where they came from.</summary>
    private static string Plain(string text) => text.Length <= 2000 ? text : "";

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{11}\z")] internal static partial Regex Id();
}
