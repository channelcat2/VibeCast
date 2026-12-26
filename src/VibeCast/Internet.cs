using System.Net.Http;
using System.Net.NetworkInformation;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Whether the internet can be reached at all, so that a service that doesn't answer is told apart from a connection that is gone. It asks the two small
/// addresses that Windows and browsers use for this, and only after a page has failed. Nothing about the page or the person is in the question.
/// </summary>
internal static class Internet
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(4) }) { Timeout = TimeSpan.FromSeconds(5) };

#if DEBUG
    /// <summary>For checks: what it is said to be like.</summary>
    internal static InternetNow? Pretend { get; set; }
#endif

    public static async Task<InternetNow> Look()
    {
#if DEBUG
        if (Pretend is { } so) { await Task.Delay(50); return so; }
#endif
        if (!NetworkInterface.GetIsNetworkAvailable()) return InternetNow.Gone;
        var asked = new List<Task<InternetNow>>
        {
            Ask("http://www.msftconnecttest.com/connecttest.txt", async a => (int)a.StatusCode == 200 && (await a.Content.ReadAsStringAsync()).StartsWith("Microsoft Connect Test", StringComparison.Ordinal)),
            Ask("http://cp.cloudflare.com/generate_204", a => Task.FromResult((int)a.StatusCode == 204)),
        };
        var worst = InternetNow.Gone;
        while (asked.Count > 0)
        {
            var one = await Task.WhenAny(asked);
            asked.Remove(one);
            if (await one == InternetNow.Works) return InternetNow.Works;
            if (await one == InternetNow.WantsSignIn) worst = InternetNow.WantsSignIn;
        }
        return worst;
    }

    private static async Task<InternetNow> Ask(string url, Func<HttpResponseMessage, Task<bool>> right)
    {
        try
        {
            using var answer = await Client.GetAsync(url).ConfigureAwait(false);
            // Something else than the expected words comes from a network that puts its own page in front, as hotels do.
            return await right(answer).ConfigureAwait(false) ? InternetNow.Works : (int)answer.StatusCode is < 400 or 511 ? InternetNow.WantsSignIn : InternetNow.Gone;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return InternetNow.Gone; }
    }
}
