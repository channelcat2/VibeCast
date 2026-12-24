using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class GameWordsTests
{
    [Theory]
    [InlineData("mario golf", "Mario Golf", true)]
    [InlineData("mario golf", "Super Mario World", false)]
    [InlineData("a racing game", "Diddy Kong Racing", true)]
    [InlineData("racing", "F-Zero", true)]
    [InlineData("pokemon", "Pokémon Snap", true)]
    [InlineData("yoshis island", "Yoshi's Island", true)]
    [InlineData("the game", "F-Zero", false)]
    [InlineData("christmas", "F-Zero", false)]
    public void FindsByNameAndKind(string words, string title, bool fits) =>
        Assert.Equal(fits, GameWords.Fits(words, title, title == "F-Zero" ? "Super Nintendo Racing" : "Nintendo 64", "") > 0);

    [Fact]
    public void TheGameItselfComesFirst() =>
        Assert.True(GameWords.Fits("tetris", "Tetris", "Game Boy", "") > GameWords.Fits("tetris", "Tetris Attack Special Edition", "Game Boy", ""));

    [Fact]
    public void WhatItIsAboutCounts() => Assert.True(GameWords.Fits("snowboarding", "1080", "Nintendo 64", "A snowboarding game with tricks.") > 0);
}
