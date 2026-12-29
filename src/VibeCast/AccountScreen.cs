using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Signs in to the server with an account of Google, Discord or Apple: with the phone, which scans a code, or in the browser of this PC. The account never
/// passes through VibeCast itself, only the proof that the service gives for this one server and this one try, see <see cref="Logins"/>.
/// </summary>
internal sealed class AccountScreen : Screen
{
    public const string Kept = "The server only remembers which account it was. It doesn't get your name, email or picture.";
    private const string Scan = "Scan with your phone";
    private const double Size = 440;
    private readonly ServerLink _link;
    private readonly LoginService _service;
    private readonly Action _done, _back;
    private readonly CancellationTokenSource _stop = new();
    private readonly Border _code = new() { Width = Size, Height = Size, CornerRadius = new CornerRadius(22), Background = Theming.PanelHigh, Margin = new Thickness(0, 0, 50, 0) };
    private readonly TextBlock _title = Ui.Label(Scan, 32, bold: true), _say;
    private readonly ChipRow _do = new() { Active = true, HoverFocus = true, Margin = new Thickness(0, 30, 0, 0) };
    private CancellationTokenSource? _browser;
    private bool _over, _asking;

    /// <param name="done">They are signed in.</param>
    /// <param name="back">Leaves the page.</param>
    public AccountScreen(ServerLink link, LoginService service, Action done, Action back)
    {
        (_link, _service, _done) = (link, service, done);
        _say = Ui.Label("", 25, Theming.Dim, maxWidth: 640);
        _back = back;
        Ways();
        var words = Ui.Stack(_title, _say.Margin(0, 10, 0, 0), _do);
        words.VerticalAlignment = VerticalAlignment.Center;
        var both = new StackPanel { Orientation = Orientation.Horizontal, Children = { _code, words } };
        var all = Ui.Stack(Ui.Label($"Sign in with {service.Name}", 46, bold: true).Margin(0, 0, 0, 34), both, Ui.Label(Kept, 22, Theming.Dim, maxWidth: 1100).Margin(0, 34, 0, 0));
        (all.HorizontalAlignment, all.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(all);
        Wait("Getting the code…");
    }

    private void Wait(string what)
    {
        var words = Ui.Label(what, 22, Theming.Dim, maxWidth: Size - 60);
        (words.HorizontalAlignment, words.VerticalAlignment, words.TextAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextAlignment.Center);
        _code.Child = words;
    }

    /// <summary>What there is to do while no phone has signed in.</summary>
    private void Ways()
    {
        _do.Clear();
        _do.Add("Use the browser on this PC", Browse, 26).Icon(MenuIcons.Screen);
        _do.Add("Cancel", _back, 26).Icon(MenuIcons.Previous);
    }

    /// <summary>Asks for the number on the phone that has signed in, for anybody who sees this screen can scan its code. 0 for none of them, or when nobody chooses.</summary>
    private async Task<int> Choose(List<int> numbers, DateTime until)
    {
        var (choice, since) = (new TaskCompletionSource<int>(), Environment.TickCount64);
        // Whoever was about to press something else hasn't chosen anything.
        void Take(int n) { if (Environment.TickCount64 - since > 700) choice.TrySetResult(n); }
        (_code.Visibility, _title.Text) = (Visibility.Collapsed, "Choose the number on your phone");
        _say.Text = _how = "Your phone shows one of these. If it doesn't, someone else may have scanned your code, so choose None of these.";
        _do.Clear();
        foreach (var n in numbers) _do.Add($"{n}", () => Take(n), 34);
        _do.Add("None of these", () => Take(0), 34);
#if DEBUG
        (Offers, _choosing) = (numbers, _do);
#endif
        await Task.WhenAny(choice.Task, Task.Delay(until > DateTime.UtcNow ? until - DateTime.UtcNow : TimeSpan.Zero, _stop.Token));
        return choice.Task.IsCompleted ? choice.Task.Result : 0;
    }

    public override void OnShown() { if (!_asking) Phone(); }

    private const string There = "Sign in there. Your phone then shows a number to choose here.";
    private string _how = There;

    /// <summary>Shows a code until a phone has signed in with it. One that got too old is replaced.</summary>
    private async void Phone()
    {
        _asking = true;
        while (!_over)
        {
            var (start, wrong) = await Begin(true);
            if (_over) return;
            if (start is null || _link.Client is not { Pin: { } pin } c)
            {
                Wait(wrong ?? "The server isn't responding.");
                if (!await Later(8000)) return;
                continue;
            }
            var until = DateTime.UtcNow.AddSeconds(start.Seconds - 5);
            var link = Logins.Address(_service, Logins.Bound(pin, start.Challenge, true), Logins.StatePhone(start.Id, start.Address ?? c.Address), true);
            _code.Child = PartyPhones.Draw(link, Size);
            _say.Text = _how = (start.Address is null ? "Your phone has to be on the same network. At the end its browser shows a security warning, where you choose to continue to the site.\n\n" : "") + There;
#if DEBUG
            (PhoneLink, Offers) = (link, null);
#endif
            while (DateTime.UtcNow < until)
            {
                if (!await Later(2000)) return;
                if (_browser is not null) continue; // One way at a time.
                string? why;
                try
                {
                    var numbers = (await c.WaitLogin(start.Id, _stop.Token)).Numbers;
                    if (_over) return;
                    if (numbers.Count == 0) continue;
                    var chosen = await Choose(numbers, until);
                    if (_over) return;
                    (var well, why) = await Finish(start.Id, null, chosen);
                    if (_over) return;
                    if (well) { Well(); return; }
                    if (chosen == 0) why = null; // They said so themselves.
                    (_code.Visibility, _title.Text) = (Visibility.Visible, Scan);
                    Wait("Getting a new code…");
                    Ways();
                }
                catch (ServerRefused e) { why = e.Message; }
                catch (Exception e) when (ServerLink.IsNetwork(e) || e is OperationCanceledException) { if (_over) return; continue; } // It may be back in a moment.
                _say.Text = _how = why ?? "";
                if (why is not null && !await Later(8000)) return;
                break;
            }
        }
    }

    private async Task<bool> Later(int ms) { try { await Task.Delay(ms, _stop.Token); return !_over; } catch (OperationCanceledException) { return false; } }
    private void Well() { if (_over) return; _over = true; _done(); }

    private async Task<(LoginStart? Start, string? Wrong)> Begin(bool phone)
    {
        try { return (_link.Client is { } c ? await c.BeginLogin(_service.Id, phone, _stop.Token) : null, null); }
        catch (ServerRefused e) { return (null, e.Message); }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { return (null, null); }
    }

    /// <summary>Hands in the proof, or the number for that of a phone. The server may have somebody else here after that, so it counts as chosen by hand.</summary>
    private async Task<(bool Well, string? Why)> Finish(string id, string? proof, int? number = null)
    {
        var wrong = await _link.Ask(c => c.FinishLogin(id, proof, number), true);
        return (wrong is null, wrong);
    }

    // ---- In the browser of this PC ----

    private async void Browse()
    {
        if (_over || _browser is not null) return;
        var stop = _browser = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        stop.CancelAfter(Logins.Lasts);
        _say.Text = "Opening your browser…";
        var listener = new TcpListener(IPAddress.Loopback, 0);
        string? why = null;
        try
        {
            var (start, wrong) = await Begin(false);
            if (_over) return;
            if (start is null || _link.Client is not { Pin: { } pin }) { why = wrong ?? "The server isn't responding."; return; }
            listener.Start();
            var (port, signs) = (((IPEndPoint)listener.LocalEndpoint).Port, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)));
            await Open(Logins.Address(_service, Logins.Bound(pin, start.Challenge, false), Logins.StateHere(port, signs), false));
            _say.Text = "Continue in your browser. You can still use your phone instead.";
            _browser = null; // The phone counts too meanwhile.
            while (!_over)
            {
                using var from = await listener.AcceptTcpClientAsync(stop.Token);
                if (await Read(from, port, signs, stop.Token) is not { } proof) continue;
                _browser = stop;
                if (proof == "") { why = "You aren't signed in. Try again."; await Answer(from, "You aren’t signed in", "Go back to VibeCast to try again."); return; }
                (var well, why) = await Finish(start.Id, proof);
                await Answer(from, well ? "You’re signed in" : "That didn’t work", well ? "You can close this page and go back to VibeCast." : why ?? "");
                if (well) Well();
                return;
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or IOException or System.ComponentModel.Win32Exception) { if (e is not OperationCanceledException) why = "The browser couldn't be opened. Use your phone instead."; }
        finally
        {
            listener.Stop();
            _browser = null;
            stop.Dispose();
            if (!_over) _say.Text = why ?? _how;
        }
    }

