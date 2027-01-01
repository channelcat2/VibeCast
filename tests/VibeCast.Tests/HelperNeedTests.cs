using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Who is asked about the remote helper, and how often.</summary>
public class HelperNeedTests
{
    private const string Remote = "0a0b0c0d0e0f";
    private readonly Dictionary<string, int> _kept = [];
    private RemoteSigns Signs => field ??= new(_kept);

    [Fact]
    public void A_remote_in_use_without_arrows_needs_it()
    {
        Assert.True(Signs.Seen(Remote, RemoteSign.Woke, 0));
        Assert.True(Signs.Seen(Remote, RemoteSign.Button, 1000));
        Assert.False(Signs.Needs(Remote));
        Assert.False(Signs.Seen(Remote, RemoteSign.Button, 2000)); // Louder and louder is one sign.
        Assert.False(Signs.Needs(Remote));
        Assert.True(Signs.Seen(Remote, RemoteSign.Button, 61000));
        Assert.True(Signs.Needs(Remote));
        Assert.False(Signs.Needs("another"));
        Assert.False(Signs.Seen(Remote, RemoteSign.Voice, 200000)); // Known already, so nothing is saved.
    }

    [Fact]
    public void One_arrow_settles_it_for_good()
    {
        Signs.Tested(Remote, true);
        Assert.True(Signs.Needs(Remote));
        Assert.True(Signs.Delivered(Remote));
        Assert.False(Signs.Delivered(Remote));
        var later = new RemoteSigns(_kept); // After a restart.
        for (var i = 0; i < 9; i++) Assert.False(later.Seen(Remote, RemoteSign.Button, i * 100000));
        Assert.False(later.Tested(Remote, true));
        Assert.False(later.Needs(Remote));
    }

    [Fact]
    public void A_test_in_which_nothing_arrived_is_not_enough_by_itself()
    {
        Assert.True(Signs.Tested(Remote, false));
        Assert.False(Signs.Tested(Remote, false)); // Nobody may have pressed anything, however often.
        Assert.False(Signs.Needs(Remote));
        Signs.Seen(Remote, RemoteSign.Woke, 0);
        Assert.True(Signs.Needs(Remote));
    }

    [Fact]
    public void Signs_last_over_a_restart_and_go_with_the_remote()
    {
        Signs.Seen(Remote, RemoteSign.Woke, 0);
        Signs.Seen(Remote, RemoteSign.Voice, 0);
        var later = new RemoteSigns(_kept);
        later.Seen(Remote, RemoteSign.Woke, 0);
        Assert.True(later.Needs(Remote));
        later.Forget(Remote);
        Assert.Empty(_kept);
    }

    [Theory]
    [InlineData(0, true, HelperQuestion.Install)]
    [InlineData(0, false, HelperQuestion.None)] // No remote needs it.
    [InlineData(1, true, HelperQuestion.None)] // It was there once, and somebody turned it off.
    [InlineData(4, true, HelperQuestion.None)] // Answered.
    public void Installing_is_asked_once(int asked, bool needed, HelperQuestion expected)
    {
        Assert.Equal(expected, HelperQuestions.Next(false, null, 4, asked, needed, true));
        Assert.Equal(HelperQuestion.None, HelperQuestions.Next(false, null, 5, Math.Max(asked, 1), needed, true)); // Nor for a newer version.
    }

    [Theory]
    [InlineData(null, 1, true, true, HelperQuestion.None)] // It has not answered yet.
    [InlineData(4, 1, true, true, HelperQuestion.None)]
    [InlineData(3, 1, false, true, HelperQuestion.Update)]
    [InlineData(3, 1, true, false, HelperQuestion.None)] // What it lacks is turned off.
    [InlineData(2, 1, true, false, HelperQuestion.Update)]
    [InlineData(2, 1, false, false, HelperQuestion.None)]
    [InlineData(3, 4, true, true, HelperQuestion.None)] // Answered.
    public void Updating_is_asked_once_and_only_when_it_matters(int? running, int asked, bool needed, bool alone, HelperQuestion expected) =>
        Assert.Equal(expected, HelperQuestions.Next(true, running, 4, asked, needed, alone));

    [Fact]
    public void A_newer_version_that_changes_nothing_for_the_remote_is_not_offered() =>
        Assert.Equal(HelperQuestion.None, HelperQuestions.Next(true, 4, 5, 4, true, true));
}
