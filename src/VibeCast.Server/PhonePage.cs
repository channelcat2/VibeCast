using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The page that a phone gets with the code of a party. It is the only thing here that a browser is meant to open. What it can ask for is all below
/// /phone, with a token that is good for one party and for nothing else on the server.
/// </summary>
internal static class PhonePage
{
    public sealed record Come(string? Code, string? Name = null, string? Avatar = null, int Colour = 0);
    public sealed record Said(string? Text, string? To = null);

    public sealed record Signed(string? Id, string? Proof);

    public const int MostBody = 8 << 10;
    private const int MostWrong = 20;
    private static readonly TimeSpan Closed = TimeSpan.FromMinutes(15), Beat = TimeSpan.FromSeconds(12);

    /// <summary>Everything that is served, by its address. Nothing is ever looked up on the disk.</summary>
    private static readonly FrozenDictionary<string, (byte[] Bytes, string Type)> Files = Load();

    internal static bool Has(string name) => Files.ContainsKey(name);
    private static FrozenDictionary<string, (byte[], string)> Load()
    {
        var (all, from) = (new Dictionary<string, (byte[], string)>(), typeof(PhonePage).Assembly);
        foreach (var name in from.GetManifestResourceNames().Where(n => n.StartsWith("phone/", StringComparison.Ordinal)))
        {
            using var s = from.GetManifestResourceStream(name)!;
            var bytes = new byte[s.Length];
            s.ReadExactly(bytes);
            all[name[6..]] = (bytes, Path.GetExtension(name) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8", ".webp" => "image/webp", ".png" => "image/png", ".webmanifest" => "application/manifest+json", _ => "application/octet-stream" });
        }
        return all.ToFrozenDictionary();
    }

    public static void Map(WebApplication app, Parties parties, Hub hub, Store store, LoginDesk logins)
    {
        var (wrong, json) = (new ConcurrentDictionary<IPAddress, (int Times, DateTime Until)>(), ServerClient.Json);
        IResult No(int status, string why) => Results.Json(new Refusal(why), statusCode: status);
        Phone? From(HttpContext c) => c.Request.Headers.Authorization.ToString() is ['B', 'e', 'a', 'r', 'e', 'r', ' ', .. { Length: 64 } token] ? parties.PhoneOf(token) : null;
        const string out_ = "This phone is no longer connected. Scan the code on the screen again.";

        var page = app.MapGroup(PhonePass.Path);
        page.AddEndpointFilter(async (at, next) =>
        {
            var h = at.HttpContext.Response.Headers;
            h.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' https://i.ytimg.com; connect-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            (h.XContentTypeOptions, h["Referrer-Policy"], h.CacheControl) = ("nosniff", "no-referrer", "no-store");
            return await next(at);
        });

        page.MapGet("", () => Results.Bytes(Files["index.html"].Bytes, Files["index.html"].Type));
        page.MapGet("/file/{**name}", (HttpContext c, string name) =>
        {
            if (!Files.TryGetValue(name, out var f)) return Results.NotFound();
            if (name.EndsWith(".webp", StringComparison.Ordinal)) c.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Bytes(f.Bytes, f.Type);
        });

        // ---- Coming in ----

        // A code is too long to be tried out. This only keeps somebody from keeping the server busy with it.
        T? Try<T>(HttpContext c, Func<T?> what) where T : struct
        {
            var from = c.Connection.RemoteIpAddress ?? IPAddress.None;
            if (wrong.TryGetValue(from, out var w) && w.Times >= MostWrong && w.Until > DateTime.UtcNow) return null;
            if (what() is { } good) return good;
            if (wrong.Count > 10_000) wrong.Clear();
            wrong.AddOrUpdate(from, (1, DateTime.UtcNow + Closed), (_, was) => (was.Until < DateTime.UtcNow ? 1 : was.Times + 1, DateTime.UtcNow + Closed));
            return null;
        }
        const string invalid = "This code is no longer valid. Scan the one on the screen.";
        Store.PersonRow? Known(string id) => store.People.Find(p => p.Id == id);

        page.MapPost("/api/look", (HttpContext c, Come come) =>
            Try(c, () => come.Code is { Length: > 0 and <= 64 } code ? parties.Lead(code) : null) is not { } to ? No(403, invalid)
            : Results.Json(new { already = From(c) is { } here && parties.Already(here, come.Code!), guest = to.Of is null, name = to.Of is { } me ? Known(me)?.Name : null, host = Known(to.Host)?.Name }));
        page.MapPost("/api/join", (HttpContext c, Come come) =>
        {
            if (come.Code is not { Length: > 0 and <= 64 } code || Try(c, () => parties.Lead(code)) is not { } to) return No(403, invalid);
            Profile? who = null;
            if (to.Of is null)
            {
                if (ServerText.Clean(come.Name, ServerText.NameLength) is not { } name) return No(400, "Enter your name.");
                var avatar = come.Avatar is { } a && Files.ContainsKey($"avatars/{a}.webp") ? a : "fox";
                who = new(name, avatar, Math.Clamp(come.Colour, 0, 31)) { Avatar = avatar };
            }
            if (parties.Enter(code, who, Known) is var (token, why) && token is null) return No(403, why!);
            if (From(c) is { } before) parties.Leave(before); // It comes as somebody else now.
            hub.Tell();
            return Results.Json(new { token });
        });

        // ---- Signing in for a VibeCast, see Logins. The page of the service leads here, with what it says after the #. ----

        page.MapGet("/login", () => Results.Bytes(Files["login.html"].Bytes, Files["login.html"].Type));
        page.MapPost("/api/login", async (HttpContext c, Signed signed) =>
        {
            if (signed is not { Id.Length: 32, Proof: { } proof }) return No(400, "That request isn't valid.");
            return await logins.Prove(null, signed.Id, proof, c.RequestAborted) is { } not ? No(not.Status, not.Why) : Results.Json(new { number = logins.NumberOf(signed.Id, proof) });
        });

        // ---- What is going on, as it happens: one line for each thing ----

        page.MapGet("/api/live", async (HttpContext c) =>
        {
            if (From(c) is not { } phone) { c.Response.StatusCode = 401; await c.Response.WriteAsJsonAsync(new Refusal(out_)); return; }
            c.Response.ContentType = "application/x-ndjson; charset=utf-8";
            c.Response.Headers["X-Accel-Buffering"] = "no";
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted, app.Lifetime.ApplicationStopping);
            var line = parties.Listen(phone);
            async Task Send(object what)
            {
                using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                slow.CancelAfter(10_000);
                await JsonSerializer.SerializeAsync(c.Response.Body, what, json, slow.Token);
                await c.Response.Body.WriteAsync("\n"u8.ToArray(), slow.Token);
                await c.Response.Body.FlushAsync(slow.Token);
            }
            try
            {
                await Send(new { kind = "messages", messages = parties.Read(Parties.Self(phone), null).Where(m => m.Time >= phone.Since && !store.Blocks(Parties.Self(phone), m.From)).TakeLast(60) });
                hub.Tell(); // The others see that it is there, and it gets how things are.
                while (true)
                {
                    using var beat = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    beat.CancelAfter(Beat);
                    try { if (!await line.Reader.WaitToReadAsync(beat.Token)) break; }
                    catch (OperationCanceledException) when (!stop.IsCancellationRequested) { await Send(new { kind = "beat", clock = Parties.Clock }); continue; }
                    while (line.Reader.TryRead(out var what)) await Send(what);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or IOException) { }
            finally { if (parties.Unlisten(phone, line)) hub.Tell(); }
        });

        // ---- What it does ----

        page.MapPost("/api/do", (HttpContext c, PartyAsk ask) =>
        {
            if (From(c) is not { } phone) return No(401, out_);
            if (!phone.Does.Take(Environment.TickCount64)) return No(429, "That was too quick. Try again in a moment.");
            if (parties.DoOn(phone, ask) is { } not) return No(not.Status, not.Why);
            hub.Tell();
            return Results.Json(new { });
        });
        page.MapPost("/api/react", (HttpContext c, Said what) =>
        {
            if (From(c) is not { } phone) return No(401, out_);
            var act = what is { Text: { } said, To: not null } ? Pokes.Of(said) ?? Pokes.With(said) : null;
            if (what.Text is not { } emoji || act is null && !Reaction.Is(emoji)) return No(400, "That reaction isn't there.");
            if (!phone.Reactions.Take(Environment.TickCount64)) return Results.Json(new { }); // Nobody misses one of very many.
            var me = Parties.Self(phone);
            if (parties.Muted(me)) return No(403, Parties.MutedYou);
            var to = what.To is { Length: <= 60 } one && parties.Reaches(me, one) ? one : null;
            if (act is not null)
            {
                if (to is null) return No(400, "They're no longer in the party.");
                if (!(act.Thrown ? phone.Throws : phone.Pokes).Take(Environment.TickCount64)) return Results.Json(new { });
                hub.Party(me, new Live(Poke.Kind) { Data = JsonSerializer.SerializeToElement(new Poke(me, to, act.Id), json) });
                parties.ToPhones(me, new { kind = Poke.Kind, from = me, to, act.Id, act.Emoji, act.Did });
                return Results.Json(new { });
            }
            hub.Party(me, new Live(Reaction.Kind) { Data = JsonSerializer.SerializeToElement(new Reaction(me, emoji, to), json) });
            parties.ToPhones(me, new { kind = Reaction.Kind, from = me, what = emoji, to });
            return Results.Json(new { });
        });
        // Where it shines: { x, y, on }, from 0 to 1 across the picture. Again and again while a finger holds it, and once with "on": false.
        page.MapPost("/api/laser", (HttpContext c, Laser laser) =>
        {
            if (From(c) is not { } phone) return No(401, out_);
            if (laser is not { X: >= -0.5 and <= 1.5, Y: >= -0.5 and <= 1.5 }) return No(400, "That is beside the picture.");
            var me = Parties.Self(phone);
            if (laser.On && parties.Muted(me)) return No(403, Parties.MutedYou);
            if (laser.On ? !phone.Lasers.Take(Environment.TickCount64) : !phone.Shines) return Results.Json(new { });
            phone.Shines = laser.On;
            hub.Party(me, new Live(Laser.Kind) { Data = JsonSerializer.SerializeToElement(laser with { From = me }, json) });
            return Results.Json(new { });
        });
        page.MapPost("/api/say", (HttpContext c, Said what) =>
        {
            if (From(c) is not { } phone) return No(401, out_);
            if (!phone.Says.Take(Environment.TickCount64)) return No(429, "That was too quick. Try again in a moment.");
            var me = Parties.Self(phone);
            if (parties.Muted(me)) return No(403, Parties.MutedYou);
            if (parties.Say(me, new(null, what.Text ?? ""), _ => false) is not { } said) return No(400, "That message can't be sent.");
            hub.Party(me, new Live("message") { Data = JsonSerializer.SerializeToElement(said.Message, json) });
            parties.ToPhones(me, new { kind = "message", message = said.Message });
            return Results.Json(new { });
        });
        // All phones together, so that YouTube doesn't take the server for a machine.
        var finds = new Patience(20, 1000);
        page.MapPost("/api/find", async (HttpContext c, Said what) =>
        {
            if (From(c) is not { } phone) return No(401, out_);
            if (ServerText.Clean(what.Text, 300) is not { } words) return Results.Json(new { videos = Array.Empty<object>() });
            if (!phone.Finds.Take(Environment.TickCount64) || !finds.Take(Environment.TickCount64)) return No(429, "That was too quick. Try again in a moment.");
            try { return Results.Json(new { videos = await PhoneFind.Look(words, c.RequestAborted) }); }
            catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !c.RequestAborted.IsCancellationRequested) { return No(502, "YouTube isn't responding. Try again in a moment."); }
        });
        page.MapPost("/api/leave", (HttpContext c) =>
        {
            if (From(c) is not { } phone) return Results.Json(new { });
            parties.Leave(phone);
            hub.Tell();
            return Results.Json(new { });
        });
    }
}