    /// <summary>What the page of VibeCast's site brings: the proof, "" when they did not sign in, and null for anything else that asks at this port.</summary>
    private static async Task<string?> Read(TcpClient from, int port, string signs, CancellationToken stop)
    {
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
            wait.CancelAfter(5000); // Browsers open connections that they never use.
            var (all, buffer) = (new StringBuilder(), new byte[4096]);
            while (!all.ToString().Contains("\r\n\r\n"))
            {
                var got = await from.GetStream().ReadAsync(buffer, wait.Token);
                if (got == 0 || all.Length > 32_000) return null;
                all.Append(Encoding.Latin1.GetString(buffer, 0, got));
            }
            var lines = all.ToString().Split("\r\n");
            // Another website could make its own name lead to this PC.
            if (lines[0].Split(' ') is not ["GET", var target, _] || !lines.Any(l => l.Equals($"Host: 127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)) || target.Split('?', 2) is not ["/", var query]) return null;
            var said = query.Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.First()[1]));
            return ServerCode.Same(said.GetValueOrDefault("state"), signs) ? said.GetValueOrDefault("proof") ?? "" : null;
        }
        catch (Exception e) when (e is IOException or SocketException or UriFormatException || e is OperationCanceledException && !stop.IsCancellationRequested) { return null; }
    }

