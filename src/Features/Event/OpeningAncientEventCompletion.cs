namespace BetterRewards.Features.Event;

/// <summary>
/// Decides when the opening-ancient bargain may leave for the special merchant, and
/// which of those events still need the vanilla finish call.
/// <para>
/// Vanilla Neow options call <c>EventModel.SetEventFinished</c> from their <c>OnChosen</c>.
/// The bargain used to <c>EnterRoom(MerchantRoom)</c> with <c>IsFinished</c> still false,
/// so <c>EventSynchronizer.BeginEvent</c> warned at the next event that NEOW was still
/// running. Only players who took the bargain were unfinished; a vanilla pick is already
/// finished and must not be finished again.
/// </para>
/// </summary>
internal static class OpeningAncientEventCompletion
{
    public static bool IsReadyForMerchantTransition(bool isFinished, bool playerIsPendingMerchant)
    {
        return isFinished || playerIsPendingMerchant;
    }

    public static bool ShouldFinishBeforeMerchantEnter(bool isFinished, bool playerIsPendingMerchant)
    {
        return !isFinished && playerIsPendingMerchant;
    }
}
