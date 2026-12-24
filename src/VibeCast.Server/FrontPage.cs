namespace VibeCast.Server;

/// <summary>What a browser shows at the address of the server, such as from the list of apps of a NAS: that it runs, and what to do next. It tells nothing that only its people may know.</summary>
internal static class FrontPage
{
    public static IResult Show(HttpContext c, bool owned)
    {
        var h = c.Response.Headers;
        (h.ContentSecurityPolicy, h.XContentTypeOptions, h["Referrer-Policy"], h.CacheControl) = ("default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'", "nosniff", "no-referrer", "no-store");
        var next = owned
            ? "<p>To connect a VibeCast, open <b>Settings &gt; VibeCast &gt; Server &gt; Connect to a server</b> there. Anyone already connected can create a code under <b>Invite people</b>.</p>"
            : $"""
              <p>It doesn't have an owner yet. To become its owner:</p>
              <ol>
                <li>In VibeCast, open <b>Settings &gt; VibeCast &gt; Server &gt; Connect to a server</b>.</li>
                <li>Enter the setup code. It's in the server's log, and in the file <b>{Door.SetupFile}</b> in its data folder.</li>
              </ol>
              """;
        return Results.Content($$"""
            <!doctype html>
            <html lang="en">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>VibeCast server</title>
            <style>
              body { margin: 0; min-height: 100vh; display: grid; place-items: center; background: #0e1013; color: #e9ecf1; font: 18px/1.6 system-ui, sans-serif }
              main { max-width: 34em; padding: 2em }
              h1 { font-size: 1.7em; line-height: 1.2; margin: 0 0 .6em }
              p, li { color: #b4bac6 } b { color: #e9ecf1 } li { margin: .4em 0 }
            </style></head>
            <body><main><h1>The VibeCast server is running</h1>{{next}}</main></body>
            </html>
            """, "text/html; charset=utf-8");
    }
}
