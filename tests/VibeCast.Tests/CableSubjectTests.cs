using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class CableSubjectTests
{
    [Theory]
    [InlineData("films/horror", "Drama", CableSubject.Horror)]
    [InlineData("films/history", "Drama", CableSubject.History)]
    [InlineData("films/all", "Drama", CableSubject.Film)]
    [InlineData("series/all", "Drama", CableSubject.Tv)]
    [InlineData("series/scifi", "Drama", CableSubject.Space)]
    [InlineData("series/reality", "Drama", CableSubject.Contest)]
    [InlineData("nineties/nick", "Drama", CableSubject.Kids)]
    [InlineData("satellite/food", "Drama", CableSubject.Food)]
    [InlineData("nineties/cbs", "Drama", CableSubject.Tv)]
    [InlineData("show/7", "Western", CableSubject.Western)]
    [InlineData("show/7", "Something new", CableSubject.Tv)]
    [InlineData("films/1990s", "Drama", CableSubject.Decade)]
    public void A_channel_says_what_it_is_about(string id, string genre, CableSubject subject)
    {
        var group = id.StartsWith("show/") ? CableGroup.Marathons : id.EndsWith("0s") ? CableGroup.Decades : id.StartsWith("films/") ? CableGroup.Films : CableGroup.Series;
        var title = new PlexItem { RatingKey = "7", Title = "One", Type = group is CableGroup.Films or CableGroup.Decades ? "movie" : "show", Genre = [new() { Tag = genre }] };
        Assert.Equal(subject, CableSubjects.Of(new CableChannel(id, 1, "One", group, [title])));
    }
}
