using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>A phone that scanned the code of a party: what it may do, and above all what it may not.</summary>
public partial class ServerPhoneTests : ServerTestsShared
{
    /// <summary>The browser of a phone.</summary>
    private sealed class Browser(string address) : IDisposable
    {
        private readonly HttpClient _http = new(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }) { BaseAddress = new($"https://{address}") };
        public string? Token { get; set; }

        public async Task<(HttpStatusCode Status, JsonElement Said)> Post(string what, object body)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Post, $"/phone/api/{what}") { Content = JsonContent.Create(body) };
            if (Token is not null) ask.Headers.Authorization = new("Bearer", Token);
            using var r = await _http.SendAsync(ask);
            var said = await r.Content.ReadAsStringAsync();
            return (r.StatusCode, said.Length > 0 ? JsonDocument.Parse(said).RootElement : default);
        }
        public async Task<HttpStatusCode> Status(string what, object body) => (await Post(what, body)).Status;
        public Task<HttpStatusCode> Do(string what, string? id = null, bool on = false, object? item = null, long at = 0) => Status("do", new { Do = what, Id = id, On = on, Item = item, At = at });

        public async Task<HttpStatusCode> Join(string code, string? name = null)
        {
            var (status, said) = await Post("join", new { Code = code, Name = name, Avatar = "alien", Colour = 1 });
            if (status == HttpStatusCode.OK) Token = said.GetProperty("token").GetString();
            return status;
        }

        public async Task<HttpResponseMessage> Get(string path)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, path);
            if (Token is not null) ask.Headers.Authorization = new("Bearer", Token);
            return await _http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead);
        }

        /// <summary>What its page hears, one line for each thing, until it is what is looked for.</summary>
        public async Task<JsonElement> Hear(Stream live, Func<JsonElement, bool> right)
        {
            _lines ??= new StreamReader(live);
            using var enough = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            while (await _lines.ReadLineAsync(enough.Token) is { } line)
                if (JsonDocument.Parse(line).RootElement is var said && right(said)) return said;
            throw new EndOfStreamException("The server ended the connection.");
        }
        private StreamReader? _lines;
        public void Dispose() => _http.Dispose();
    }

    private static object Video(string key = "aqz-KE-bpKQ", string app = "youtube") => new { Id = "", App = app, Key = key, Title = "A video", Picture = "https://example.com/spy.png", By = "somebody" };
    private static bool Is(JsonElement said, string kind) => said.GetProperty("kind").GetString() == kind;

    private async Task<(ServerClient Ann, string Id, ServerClient Ben, string BenId)> Party()
    {
        var ann = new ServerClient(_server.Address);
        await ann.Join("Living room", await _server.Setup());
        var id = (await ann.Add(new("Ann", "fox", 3))).Me!;
        var (ben, benId) = await Come(ann, "Ben", Level.Member);
        await ann.Party(new(PartyDo.Invite, benId));
        await ben.Party(new(PartyDo.Join, (await ben.State()).Calls!.Single().Party));
        return (ann, id, ben, benId);
    }

    [Fact]
    public async Task Ones_own_phone_acts_as_oneself_and_its_code_works_once()
    {
        var (ann, id, ben, benId) = await Party();
        using var a = ann; using var b = ben;
        var pass = await ann.Phone(false);
        Assert.Equal(pass.Code, (await ann.Phone(false)).Code); // The picture on the screen stays the same.
        Assert.Equal($"https://{_server.Address}/phone#{pass.Code}", pass.Link(_server.Address));

        using Browser mine = new(_server.Address), other = new(_server.Address);
        Assert.Equal(HttpStatusCode.OK, await mine.Join(pass.Code));
        Assert.Equal(HttpStatusCode.Forbidden, await other.Join(pass.Code));
        Assert.NotEqual(pass.Code, (await ann.Phone(false)).Code);
        Assert.Equal(id, Assert.Single((await ann.State()).Party!.Phones!).Of);

        // It is the host's, so it plays, sorts and sets the switches. A picture of its choice reaches nobody.
        Assert.Equal(HttpStatusCode.OK, await mine.Do(PartyDo.Play, item: Video()));
        var on = (await ann.State()).Party!.Now!;
        Assert.Equal((id, "https://i.ytimg.com/vi/aqz-KE-bpKQ/hq720.jpg"), (on.Item.By, on.Item.Picture));
        Assert.Equal(HttpStatusCode.OK, await mine.Do(PartyDo.Open, on: true));
        Assert.True((await ann.State()).Party!.Open);

        // The one of somebody else only does what they may.
        using var bens = new Browser(_server.Address);
        Assert.Equal(HttpStatusCode.OK, await bens.Join((await ben.Phone(false)).Code));
        Assert.Equal(HttpStatusCode.Forbidden, await bens.Do(PartyDo.Play, item: Video()));
        Assert.Equal(HttpStatusCode.Forbidden, await bens.Do(PartyDo.Open));

        // Nobody's phone gives the party away, or ends it.
        foreach (var what in new[] { PartyDo.End, PartyDo.Leave, PartyDo.Host, PartyDo.Invite, PartyDo.Remove, PartyDo.Stop, PartyDo.NoGuests }) Assert.Equal(HttpStatusCode.BadRequest, await mine.Do(what, benId));

        // Only its own owner or the host disconnects it.
        var phones = (await ann.State()).Party!.Phones!;
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.HangUp, phones.Single(p => p.Of == id).Id))));
        await ben.Party(new(PartyDo.HangUp, phones.Single(p => p.Of == benId).Id));
        Assert.Equal(HttpStatusCode.Unauthorized, await bens.Do(PartyDo.Add, item: Video()));

        // Whoever leaves takes their phone along.
        Assert.Equal(HttpStatusCode.OK, await bens.Join((await ben.Phone(false)).Code));
        await ben.Party(new(PartyDo.Leave));
        Assert.Equal(HttpStatusCode.Unauthorized, await bens.Do(PartyDo.Add, item: Video()));
    }

    [Fact]
    public async Task Guests_come_with_a_name_and_may_what_the_host_allows()
    {
        var (ann, id, ben, _) = await Party();
        using var a = ann; using var b = ben;
        await ann.Say(new(null, "Before anybody came"));
        await Task.Delay(20); // The clock of the server moves on.
        var code = (await ann.Phone(true)).Code;
        using Browser cy = new(_server.Address), second = new(_server.Address);
        Assert.Equal(HttpStatusCode.BadRequest, await cy.Join(code));
        Assert.Equal(HttpStatusCode.OK, await cy.Join(code, "Cy"));
        Assert.Equal(HttpStatusCode.OK, await second.Join(code, "ann")); // Nobody passes for somebody else.
        var state = await ben.State();
        Assert.Equal(["Cy", "ann 2"], state.Party!.Phones!.Select(p => p.Name));
        Assert.Equal((2, 2), (state.Party.Members.Count, state.People.Count));

        using var stream = await cy.Get("/phone/api/live");
        await using var live = await stream.Content.ReadAsStreamAsync();
        Assert.Empty((await cy.Hear(live, m => Is(m, "messages"))).GetProperty("messages").EnumerateArray());
        var seen = await cy.Hear(live, m => Is(m, "state"));
        Assert.True(seen.GetProperty("guest").GetBoolean());
        var may = seen.GetProperty("may");
        Assert.Equal((true, false, false, false), (may.GetProperty("add").GetBoolean(), may.GetProperty("put").GetBoolean(), may.GetProperty("sort").GetBoolean(), may.GetProperty("rules").GetBoolean()));

        Assert.Equal(HttpStatusCode.OK, await cy.Do(PartyDo.Add, item: Video()));
        var item = Assert.Single((await ann.State()).Party!.Queue);
        Assert.Equal(state.Party.Phones![0].Id, item.By);
        Assert.Equal(HttpStatusCode.Forbidden, await second.Do(PartyDo.Drop, item.Id));
        Assert.Equal(HttpStatusCode.Forbidden, await cy.Do(PartyDo.Play, item.Id));
        Assert.Equal(HttpStatusCode.Forbidden, await cy.Do(PartyDo.Adds));
        foreach (var (key, app) in new[] { ("https://example.com", "browser"), ("80100172", "netflix"), ("https://example.com/x", "youtube"), ("a game", PartyItem.Game) }) Assert.Equal(HttpStatusCode.BadRequest, await cy.Do(PartyDo.Add, item: Video(key, app)));
        // What a VibeCast says when its film is over is no way around the host.
        await ann.Party(new(PartyDo.Play, Item: new("", "youtube", "R6MlUcmOul8", "Another", null, "")));
        var plays = (await ann.State()).Party!.Now!.Item.Id;
        Assert.Equal(HttpStatusCode.Forbidden, await cy.Do(PartyDo.Next, plays, on: true));
        Assert.Equal(plays, (await ann.State()).Party!.Now!.Item.Id);
        await ann.Party(new(PartyDo.Switches, On: true));
        await cy.Hear(live, m => Is(m, "state") && m.GetProperty("may").GetProperty("put").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, await cy.Do(PartyDo.Play, item.Id));
        await ann.Party(new(PartyDo.Adds, On: false));
        Assert.Equal(HttpStatusCode.Forbidden, await cy.Do(PartyDo.Add, item: Video("YE7VzlLtp-4")));

        // Messages and reactions go both ways.
        Assert.Equal(HttpStatusCode.OK, await cy.Status("say", new { Text = "Hello" }));
        Assert.Contains(await ann.Messages(null), m => m.Text == "Hello" && m.From == item.By);
        await ann.Say(new(null, "Hi Cy"));
        await cy.Hear(live, m => Is(m, "message") && m.GetProperty("message") is var said && said.GetProperty("text").GetString() == "Hi Cy" && said.GetProperty("from").GetString() == id);
        Assert.Equal(HttpStatusCode.OK, await second.Status("react", new { Text = Reaction.Gun }));
        await cy.Hear(live, m => Is(m, Reaction.Kind) && m.GetProperty("what").GetString() == Reaction.Gun);
        Assert.Equal(HttpStatusCode.BadRequest, await cy.Status("react", new { Text = "<b>" }));
        // One for a single person says so to everybody, and something to do to somebody needs somebody.
        Assert.Equal(HttpStatusCode.OK, await second.Status("react", new { Text = Reaction.All[0], To = id }));
        await cy.Hear(live, m => Is(m, Reaction.Kind) && m.GetProperty("what").GetString() == Reaction.All[0] && m.GetProperty("to").GetString() == id);
        foreach (var what in new[] { Pokes.Slap, "\U0001F345" })
        {
            Assert.Equal(HttpStatusCode.OK, await second.Status("react", new { Text = what, To = id }));
            await cy.Hear(live, m => Is(m, Poke.Kind) && m.GetProperty("to").GetString() == id && m.GetProperty("id").GetString() == (what == Pokes.Slap ? what : Pokes.Tomato));
        }
        Assert.Equal(HttpStatusCode.BadRequest, await second.Status("react", new { Text = Pokes.Slap }));
        Assert.Equal(HttpStatusCode.BadRequest, await second.Status("react", new { Text = Pokes.Slap, To = "nobody" }));

        // Its laser pointer shines on the screens, as that of whoever holds the phone, until it goes out.
        using (var wait = new CancellationTokenSource(60_000))
        using (var screen = new LiveSocket(await ann.Open(wait.Token)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, await cy.Status("laser", new { x = 7, y = 0.5, on = true }));
            foreach (var on in new[] { true, false })
            {
                Assert.Equal(HttpStatusCode.OK, await cy.Status("laser", new { x = 0.25, y = 0.5, on }));
                Live? m;
                do m = await screen.Receive(wait.Token); while (m is not null && m.Kind != Laser.Kind);
                Assert.Equal(new Laser(item.By!, 0.25, 0.5, on), Laser.Read(m!.Data!.Value));
            }
        }

        // Neither many messages nor coming in again and again get far.
        var many = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++) many.Add(await second.Status("say", new { Text = $"Hey {i}" }));
        Assert.Contains(HttpStatusCode.TooManyRequests, many);
        many.Clear();
        for (var i = 0; i < 14; i++) { using var more = new Browser(_server.Address); many.Add(await more.Join(code, "Cy")); }
        Assert.Contains(HttpStatusCode.Forbidden, many);

        // Whoever connects again has what was written since they joined, and a member's phone has all of it.
        using (var again = new Browser(_server.Address) { Token = second.Token })
        {
            using var r = await again.Get("/phone/api/live");
            var had = (await again.Hear(await r.Content.ReadAsStreamAsync(), m => Is(m, "messages"))).GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()).ToList();
            Assert.Contains("Hi Cy", had);
            Assert.DoesNotContain("Before anybody came", had);
        }
        using (var bens = new Browser(_server.Address))
        {
            await bens.Join((await ben.Phone(false)).Code);
            using var r = await bens.Get("/phone/api/live");
            Assert.Contains((await bens.Hear(await r.Content.ReadAsStreamAsync(), m => Is(m, "messages"))).GetProperty("messages").EnumerateArray(), m => m.GetProperty("text").GetString() == "Before anybody came");
        }

        // The host is done with guests: they are out, and so is their code. One's own phone stays.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.NoGuests))));
        using var mine = new Browser(_server.Address);
        await mine.Join((await ann.Phone(false)).Code);
        await ann.Party(new(PartyDo.NoGuests));
        await cy.Hear(live, m => Is(m, "bye"));
        Assert.Equal(HttpStatusCode.Unauthorized, await cy.Status("say", new { Text = "Still here" }));
        Assert.Equal(HttpStatusCode.Forbidden, await cy.Join(code, "Cy"));
        Assert.Equal(HttpStatusCode.OK, await mine.Status("say", new { Text = "Quiet now" }));
        Assert.NotEqual(code, (await ann.Phone(true)).Code);
    }

    [Fact]
    public async Task The_host_mutes_a_guest_and_somebody_with_their_phone()
    {
        var (ann, id, ben, benId) = await Party();
        using var a = ann; using var b = ben;
        using Browser guest = new(_server.Address), bens = new(_server.Address);
        Assert.Equal(HttpStatusCode.OK, await guest.Join((await ann.Phone(true)).Code, "Cleo"));
        Assert.Equal(HttpStatusCode.OK, await bens.Join((await ben.Phone(false)).Code));
        using var live = await (await guest.Get("/phone/api/live")).Content.ReadAsStreamAsync();
        var cleo = (await guest.Hear(live, s => Is(s, "state"))).GetProperty("me").GetString()!;

        foreach (var who in new[] { cleo, benId }) await ann.Party(new(PartyDo.Mute, who, On: true));
        Assert.Equal([cleo, benId], (await guest.Hear(live, s => Is(s, "state") && s.GetProperty("muted").GetArrayLength() == 2)).GetProperty("muted").EnumerateArray().Select(m => m.GetString()));
        foreach (var phone in new[] { guest, bens })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await phone.Status("say", new { Text = "Hello" }));
            Assert.Equal(HttpStatusCode.Forbidden, await phone.Status("react", new { Text = Reaction.All[0] }));
            Assert.Equal(HttpStatusCode.Forbidden, await phone.Status("laser", new { x = 0.5, y = 0.5, on = true }));
            Assert.Equal(HttpStatusCode.BadRequest, await phone.Do(PartyDo.Mute, id, true));
        }
        Assert.Empty(await ann.Messages(null));

        foreach (var who in new[] { cleo, benId }) await ann.Party(new(PartyDo.Mute, who));
        foreach (var phone in new[] { guest, bens }) Assert.Equal(HttpStatusCode.OK, await phone.Status("say", new { Text = "Hello" }));
        Assert.Equal([cleo, benId], (await ann.Messages(null)).Select(m => m.From));
    }

    [Fact]
    public async Task Ones_own_phone_hears_nothing_from_those_one_blocked()
    {
        var (ann, id, ben, _) = await Party();
        using var a = ann; using var b = ben;
        using var phone = new Browser(_server.Address);
        Assert.Equal(HttpStatusCode.OK, await phone.Join((await ben.Phone(false)).Code));
        using var live = await (await phone.Get("/phone/api/live")).Content.ReadAsStreamAsync();
        await phone.Hear(live, s => Is(s, "state"));
        await ben.Block(id, true);
        await ann.Say(new(null, "One"));
        await ben.Block(id, false);
        await ann.Say(new(null, "Two"));
        Assert.Equal("Two", (await phone.Hear(live, s => Is(s, "message"))).GetProperty("message").GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_phone_gets_into_nothing_but_its_party()
    {
        var (ann, id, ben, _) = await Party();
        using var a = ann; using var b = ben;
        using var phone = new Browser(_server.Address);
        using (var page = await phone.Get("/phone"))
        {
            Assert.Equal("text/html", page.Content.Headers.ContentType!.MediaType);
            Assert.StartsWith("default-src 'none'", page.Headers.GetValues("Content-Security-Policy").Single());
        }
        foreach (var path in new[] { "/phone/file/../server.json", "/phone/file/%2e%2e/server.json", "/phone/file/nothing.js" }) using (var r = await phone.Get(path)) Assert.NotEqual(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await phone.Status("look", new { Code = new string('a', 100_000) }));
        foreach (var what in new[] { "do", "react", "laser", "say", "find" }) Assert.Equal(HttpStatusCode.Unauthorized, await phone.Status(what, new { Do = PartyDo.Add, Text = "x" }));

        var guests = (await ann.Phone(true)).Code;
        await phone.Join(guests, "Cy");
        foreach (var path in new[] { "/v1/state", "/v1/messages", "/v1/people" }) using (var r = await phone.Get(path)) Assert.NotEqual(HttpStatusCode.OK, r.StatusCode);
        using (var client = new ServerClient(_server.Address, ann.Pin, phone.Token!)) Assert.Equal(HttpStatusCode.Unauthorized, await Refused(client.State()));

        // It outlives a start of the server, as the party does, and ends with the party.
        var kept = Path.Combine(_server.Data, "parties.json");
        string Kept() { try { return File.ReadAllText(kept); } catch (IOException) { return ""; } } // Not there yet, or being written just now.
        for (var end = DateTime.UtcNow.AddMinutes(2); !Kept().Contains("\"Cy\""); await Task.Delay(50)) Assert.True(DateTime.UtcNow < end, "The party was never written down.");
        await _server.Stop();
        await _server.Start();
        Assert.Equal(HttpStatusCode.OK, await phone.Status("say", new { Text = "Back again" }));
        await ann.Party(new(PartyDo.End));
        Assert.Equal(HttpStatusCode.Unauthorized, await phone.Status("say", new { Text = "Hello?" }));
        Assert.Equal(HttpStatusCode.Forbidden, await phone.Join(guests, "Cy"));

        // Whoever tries codes is soon not listened to any more, not even with a right one.
        for (var i = 0; i < 20; i++) Assert.Equal(HttpStatusCode.Forbidden, await phone.Join(new string('a', 24), "Cy"));
        Assert.Equal(HttpStatusCode.Forbidden, await phone.Join((await ann.Phone(true)).Code, "Cy"));
    }
}