    private static async Task Answer(TcpClient to, string title, string text)
    {
        var page = Encoding.UTF8.GetBytes($$"""
            <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>VibeCast</title>
            <style>html{color-scheme:dark}body{margin:0;min-height:100vh;display:grid;place-content:center;text-align:center;background:#0E1013;color:#fff;font:20px "Segoe UI",sans-serif}p{color:#aab}</style>
            <h1>{{WebUtility.HtmlEncode(title)}}</h1><p>{{WebUtility.HtmlEncode(text)}}</p><script>history.replaceState(null,'','/')</script></html>
            """);
        try
        {
            using var wait = new CancellationTokenSource(3000);
            await to.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {page.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n"), wait.Token);
            await to.GetStream().WriteAsync(page, wait.Token);
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException) { }
    }

    private static async Task Open(string address)
    {
#if DEBUG
        if (Logins.StandIn is not null) { _ = Walk(address); return; } // A test copy opens no browser in front of anybody.
#endif
        await Task.Run(() => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose());
    }

#if DEBUG
    /// <summary>What the code on the page leads to.</summary>
    internal static string? PhoneLink { get; private set; }
    /// <summary>The numbers that can be chosen, and the one that the phone got.</summary>
    private static List<int>? Offers { get; set; }
    private static int _given;
    private static ChipRow? _choosing;
    /// <summary>Puts the focus on the number that the phone shows, as whoever holds both would.</summary>
    internal static async Task Point()
    {
        for (var began = Environment.TickCount64; Offers is null; await Task.Delay(50)) if (Environment.TickCount64 - began > 30_000) throw new TimeoutException("No numbers came.");
        _choosing!.Focus(Offers.IndexOf(_given));
        await Task.Delay(800); // As long as nothing counts yet.
    }

    /// <summary>Does what a browser would with the stand-in for the services, and with the page of the site after it.</summary>
    /// <param name="phone">As a phone, which brings the proof to the server.</param>
    internal static async Task Walk(string address, bool phone = false)
    {
        using var http = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false, ServerCertificateCustomValidationCallback = (_, _, _, _) => true });
        using var sent = await http.GetAsync(address);
        var to = sent.Headers.Location?.OriginalString ?? throw new InvalidOperationException("The stand-in said " + await sent.Content.ReadAsStringAsync());
        var got = to[(to.IndexOfAny(['?', '#']) + 1)..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
        var (state, proof) = (Uri.UnescapeDataString(got["state"]).Split('.', 2), got.GetValueOrDefault("id_token") ?? got.GetValueOrDefault("code"));
        if (!phone) { (await http.GetAsync($"http://127.0.0.1:{state[0]}/?state={state[1]}&{(proof is null ? "error=1" : "proof=" + proof)}")).Dispose(); return; }
        using var body = new System.Net.Http.StringContent(System.Text.Json.JsonSerializer.Serialize(new { id = state[0], proof = Uri.UnescapeDataString(proof!) }), Encoding.UTF8, "application/json");
        var said = await (await http.PostAsync($"https://{state[1]}/phone/api/login", body)).EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        _given = System.Text.Json.JsonDocument.Parse(said).RootElement.GetProperty("number").GetInt32();
    }
#endif

    public override bool OnNav(Nav key) => _do.OnNav(key) || key is not (Nav.Back or Nav.Menu);
    public override void Close() { _over = true; _stop.Cancel(); }
}