/// <summary>Finds videos for a phone: by words, or the one that a link leads to. YouTube is asked as its own page asks, so there is no key.</summary>
internal static partial class PhoneFind
{
    public sealed record Video(string Key, string Title, string Detail, string Picture, double Length);

    public static string Picture(string key) => $"https://i.ytimg.com/vi/{key}/hq720.jpg";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 100_000 };

    /// <summary>The id in a link as people share it, or null when it is none.</summary>
    public static string? Key(string text) => Link().Match(text) is { Success: true } m ? m.Groups["id"].Value : null;

    public static async Task<List<Video>> Look(string words, CancellationToken ct)
    {
        if (Key(words) is not { } key) return [.. (await VideoSearch.SearchAsync(words, ct)).Select(v => new Video(v.Id, v.Title, v.Detail, Picture(v.Id), v.Length))];
        // Only the id goes into the address, so a phone can't send the server elsewhere.
        using var r = await Http.GetAsync($"https://www.youtube.com/oembed?format=json&url=https://www.youtube.com/watch?v%3D{key}", ct);
        if (r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return [];
        r.EnsureSuccessStatusCode();
        using var about = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        string Text(string name) => about.RootElement.TryGetProperty(name, out var t) ? t.GetString() ?? "" : "";
        return Text("title") is { Length: > 0 } title ? [new(key, title, Text("author_name"), Picture(key), 0)] : [];
    }

    [GeneratedRegex(@"(?:youtu\.be/|youtube(?:-nocookie)?\.com/(?:shorts/|live/|embed/|watch\?(?:[^\s#]*&)?v=))(?<id>[\w-]{11})(?![\w-])", RegexOptions.IgnoreCase)] private static partial Regex Link();
}
