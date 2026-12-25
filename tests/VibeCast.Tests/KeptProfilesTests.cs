using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The sign-ins stay open in the browser while VibeCast runs. With the real engine, an empty folder and pages that have no window.</summary>
public class KeptProfilesTests
{
    [Fact]
    public void SignInsStayOpenWhenTheLastPageClosesAndCanStillBeDeleted() => Pump.Run(async () =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "vibecast-kept-" + Guid.NewGuid().ToString("N"));
        var browser = await CoreWebView2Environment.CreateAsync(null, folder, new CoreWebView2EnvironmentOptions());
        async Task<CoreWebView2Controller> Page(string? login)
        {
            var options = browser.CreateCoreWebView2ControllerOptions();
            if (login is not null) options.ProfileName = login;
            return await browser.CreateCoreWebView2ControllerAsync(-3, options);
        }
        static void Put(CoreWebView2Controller page, string name, int days)
        {
            var c = page.CoreWebView2.CookieManager.CreateCookie(name, "x", ".sample.test", "/");
            if (days > 0) c.Expires = DateTime.Now.AddDays(days);
            page.CoreWebView2.CookieManager.AddOrUpdateCookie(c);
        }
        static async Task<string> Cookies(CoreWebView2Controller page) => string.Join(' ', (await page.CoreWebView2.CookieManager.GetCookiesAsync(null)).Select(c => c.Name).Order());

        var profiles = Path.Combine(folder, "EBWebView");
        // What the browser keeps of sites, and which of it names the one here. A file that the browser has open counts too, until it ends.
        string[] kept = ["Cookies", "Local Storage", "Session Storage", "IndexedDB", "Service Worker", "Login Data", "Web Data", "History"];
        string[] OfTheSite() => [.. Directory.GetDirectories(profiles, "*viewer-two*").SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetRelativePath(d, f).Split(Path.DirectorySeparatorChar).Any(kept.Contains) && Names(f)))];
        static bool Names(string file)
        {
            try
            {
                using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var all = new MemoryStream();
                from.CopyTo(all);
                return System.Text.Encoding.Latin1.GetString(all.ToArray()).Contains("sample.test");
            }
            catch (FileNotFoundException) { return false; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
        }

        uint process = 0;
        try
        {
            foreach (var login in new[] { null, "viewer-two" })
            {
                var page = await Page(login);
                process = page.CoreWebView2.BrowserProcessId;
                await KeptProfiles.Hold(browser, login);
                Put(page, "lasting", 30);
                Put(page, "session", 0); // Goes as soon as the browser closes the sign-ins, so it tells whether that happened.
                Assert.Equal("lasting session", await Cookies(page));
                foreach (var pause in new[] { 0, 75, 1500 })
                {
                    page.Close();
                    await Task.Delay(pause);
                    page = await Page(login);
                    Assert.Equal(process, page.CoreWebView2.BrowserProcessId);
                    Assert.Equal("lasting session", await Cookies(page));
                }
                // Signing out clears them with the empty page there.
                page.CoreWebView2.CookieManager.DeleteAllCookies();
                Assert.Equal("", await Cookies(page));
                Put(page, "again", 30);
                Assert.Equal("again", await Cookies(page));
                if (login is null) { page.Close(); continue; }

                // A site keeps something of its own too, and it is on the disk.
                var web = Directory.CreateDirectory(Path.Combine(folder, "web")).FullName;
                File.WriteAllText(Path.Combine(web, "page.html"), "<p>A page</p>");
                page.CoreWebView2.SetVirtualHostNameToFolderMapping("www.sample.test", web, CoreWebView2HostResourceAccessKind.Allow);
                var there = new TaskCompletionSource<bool>();
                page.CoreWebView2.NavigationCompleted += (_, e) => there.TrySetResult(e.IsSuccess);
                page.CoreWebView2.Navigate("https://www.sample.test/page.html");
                Assert.True(await there.Task);
                await page.CoreWebView2.ExecuteScriptAsync("localStorage.setItem('signed', 'in')");
                for (var since = Stopwatch.StartNew(); !OfTheSite().Any(f => f.Contains("Local Storage") && f.EndsWith(".log")); await Task.Delay(100))
                    Assert.True(since.Elapsed < TimeSpan.FromMinutes(1), "What the site keeps never came to the disk");

                // Deleting the profile takes everything, although the empty page had it open. What is left of it goes when the browser ends.
                await page.CoreWebView2.Profile.ClearBrowsingDataAsync();
                Assert.Equal("", await Cookies(page));
                page.CoreWebView2.Profile.Delete();
                KeptProfiles.Release(login);
            }
            Assert.Single(Directory.GetDirectories(profiles, "*viewer-two*"));
            KeptProfiles.ReleaseAll();
            // The browser removes the folder as it ends. Now and then it leaves some of it, even an empty store of the sites, but never anything that they kept.
            for (var since = Stopwatch.StartNew(); ; await Task.Delay(100))
            {
                string[] left;
                try { left = OfTheSite(); } catch (IOException) { continue; } // Being removed.
                if (left.Length == 0) break;
                Assert.True(since.Elapsed < TimeSpan.FromMinutes(1), "Of a deleted profile there is still " + string.Join(", ", left));
            }
        }
        finally
        {
            KeptProfiles.ReleaseAll();
            if (process != 0) try { using var p = Process.GetProcessById((int)process); await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); } catch (Exception e) when (e is ArgumentException or TimeoutException) { }
            for (var i = 0; i < 20 && Directory.Exists(folder); i++)
                try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
        }
    });

    /// <summary>A thread with messages, as the browser needs it.</summary>
    private sealed class Pump : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Do, object? With)> _asked = [];
        public override void Post(SendOrPostCallback d, object? state) => _asked.Add((d, state));

        public static void Run(Func<Task> test)
        {
            Exception? wrong = null;
            var thread = new Thread(() =>
            {
                var pump = new Pump();
                SetSynchronizationContext(pump);
                var all = test();
                for (var since = Stopwatch.StartNew(); !all.IsCompleted && since.Elapsed < TimeSpan.FromMinutes(3);)
                {
                    while (PeekMessageW(out var m, 0, 0, 0, 1)) { TranslateMessage(m); DispatchMessageW(m); }
                    if (pump._asked.TryTake(out var next, 5)) next.Do(next.With);
                }
                wrong = all.IsCompleted ? all.Exception?.InnerException : new TimeoutException("The browser didn't answer.");
            });
#pragma warning disable CA1416 // All of VibeCast is for Windows.
            thread.SetApartmentState(ApartmentState.STA);
#pragma warning restore CA1416
            thread.Start();
            thread.Join();
            if (wrong is not null) throw new Exception(wrong.Message, wrong);
        }

        [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint What; public nint A, B; public uint When; public int X, Y; }
        [DllImport("user32")] private static extern bool PeekMessageW(out Message m, nint window, uint from, uint to, uint how);
        [DllImport("user32")] private static extern bool TranslateMessage(in Message m);
        [DllImport("user32")] private static extern nint DispatchMessageW(in Message m);
    }
}
