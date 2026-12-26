using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>What is wrong when the page of a streaming app doesn't load, or breaks later.</summary>
public enum PageTrouble { Slow, NoInternet, NetworkSignIn, NoAnswer, NoAddress, Certificate, SignInPage, Refused, ServiceDown, Crashed, Stuck }

/// <summary>What the internet is like from here, without the service.</summary>
public enum InternetNow { Works, Gone, WantsSignIn }

/// <summary>Reads what the browser says about a page that failed, and has the words and the pauses for the screen that tells of it.</summary>
public static partial class PageTroubles
{
    /// <summary>
    /// Asked of a page that has just loaded. Gives its HTTP status, whether it has a question for a person, and whether it has anything to use at all.
    /// Many services answer with an error, but with a page on which one proves to be a person. That one has to stay in sight.
    /// </summary>
    public const string Look = """
        (() => ({
          status: performance.getEntriesByType('navigation')[0]?.responseStatus ?? 0,
          asks: !!window._cf_chl_opt || !!document.querySelector('#challenge-form, #challenge-running, #px-captcha, iframe[src*="captcha"]'),
          usable: !!document.querySelector('iframe, form, input, button, video'),
        }))()
        """;

    /// <summary>Whether a page that came with this HTTP status is only an error. A missing page stays the service's own, for some answer so and work all the same.</summary>
    public static PageTrouble? OfPage(int status, bool asks, bool usable) =>
        asks ? null : status is >= 500 and < 600 ? PageTrouble.ServiceDown : status is 403 or 429 && !usable ? PageTrouble.Refused : null;

    /// <param name="error">What the browser calls it, by the names of WebView2.</param>
    /// <param name="status">The HTTP status, or 0 when there was no answer.</param>
    /// <param name="signIn">The page that failed was one to sign in on.</param>
    public static PageTrouble Of(string error, int status, InternetNow internet, bool signIn)
    {
        if (internet == InternetNow.Gone && status == 0 || error == "Disconnected") return PageTrouble.NoInternet;
        if (internet == InternetNow.WantsSignIn && status == 0 || error == "ValidProxyAuthenticationRequired") return PageTrouble.NetworkSignIn;
        if (error.Contains("Certificate", StringComparison.Ordinal)) return PageTrouble.Certificate;
        if (signIn) return PageTrouble.SignInPage;
        if (status is 401 or 403 or 429) return PageTrouble.Refused;
        if (status >= 500) return PageTrouble.ServiceDown;
        return error == "HostNameNotResolved" ? PageTrouble.NoAddress : PageTrouble.NoAnswer;
    }

    [GeneratedRegex(@"(^|[./_-])(log-?in|sign-?in|auth|accounts?|sso|passport)([./?_-]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SignInWords();
    public static bool IsSignIn(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && SignInWords().IsMatch(u.Host + u.AbsolutePath);

    /// <summary>A heading and one sentence.</summary>
    public static (string Title, string Text) Words(PageTrouble what, string app) => what switch
    {
        PageTrouble.Slow => ($"{app} is taking a while to load", "Your internet connection works. The page opens as soon as it's ready."),
        PageTrouble.NoInternet => ("No internet connection", $"Check the network connection of this PC to use {app}."),
        PageTrouble.NetworkSignIn => ("This network needs a sign-in", "Open a web browser on this PC and sign in to the network first."),
        PageTrouble.NoAddress => ($"{app} can't be found", $"Your internet connection works, but the address of {app} can't be looked up right now."),
        PageTrouble.Certificate => ($"No secure connection to {app}", "Check that the date and time of this PC are right."),
        PageTrouble.SignInPage => ("The sign-in page didn't load", $"Your internet connection works, but the sign-in page of {app} isn't responding."),
        PageTrouble.Refused => ($"{app} isn't accepting your connection", "This usually passes by itself after a while."),
        PageTrouble.ServiceDown => ($"{app} has a problem right now", $"Your internet connection works, but {app} answered with an error."),
        PageTrouble.Crashed => ($"{app} stopped working", "The page closed unexpectedly."),
        PageTrouble.Stuck => ($"{app} stopped responding", "The page has to be opened again."),
        _ => ($"{app} isn't responding", $"Your internet connection works, but {app} didn't answer."),
    };

    /// <summary>
    /// How long to wait before the page is asked for again without anybody pressing a button. Longer each time, so that a service that refuses this
    /// connection for having been asked too often is not made to refuse it for longer.
    /// </summary>
    public static TimeSpan Pause(PageTrouble what, int tries)
    {
        int[] seconds = [30, 60, 120, 300, 600, 900];
        var from = what == PageTrouble.Refused ? 3 : 0;
        return TimeSpan.FromSeconds(seconds[Math.Min(seconds.Length - 1, from + Math.Max(0, tries))]);
    }

    /// <summary>The time until the next try, for a line that is written anew each second.</summary>
    public static string Left(TimeSpan time)
    {
        var s = Math.Max(1, (int)Math.Ceiling(time.TotalSeconds));
        return s < 60 ? $"{s} s" : $"{s / 60}:{s % 60:00} min";
    }
}
