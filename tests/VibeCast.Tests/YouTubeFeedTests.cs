using Xunit;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace VibeCast.Tests;

/// <summary>
/// The YouTube screen's reading of the site's answers (youtube.js), and the preview player (preview.html).
/// The reading runs in Node.js when it is installed, as the same code the app gives the page.
/// </summary>
public class YouTubeFeedTests
{
    private static string Here([CallerFilePath] string path = "") => path;
    private static string Source(string name) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src", "VibeCast", name));

    /// <summary>Runs youtube.js's reading of an answer and gives back what it found, or null without Node.js.</summary>
    private static JsonElement? Read(string answer) => Run("// ---- What YouTube offers ----", "  const config = k =>", $"read({answer})");

    /// <summary>Runs the part of youtube.js between two of its lines, and gives back what the expression after it is.</summary>
    private static JsonElement? Run(string start, string end, string result, string before = "")
    {
        var js = Source("youtube.js");
        var from = js.IndexOf(start, StringComparison.Ordinal);
        var to = js.IndexOf(end, from, StringComparison.Ordinal);
        Assert.True(from > 0 && to > from, "youtube.js no longer has the part this test reads");
        var script = Path.Combine(Path.GetTempPath(), $"vibecast-read-{Guid.NewGuid():N}.js");
        File.WriteAllText(script, before + js[from..to] + $"\nprocess.stdout.write(JSON.stringify({result}));\n");
        try
        {
            using var node = Process.Start(new ProcessStartInfo("node", $"\"{script}\"") { RedirectStandardOutput = true, RedirectStandardError = true });
            if (node is null) return null;
            var output = node.StandardOutput.ReadToEnd();
            var error = node.StandardError.ReadToEnd();
            node.WaitForExit();
            Assert.True(node.ExitCode == 0, error);
            return JsonDocument.Parse(output).RootElement;
        }
        catch (System.ComponentModel.Win32Exception) { return null; } // No Node.js here.
        finally { File.Delete(script); }
    }

    private const string Video = """
        {"lockupViewModel":{"contentType":"LOCKUP_CONTENT_TYPE_VIDEO","contentId":"aaaaaaaaaaa","contentImage":{"thumbnailViewModel":{"image":{"sources":[{"url":"a.jpg"}]},
          "overlays":[{"thumbnailBottomOverlayViewModel":{"badges":[{"thumbnailBadgeViewModel":{"text":"10:01"}}]}}]}},
          "metadata":{"lockupMetadataViewModel":{"title":{"content":"A video"},"metadata":{"contentMetadataViewModel":{"metadataRows":[{"metadataParts":[{"text":{"content":"A channel"}}]}]}}}}}}
        """;
    private const string Mix = """
        {"lockupViewModel":{"contentType":"LOCKUP_CONTENT_TYPE_PLAYLIST","contentId":"RDbbbbbbbbbbb","contentImage":{"collectionThumbnailViewModel":{"primaryThumbnail":{"thumbnailViewModel":{"image":{"sources":[{"url":"m.jpg"}]},
          "overlays":[{"thumbnailOverlayBadgeViewModel":{"thumbnailBadges":[{"thumbnailBadgeViewModel":{"text":"Mix"}}]}}]}}}},
          "metadata":{"lockupMetadataViewModel":{"title":{"content":"Mix - A song"},"metadata":{"contentMetadataViewModel":{"metadataRows":[{"metadataParts":[{"text":{"content":"Some artists"}}]}]}}}},
          "rendererContext":{"commandContext":{"onTap":{"innertubeCommand":{"watchEndpoint":{"videoId":"bbbbbbbbbbb","playlistId":"RDbbbbbbbbbbb"}}}}}}}
        """;
    private const string Short = """{"shortsLockupViewModel":{"entityId":"shorts-shelf-item-ccccccccccc","overlayMetadata":{"primaryText":{"content":"A short"}}}}""";
    private const string Advert = """{"adSlotRenderer":{"fulfillmentContent":{"fulfilledLayout":{"inFeedAdLayoutRenderer":{"renderingContent":{"videoRenderer":{"videoId":"ddddddddddd","title":{"simpleText":"An advert"}}}}}}}}""";
    private const string More = """{"continuationItemRenderer":{"continuationEndpoint":{"continuationCommand":{"token":"NEXT"}}}}""";

    private static string Fill(string answer) =>
        answer.Replace("@VIDEO", Video).Replace("@MIX", Mix).Replace("@SHORT", Short).Replace("@ADVERT", Advert).Replace("@MORE", More);

    /// <summary>What is left of a list after these steps. One step can let minutes pass, open a film, let its page load as a whole, or go on with it.</summary>
    [Theory]
    [InlineData("keep(); filmOpens(); filmLoaded(); pass(1)", "me", true)] // The film was slow, and its page loaded anew.
    [InlineData("keep(); filmOpens(); for (let i = 0; i < 200; i++) { pass(1); filmGoesOn(); }", "me", true)] // A long film.
    [InlineData("keep(); pass(2); filmLoaded(); pass(5); filmGoesOn()", "me", true)] // VibeCast opened a title itself.
    [InlineData("keep(); filmOpens(); pass(600); filmGoesOn(); filmLoaded()", "me", false)] // The next day.
    [InlineData("keep(); pass(2)", "me", true)] // The site loaded anew by itself, with the list in sight.
    [InlineData("keep(); pass(30)", "me", false)] // Loaded anew later, without a film: new recommendations.
    [InlineData("keep(); filmOpens()", "somebody else", false)]
    [InlineData("keep(); filmOpens(); listAfterFilm('me')", "me", true)] // The site loaded twice in a row.
    [InlineData("keep(); filmOpens(); for (let i = 0; i < 40; i++) { pass(1); filmGoesOn(); } listAfterFilm('me')", "me", false)] // A long film counts only once.
    [InlineData("keep(); filmLoaded(); listAfterFilm('me', true)", "me", true)] // The film's page looked at it first.
    public void AFilmLeadsBackToTheListItCameFrom(string steps, string who, bool kept)
    {
        const string before = "let now = 1e12; Date.now = () => now; const pass = m => now += m * 60000, store = {}; const localStorage = { getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = String(v), removeItem: k => delete store[k] };\n";
        var found = Run("// ---- The list a film was opened from ----", "  // ---- The screen ----",
            $"(() => {{ const keep = () => keepList({{ who: 'me', when: now, screens: [{{ screen: 'home' }}] }}); {steps}; return !!listAfterFilm('{who}'); }})()", before);
        if (found is { } f) Assert.Equal(kept, f.GetBoolean());
    }

