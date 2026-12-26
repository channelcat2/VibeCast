using Xunit;

namespace VibeCast.Tests;

/// <summary>What the fields of a website ask for, so that the on-screen keyboard has the keys for it.</summary>
public sealed class FieldKeysTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task Each_field_gets_the_keys_it_says_it_is_for()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("fields", end.Token);
        await page.AddScript("window.told = []; (window.chrome ??= {}).webview = { postMessage: m => told.push(m), addEventListener() {} };");
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.example.com/");
        await page.Wait("window.__vibecast && document.getElementById('long') && document.readyState === 'complete'");
        foreach (var (id, kind) in new[] { ("plain", ""), ("mail", "mail"), ("filled", "mail"), ("site", "url"), ("phone", "number"), ("count", "number"), ("once", "code"), ("secret", "password"), ("find", "search"), ("named", "search"), ("formed", "search"), ("long", "") })
        {
            await page.Evaluate($"told.length = 0; document.getElementById('{id}').focus()");
            await page.Press("Enter", 13);
            await page.Wait($"told.some(m => m.vibecast === 'keyboard' && m.kind === '{kind}')");
        }
        // An ending takes the place of what comes after the @, also in a field that doesn't let anybody mark a part of it.
        await page.Evaluate("mail.focus(); mail.value = 'nora@gm'");
        await page.Wait("__vibecast.ending('@gmail.com') === 'nora@gmail.com'");
        await page.Evaluate("mail.value = 'nora'");
        await page.Wait("__vibecast.ending('@gmail.com') === null");
        Assert.Empty(page.Errors);
    }
}
