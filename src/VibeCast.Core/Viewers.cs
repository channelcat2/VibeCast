using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VibeCast.Core;

/// <summary>A setting that everybody who uses this VibeCast has for themselves. All others count for the PC, such as its screen and sound.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PersonalAttribute : Attribute;

/// <summary>
/// Somebody who uses this VibeCast: a profile. There are none until a second one is added. The first is then whoever was here before, and keeps
/// everything where it is, so nothing has to move.
/// </summary>
public sealed class Viewer
{
    /// <summary>The first one, whose sign-ins the others can share.</summary>
    public const string First = "main";

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The character, as the server knows it too.</summary>
    public string Avatar { get; set; } = "";
    public int Colour { get; set; }
    /// <summary>The apps in which they have a sign-in of their own. "plex" is one of them. In all others they use the one of the first profile.</summary>
    public List<string> Own { get; set; } = [];
    /// <summary>Who they are on the VibeCast server, and which server that is.</summary>
    public string? Person { get; set; }
    public string? PersonOn { get; set; }
    /// <summary>Their name or look was changed here, and the server has yet to hear of it.</summary>
    public bool Edited { get; set; }
    /// <summary>Their personal settings while somebody else watches. Those of whoever watches are in the settings themselves.</summary>
    public JsonObject? Kept { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public bool IsFirst => Id == First;

    public static string NewId() => Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4));

    /// <summary>The browser profile an app runs in for them, or null for the one that was always there.</summary>
    public string? Browser(string app) => IsFirst || !Own.Contains(app) ? null : "viewer-" + Id;
}

/// <summary>Takes personal settings out of the settings and puts those of somebody else in.</summary>
public static class Personal
{
    private static IEnumerable<PropertyInfo> Of(Type t) => t.GetProperties().Where(p => p.GetCustomAttribute<PersonalAttribute>() is not null);

    public static JsonObject Take(object settings)
    {
        var all = new JsonObject();
        foreach (var p in Of(settings.GetType())) all[p.Name] = JsonSerializer.SerializeToNode(p.GetValue(settings), p.PropertyType);
        return all;
    }

    /// <summary>
    /// In a file the first profile always has the places the settings had before there were profiles, whoever watches. A VibeCast from before then still
    /// finds that person's sign-ins there, and not somebody else's. This changes who has them in what was written or read.
    /// </summary>
    /// <param name="from">Has them now, and gets them as what is kept.</param>
    public static void Turn<T>(JsonObject whole, string from, string to)
    {
        if (from == to || Viewer(from) is not { } was || Viewer(to) is not { } now) return;
        var (mine, theirs) = (new JsonObject(), now[nameof(VibeCast.Core.Viewer.Kept)] as JsonObject);
        foreach (var p in Of(typeof(T)))
        {
            if (whole.TryGetPropertyValue(p.Name, out var value)) mine[p.Name] = value?.DeepClone();
            whole.Remove(p.Name);
            if (theirs?.TryGetPropertyValue(p.Name, out var other) == true) whole[p.Name] = other?.DeepClone();
        }
        (was[nameof(VibeCast.Core.Viewer.Kept)], now[nameof(VibeCast.Core.Viewer.Kept)]) = (mine, null);

        JsonObject? Viewer(string id) => (whole["Viewers"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(v => (string?)v["Id"] == id);
    }

    /// <summary>What is not in there, such as a setting that came with a newer version, starts as it does for somebody new.</summary>
    public static void Put<T>(T settings, JsonObject? kept) where T : class, new()
    {
        var fresh = new T();
        // All are read before the first is changed, so that nobody ends up with half of another one's.
        var all = Of(typeof(T)).Select(p => (Property: p, Value: Read(p))).ToList();
        foreach (var (p, value) in all) p.SetValue(settings, value);

        object? Read(PropertyInfo p)
        {
            if (kept is null || !kept.TryGetPropertyValue(p.Name, out var node)) return p.GetValue(fresh);
            var may = Nullable.GetUnderlyingType(p.PropertyType) is not null || new NullabilityInfoContext().Create(p).WriteState == NullabilityState.Nullable;
            if (node is null) return may ? null : p.GetValue(fresh);
            try { return node.Deserialize(p.PropertyType) ?? p.GetValue(fresh); }
            catch (JsonException) { return p.GetValue(fresh); }
        }
    }
}

/// <summary>What has to happen so that the VibeCast server knows who watches here.</summary>
public enum PersonStep { /// <summary>It is right.</summary>
    None, /// <summary>Whoever the server has here now is this profile.</summary>
    Bind, /// <summary>The server has somebody else here, and is told who it is.</summary>
    Use, /// <summary>Nobody on the server is this profile yet, and somebody else is still there.</summary>
    Nobody, /// <summary>Nobody on the server is this profile yet. They are added.</summary>
    Add }

public static class Persons
{
    /// <param name="server">Tells servers apart.</param>
    /// <param name="chosen">The person was just chosen or added by hand, so it is them.</param>
    public static PersonStep Next(Viewer now, IEnumerable<Viewer> all, ServerState state, string server, bool chosen)
    {
        if (chosen && state.Me is not null) return now.Person == state.Me && now.PersonOn == server ? PersonStep.None : PersonStep.Bind;
        if (now.PersonOn == server && now.Person is { } person)
        {
            if (state.Me == person) return PersonStep.None;
            if (state.Mine?.Contains(person) ?? state.People.Any(p => p.Id == person)) return PersonStep.Use;
            return state.Me is null ? PersonStep.None : PersonStep.Nobody; // Somebody took them off the server, so they are not added again.
        }
        if (state.Me is { } me)
            return now.IsFirst && all.All(v => v == now || v.Person != me || v.PersonOn != server) ? PersonStep.Bind : PersonStep.Nobody;
        return !now.IsFirst && state.May?.AddPerson != false ? PersonStep.Add : PersonStep.None;
    }
}