    [Fact]
    public void HomeFeedKeepsVideosAndMixesAndLeavesOutShortsAndAdverts()
    {
        var home = Fill("""
            {"contents":{"twoColumnBrowseResultsRenderer":{"tabs":[{"tabRenderer":{"content":{"richGridRenderer":{"contents":[
              {"richItemRenderer":{"content":@VIDEO}},
              {"richItemRenderer":{"content":@ADVERT}},
              {"richSectionRenderer":{"content":{"richShelfRenderer":{"contents":[{"richItemRenderer":{"content":@SHORT}}]}}}},
              {"richItemRenderer":{"content":@MIX}},
              {"richItemRenderer":{"content":@VIDEO}},
              @MORE
            ]}}}}]}}}
            """);
        if (Read(home) is not { } found) return;
        var items = found.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["A video", "Mix - A song"], items.Select(i => i.GetProperty("title").GetString()));
        Assert.Equal("aaaaaaaaaaa", items[0].GetProperty("id").GetString());
        Assert.Equal("10:01", items[0].GetProperty("length").GetString());
        Assert.Equal(("bbbbbbbbbbb", "RDbbbbbbbbbbb", "Mix"), (items[1].GetProperty("id").GetString(), items[1].GetProperty("list").GetString(), items[1].GetProperty("length").GetString()));
        Assert.Equal("NEXT", found.GetProperty("more").GetString());
    }

    [Fact]
    public void ALaterPageOfTheFeedSaysWhereTheNextOneIs()
    {
        var page = Fill("""
            {"onResponseReceivedActions":[{"appendContinuationItemsAction":{"continuationItems":[
              {"richItemRenderer":{"content":@VIDEO}},
              {"continuationItemRenderer":{"continuationEndpoint":{"commandExecutorCommand":{"commands":[{"continuationCommand":{"token":"DEEPER"}}]}}}}
            ]}}]}
            """);
        if (Read(page) is not { } found) return;
        Assert.Single(found.GetProperty("items").EnumerateArray());
        Assert.Equal("DEEPER", found.GetProperty("more").GetString());
    }

    [Fact]
    public void TheHomeRecommendedRowIsYouTubesWholeFeedAndGoesOn()
    {
        var js = Source("youtube.js");
        // Not a first dozen with the rest cut off: the row is the feed, with its next page.
        Assert.Contains("addRow('Recommended', async () => start || page('/'));", js);
        Assert.DoesNotContain("f.items.slice(0, 12)", js);
        // Rows of search results go on through search, not through the site's pages.
        Assert.Contains("r.via === 'search' ? await ask({ continuation })", js);
        Assert.DoesNotContain("picks.length >= 100", Source("watch.js"));
    }

    [Fact]
    public void PreviewsPlayInTheSignedOutPlayerSoTheyAreNotWatchHistory()
    {
        // The no-cookie player has none of the account's cookies, so what it plays is not in the person's history.
        var preview = Source("preview.html");
        Assert.Contains("const site = 'https://www.youtube-nocookie.com'", preview);
        Assert.DoesNotContain("www.youtube.com/embed", preview);
        Assert.Contains("f.src = `${site}/embed/", preview);
        // The screen previews only through that page, never with the site's own (signed-in) player.
        var js = Source("youtube.js");
        Assert.Contains("frame.src = `${previewSite}/preview.html?v=", js);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(js, @"\.src = `\$\{previewSite\}"));
    }

    [Fact]
    public void AFilmGetsInStepWithItsPreviewWhereverItStarts()
    {
        // The film and its preview are played on a pretended clock. Some looks at them are left out, as on a busy page.
        const string play = """
            (() => {
              const bad = [];
              for (const fps of [24, 25, 30, 50, 60]) for (const start of [-.88, -.5, -.23, -.1, 0, .1, .5, .88]) {
                const pace = vibecastPace();
                let film = start, speed = 1, shown = -1, inStep = 0, now = 0;
                pace.goes(1, 0);
                for (; now < 4000 && !inStep; now += 4) {
                  film += speed * .004;
                  const picture = Math.floor((film + 9) * fps) / fps - 9;
                  if (picture !== shown) { shown = picture; pace.saw(picture - now / 1000, now); }
                  if (now % 16 || now % 64 === 0 || !pace.known()) continue;
                  const behind = -pace.ahead(now), next = catchUp(behind);
                  if (Math.abs(next - speed) > .01) { speed = next; pace.goes(speed, now); }
                  if (Math.abs(behind) < .012) inStep = now;
                }
                const off = film - now / 1000;
                if (!inStep || inStep > 3000 || Math.abs(off) > .06) bad.push({ fps, start, inStep, off });
              }
              return bad;
            })()
            """;
        if (Run("function vibecastPace()", "\n  // Plays the chosen film.", play) is not { } bad) return;
        Assert.Equal("[]", bad.GetRawText());
    }
}
