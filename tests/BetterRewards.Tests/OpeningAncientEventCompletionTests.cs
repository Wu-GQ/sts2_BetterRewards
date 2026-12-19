using BetterRewards.Features.Event;
using Xunit;

namespace BetterRewards.Tests;

/// <summary>
/// The opening-ancient bargain leaves EVENT.NEOW running unless it calls the same
/// finish path vanilla options use. On 0.115.0 that showed up in godot.log as
/// EventSynchronizer warning that NEOW was still open when BRAIN_LEECH began,
/// only for players who took the bargain.
/// </summary>
public sealed class OpeningAncientEventCompletionTests
{
    [Theory]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, false, false, false)]
    public void Merchant_transition_only_finishes_pending_unfinished_events(
        bool isFinished,
        bool playerIsPendingMerchant,
        bool expectedReady,
        bool expectedFinish)
    {
        Assert.Equal(
            expectedReady,
            OpeningAncientEventCompletion.IsReadyForMerchantTransition(isFinished, playerIsPendingMerchant));
        Assert.Equal(
            expectedFinish,
            OpeningAncientEventCompletion.ShouldFinishBeforeMerchantEnter(isFinished, playerIsPendingMerchant));
    }
}

public sealed class OpeningAncientEventCompletionContractTests
{
    [Fact]
    public void Shop_transition_finishes_pending_events_before_EnterRoom()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "BetterRewards.csproj")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var source = File.ReadAllText(Path.Combine(dir.FullName, "src", "Features", "Event", "BetterRewardsPatches.cs"));

        Assert.Contains("OpeningAncientEventCompletion.ShouldFinishBeforeMerchantEnter", source, StringComparison.Ordinal);
        Assert.Contains("SetEventFinished", source, StringComparison.Ordinal);

        var finish = source.IndexOf("FinishPendingOpeningAncientEvents(", StringComparison.Ordinal);
        var enterRoom = source.IndexOf("await runManager.EnterRoom(new MerchantRoom())", StringComparison.Ordinal);
        Assert.True(finish >= 0, "TryEnterPendingMerchantRoom must finish pending Neow events.");
        Assert.True(enterRoom >= 0, "The special merchant EnterRoom call is missing.");
        Assert.True(finish < enterRoom, "Pending Neow events must be finished before EnterRoom(MerchantRoom).");
    }
}
