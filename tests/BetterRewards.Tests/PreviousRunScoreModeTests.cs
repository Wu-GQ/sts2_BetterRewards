using BetterRewards.Features.Event;
using Xunit;

namespace BetterRewards.Tests;

public sealed class PreviousRunScoreModeTests
{
    [Theory]
    [InlineData("Blitz", "Blitz")]
    [InlineData("Dread", "Dread")]
    [InlineData("Standard", "Standard")]
    [InlineData("Daily", "Daily")]
    [InlineData("Custom", "Custom")]
    public void Same_mode_names_match(string current, string history)
    {
        Assert.True(PreviousRunScoreMode.IsSameMode(current, history));
    }

    [Theory]
    [InlineData("Blitz", "Standard")]
    [InlineData("Blitz", "Dread")]
    [InlineData("Dread", "Standard")]
    [InlineData("Standard", "Daily")]
    [InlineData("Custom", "Dread")]
    public void Different_mode_names_do_not_match(string current, string history)
    {
        Assert.False(PreviousRunScoreMode.IsSameMode(current, history));
    }

    [Fact]
    public void Custom_does_not_match_dread_because_those_integers_collided_across_builds()
    {
        // 0.111 GameMode.Custom = 3; later builds use 3 for Dread.
        Assert.False(PreviousRunScoreMode.IsSameMode("Custom", "Dread"));
        Assert.True(PreviousRunScoreMode.IsSameMode("Custom", "Custom"));
        Assert.True(PreviousRunScoreMode.IsSameMode("Dread", "Dread"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("None")]
    public void Unknown_current_mode_keeps_the_old_unfiltered_lookup(string? current)
    {
        Assert.True(PreviousRunScoreMode.IsSameMode(current, "Standard"));
        Assert.True(PreviousRunScoreMode.IsSameMode(current, "Blitz"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("None")]
    public void History_without_a_mode_does_not_leak_into_a_known_current_mode(string? history)
    {
        Assert.False(PreviousRunScoreMode.IsSameMode("Blitz", history));
        Assert.False(PreviousRunScoreMode.IsSameMode("Dread", history));
        Assert.False(PreviousRunScoreMode.IsSameMode("Standard", history));
    }
}
