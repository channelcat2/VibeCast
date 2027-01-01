// Starts the real app, unseen, and goes through it as somebody on the sofa does. Every other test looks at a part; this is the only one that would
// notice that the parts do not work together.
//
//   Journeys                                 all of them
//   Journeys films apps                      those whose name contains one of these words
//   Journeys profile films                   one, and what kept the page busy meanwhile
//   ... exe=<path to VibeCast.exe>           another build. It has to know the steps of Dev.cs, so a Debug one
//   ... server=<VibeCast.Server.dll>         another server, such as one of an older version. exe= and this together show whether old and new go with each other
//   ... beside=3                             how many at once, normally 8, and 4 with VIBECAST_BUSY=1, for a PC that other work keeps full (tools/turn.ps1)
//   ... again                                up to two that failed run once more, alone, as in tools/again.ps1
//   ... keep=<folder>                        where the data folders go, with dev.txt, input.log and pictures. Normally a new one in TEMP, which stays when something failed
//
// Everything runs on a Windows desktop that is never shown (src/VibeCast/TestCopy.cs), against a stand-in for Plex and stand-ins for all websites. No service is ever asked.
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using VibeCast.Tests;

var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "VibeCast.slnx"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("Journeys has to stay in the repository.");
string? Given(string name) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];
var exe = Given("exe") ?? Path.Combine(root, @"src\VibeCast\bin\Debug\net10.0-windows10.0.19041.0\win-x64\VibeCast.exe");
if (!File.Exists(exe)) { Console.Error.WriteLine($"There is no {exe}. Build src/VibeCast in Debug first."); return 2; }
var words = args.Where(a => !a.Contains('=') && a is not ("profile" or "again")).ToArray();
var chosen = Journey.All.Where(j => words.Length == 0 || words.Any(w => j.Name.Contains(w))).ToList();
if (chosen.Count == 0) { Console.Error.WriteLine($"No journey is called that. There are: {string.Join(", ", Journey.All.Select(j => j.Name))}"); return 2; }
var folder = Given("keep") ?? Path.Combine(Path.GetTempPath(), $"vibecast-journeys-{Environment.ProcessId}");
Directory.CreateDirectory(folder);

var media = new Media(root);
using var plex = new FakePlex(movies: 60, media: media.Film, image: media.Picture) { Coming = true };
using var sdr = new FakePlex(movies: 60, media: media.Sdr, image: media.Picture) { Sdr = true };
using var pictures = new FakePlex(movies: 60, media: media.Film, image: media.Picture) { Pictures = Path.Combine(root, @"tests\VibeCast.Tests\Pages\pictures.mks") };
using var logins = new StandInLogins();
await using var sites = new Sites(Path.Combine(root, @"tests\VibeCast.Tests\Pages"));
await sites.Start();
// Whoever uses the PC goes first. What is started here gets the same.
var busy = Environment.GetEnvironmentVariable("VIBECAST_BUSY") is { Length: > 0 };
using (var self = Process.GetCurrentProcess()) self.PriorityClass = busy ? ProcessPriorityClass.Normal : ProcessPriorityClass.BelowNormal;

var clock = Stopwatch.StartNew();
var results = new List<(Journey Journey, double Seconds, List<string> Wrong, List<(int Ms, string What)> Stalls)>();
// A copy with its browser needs some 700 MB. When Windows has little left to promise, other programs of whoever uses the PC would be the ones to fail.
var left = (Memory.Left() >> 20) / 2000;
using (var turns = new SemaphoreSlim((int)Math.Clamp(Math.Min(long.Parse(Given("beside") ?? (busy ? "4" : "8")), left), 1, 8)))
    // The longest first, so that none of them is left over at the end.
    await Task.WhenAll(chosen.OrderByDescending(j => j.About).Select(async j =>
    {
        await turns.WaitAsync();
        try
        {
            var watch = Stopwatch.StartNew();
            var (wrong, stalls) = await Go(j);
            lock (results) results.Add((j, watch.Elapsed.TotalSeconds, wrong, stalls));
            Console.WriteLine($"{(wrong.Count == 0 ? "  ok  " : "FAILED")} {j.Name}, {watch.Elapsed.TotalSeconds:0} s");
            foreach (var w in wrong) Console.WriteLine("         " + w.ReplaceLineEndings("\n         "));
        }
        finally { turns.Release(); }
    }));

