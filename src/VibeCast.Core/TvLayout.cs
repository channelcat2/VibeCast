namespace VibeCast.Core;

/// <summary>Puts the scripts of a service's TV layout together. Here rather than in the app, so that the tests run exactly what the app runs.</summary>
public static class TvLayout
{
    /// <param name="read">Gives the text of a script by its name, such as "tv.js".</param>
    public static string Script(string id, Func<string, string> read)
    {
        string[] parts = id switch
        {
            "youtube" => ["common.js", "youtube.js", "watch.js"],
            "crunchyroll" => ["common.js", "tv.js", "shelves.js", "captions.js", "crunchyroll.js"],
            _ => ["common.js", "tv.js", "shelves.js", id + ".js"],
        };
        return $"(() => {{\n{string.Join("\n", parts.Select(read))}\n}})();";
    }
}
