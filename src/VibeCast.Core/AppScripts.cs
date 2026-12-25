namespace VibeCast.Core;

/// <summary>Puts the scripts of a streaming app together. Here rather than in the app, so that the tests run exactly what the app runs.</summary>
public static class AppScripts
{
    /// <summary>What the scripts report to the browser's console goes to VibeCast's log too. Addresses are left out, because they can say what was watched.</summary>
    private const string Tells = """
        const console = { ...window.console, warn(...all) {
          window.console.warn(...all);
          if (all[0] === 'VibeCast' && (window.__vibecastTold = (window.__vibecastTold || 0) + 1) <= 20) window.chrome?.webview?.postMessage({ vibecast: 'trouble', what: all.slice(1).map(String).join(' ').replace(/(https?:\/)?\/\S+/g, '(address)').slice(0, 300) });
        } };
        """;

    /// <summary>
    /// For a page that is only there for its film, small in the corner: nothing of the website is ever drawn, from the first moment of every page it loads.
    /// "only" in remote.js brings the film itself into sight. Nothing is answered or closed, such as a question about cookies.
    /// </summary>
    public const string OnlyFilm = """
        if (window === window.top) {
          const bare = new CSSStyleSheet();
          bare.replaceSync(`html, body { background: #0b0d10 !important } html * { visibility: hidden !important } ::backdrop { background: #0b0d10 !important }
            html .ytp-caption-window-container *, html .player-timedtext *, html .vibecast-captions * { visibility: visible !important }`);
          document.adoptedStyleSheets.push(bare);
        }
        """;

    /// <param name="read">Gives the text of a script by its name, such as "tv.js".</param>
    public static string Of(string id, Func<string, string> read)
    {
        string[] parts = id switch
        {
            "youtube" => ["surround.js", "common.js", "youtube.js", "watch.js"],
            "crunchyroll" => ["common.js", "looks.js", "tv.js", "shelves.js", "captions.js", "crunchyroll.js"],
            _ => ["common.js", "looks.js", "tv.js", "shelves.js", id + ".js"],
        };
        return $"(() => {{\n{Tells}\n{RatingIcon.Script}\n{string.Join("\n", parts.Select(read))}\n}})();";
    }
}