var bad = results.Where(r => r.Wrong.Count > 0).ToList();
if (args.Contains("again") && bad.Count is (1 or 2))
    foreach (var b in bad)
    {
        var data = Path.Combine(folder, b.Journey.Name.Replace(' ', '-'));
        try { Directory.Move(data, data + "-first"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // A browser may still have a file of it.
        var (wrong, stalls) = await Go(b.Journey);
        results.Remove(b);
        results.Add((b.Journey, b.Seconds, wrong, stalls));
        Console.WriteLine(wrong.Count == 0 ? $"PASSED ONLY ON THE SECOND TRY, make it steady: {b.Journey.Name}" : $"FAILED AGAIN {b.Journey.Name}\n         {string.Join("\n         ", wrong)}");
    }
var failed = results.Count(r => r.Wrong.Count > 0);
Console.WriteLine("\nWhat kept the page busy for longest, in ms. It cannot answer a press meanwhile:");
foreach (var s in results.SelectMany(r => r.Stalls.Select(s => (s.Ms, s.What, r.Journey.Name))).GroupBy(s => s.What).Select(g => (Most: g.MaxBy(s => s.Ms), Times: g.Count())).OrderByDescending(g => g.Most.Ms).Take(12))
    Console.WriteLine($"{s.Most.Ms,6}  {s.Times,3} times  {s.Most.What}, {s.Most.Name}");
Console.WriteLine($"\n{results.Count - failed} of {results.Count} journeys went well, in {clock.Elapsed.TotalSeconds:0} s.{(failed > 0 ? $" Look at {folder}" : "")}");
var second = Directory.Exists(folder) ? Directory.GetDirectories(folder, "*-first") : [];
if (failed == 0 && second.Length > 0) Console.WriteLine($"What the first try left behind is in {string.Join(", ", second)}");
else if (failed == 0 && Given("keep") is null) try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // A browser may still be closing its files.
return failed > 0 ? 1 : 0;

async Task<(List<string>, List<(int, string)>)> Go(Journey j)
{
    var data = Folder(j.Name);
    if (j.Guest is null)
    {
        using var phones = j.Phone is null ? null : new Phones(data);
        // The phone belongs to somebody else, who does not wait for the app. The app ends once the phone has written that it is done.
        var phone = phones is null ? Task.CompletedTask : Task.Run(() => phones.Run(j.Phone!));
        var (wrong, stalls, trip) = await Copy(j, data, j.Steps, phones is null ? [] : new() { ["VIBECAST_CAST"] = $"{phones.Lounge.Api},{phones.Port}" });
        try { await phone.WaitAsync(TimeSpan.FromSeconds(1)); } catch (Exception e) { wrong.Insert(0, "The phone: " + e.Message); }
        try { j.Check?.Invoke(trip); } catch (Exception e) { wrong.Add(e.Message); }
        return (wrong, stalls);
    }
    using var server = await Server.Start(Folder(j.Name + " server"), j.Logins ? logins.Address : null, Given("server"));
    string[] For(string[] steps) => [.. steps.Select(s => s.Replace("HOST", data.Replace('\\', '/')).Replace("CODE", server.Code.Replace('\\', '/')))];
    var guest = Folder(j.Name + " guest");
    var link = new Dictionary<string, string> { ["VIBECAST_LINK"] = server.Address };
    if (j.Logins) link["VIBECAST_LOGIN_STANDIN"] = logins.Address;
    using var shared = j.Shares ? new FakePlex(movies: 60, media: media.Film, image: media.Picture) { MachineId = "machine1", ApprovedCode = j.Own ? 0 : 2, PinToken = FakePlex.Guest } : null;
    if (shared is not null) (link["VIBECAST_SERVER"], link["VIBECAST_SERVER_ID"], link["VIBECAST_WRITE"]) = (shared.Url, "machine1", "1");
    using var own = j.Own ? new FakePlex(movies: 60, media: media.Film, image: media.Picture) { MachineId = "machine-2" } : null;
    if (own is not null) shared!.Own = own.Url;
    using var visitor = j.Phone is null ? null : new Phones(guest); // It casts to the guest.
    var casts = visitor is null ? Task.CompletedTask : Task.Run(() => visitor.Run(j.Phone!));
    var asGuest = new Dictionary<string, string>(link) { ["VIBECAST_BROWSER"] = sites.Guest };
    if (shared is not null) asGuest["VIBECAST_SIGNIN"] = "1";
    if (visitor is not null) asGuest["VIBECAST_CAST"] = $"{visitor.Lounge.Api},{visitor.Port}";
    using var done = new CancellationTokenSource(); // Once the second has ended, nothing more comes of it.
    async Task<(List<string> Wrong, List<(int, string)> Stalls, Trip Trip)> First()
    {
        var all = await Copy(j, data, For(j.Steps), link);
        foreach (var later in j.Later)
        {
            var sign = Path.Combine(guest, later[0]);
            while (!File.Exists(sign) && !done.IsCancellationRequested) await Task.Delay(100);
            if (!File.Exists(sign)) { all.Wrong.Add($"The second copy ended without {later[0]}."); break; }
            var (wrong, stalls, trip) = await Copy(j, data, For(later[1..]), link, again: true);
            all = ([.. all.Wrong, .. wrong], [.. all.Stalls, .. stalls], trip);
        }
        return all;
    }
    async Task<(List<string> Wrong, List<(int, string)> Stalls, Trip Trip)> Second() { try { return await Copy(j, guest, For(j.Guest), asGuest); } finally { done.Cancel(); } }
    var both = await Task.WhenAll(First(), Second());
    string? said = null;
    try { await casts.WaitAsync(TimeSpan.FromSeconds(1)); } catch (Exception e) { said = "The phone: " + e.Message; }
    var all = both[0].Wrong.Select(w => "host: " + w).Concat(both[1].Wrong.Select(w => "guest: " + w)).ToList();
    if (shared?.GuestHas == true) all.Add("It ended, and the share at Plex is still there.");
    if (said is not null) all.Insert(0, said);
    if (all.Count == 0) try { j.Both?.Invoke(both[0].Trip, both[1].Trip); } catch (Exception e) { all.Add(e.Message); }
    return (all, [.. both[0].Stalls, .. both[1].Stalls]);
}

string Folder(string name)
{
    var data = Path.Combine(folder, name.Replace(' ', '-'));
    if (Directory.Exists(data)) Directory.Delete(data, true);
    Directory.CreateDirectory(data);
    return data;
}

async Task<(List<string> Wrong, List<(int, string)> Stalls, Trip Trip)> Copy(Journey j, string data, string[] steps, Dictionary<string, string> more, bool again = false)
{
    // As somebody who has used it for a while: no card about news, no look for updates, no sounds.
    var settings = new Dictionary<string, object?> { ["Sounds"] = false, ["AutoUpdate"] = false, ["LastVersion"] = "999.0.0" };
    foreach (var (k, v) in j.Settings) settings[k] = v;
    if (!again)
    {
        File.WriteAllText(Path.Combine(data, "settings.json"), JsonSerializer.Serialize(settings));
        j.Prepare?.Invoke(data);
    }
    var start = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
    foreach (var (k, v) in new Dictionary<string, string>
    {
        ["VIBECAST_WINDOW"] = "1280x720", ["VIBECAST_DATA"] = data, ["VIBECAST_SCRIPT"] = string.Join(';', steps), ["VIBECAST_SERVER"] = j.Sdr ? sdr.Url : j.Pictures ? pictures.Url : plex.Url, ["VIBECAST_SILENT"] = "1",
        ["DOTNET_DISABLE_GUI_ERRORS"] = "1", // A box about a missing .NET would open in front of whoever uses the PC.
        ["VIBECAST_BROWSER"] = sites.Browser, ["VIBECAST_NOW"] = "2026-06-20T16:30",
        // What the app itself asks goes to a proxy that is not there. Only this PC is reached without one.
        ["HTTP_PROXY"] = "http://127.0.0.1:9", ["HTTPS_PROXY"] = "http://127.0.0.1:9", ["NO_PROXY"] = "127.0.0.1,localhost",
    }.Concat(j.More).Concat(more)) start.Environment[k] = v.Replace("DATA", data);
    foreach (var no in new[] { "VIBECAST_DESKTOP", "VIBECAST_HDR", "VIBECAST_WRITE", "VIBECAST_LINK", "VIBECAST_LOGIN_STANDIN", "VIBECAST_SIGNIN", "VIBECAST_SERVER_ID" }) if (!j.More.ContainsKey(no) && !more.ContainsKey(no)) start.Environment.Remove(no);

    var wrong = new List<string>();
    using var app = Process.Start(start)!;
    var said = Task.WhenAll(app.StandardOutput.ReadToEndAsync(), app.StandardError.ReadToEndAsync());
    var watching = args.Contains("profile") ? Profile.Watch(data) : null;
    using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90)); // Only matters when it hangs.
    try { await app.WaitForExitAsync(end.Token); }
    catch (OperationCanceledException) { app.Kill(true); wrong.Add("It never came to its end, and was stopped after a minute and a half."); }
    if (watching is not null) Console.WriteLine(await watching);

    var dev = Read(data, "dev.txt");
    if (wrong.Count == 0 && app.ExitCode != 0) wrong.Add($"It ended with code {app.ExitCode}. {string.Join("", await said).Trim()}");
    if (!dev.StartsWith("desktop: its own, unseen")) wrong.Add("It did not run on the desktop that nobody sees: " + dev.Split('\n')[0]);
    wrong.AddRange(dev.Split('\n').Where(l => l.Contains("EXPECTED") || Regex.IsMatch(l, @"^[\w.]+Exception\b") && !l.Contains("EXPECTED")).Select(l => l.Trim()));
    if (File.Exists(Path.Combine(data, "crash.txt"))) wrong.Add("It crashed: " + string.Join('\n', Read(data, "crash.txt").Split('\n').Take(8)));
    // What the app notices about itself counts as well.
    var input = Read(data, "input.log");
    foreach (var sign in new[] { "stopped with an error", "can't be read", "HEARD ONLY BY WINDOWS" }) wrong.AddRange(input.Split('\n').Where(l => l.Contains(sign) && !j.Allows(l)).Select(l => "input.log: " + l.Trim()));
    wrong.AddRange(Read(data, "web.log").Split('\n').Where(l => (l.Contains("NO TV LAYOUT") || l.Contains("trouble:")) && !j.Allows(l)).Select(l => "web.log: " + l.Trim()));
    wrong.AddRange(Read(data, "plugins.log").Split('\n').Where(l => l.Contains("Exception") && !j.Allows(l)).Select(l => "plugins.log: " + l.Trim()));
    var stalls = Regex.Matches(input, @"The page stood still for (\d+) ms: (.*)").Select(m => (int.Parse(m.Groups[1].Value), m.Groups[2].Value.Trim())).Where(s => !s.Item2.Contains("VibeCast.Dev")).ToList();
    return (wrong, stalls, new(data, dev, input));
}

static string Read(string folder, string name) => Path.Combine(folder, name) is var f && File.Exists(f) ? File.ReadAllText(f) : "";

internal static partial class Memory
{
    /// <summary>What Windows can still promise to programs, in bytes.</summary>
    public static long Left() { var s = new Status { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Status>() }; return GlobalMemoryStatusEx(ref s) ? (long)s.PageLeft : 0; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct Status { public uint Length, Load; public ulong Total, Left, PageTotal, PageLeft, OwnTotal, OwnLeft, Extended; }
    [System.Runtime.InteropServices.LibraryImport("kernel32")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] private static partial bool GlobalMemoryStatusEx(ref Status status);
}
