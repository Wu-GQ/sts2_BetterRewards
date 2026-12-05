using BetterRewards.Core;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Rooms;

namespace BetterRewards.Features.Shop;

/// <summary>
/// Applies official merchant price modifiers to a BetterRewards listed price.
/// <para>
/// Official shelves already go through <c>MerchantEntry.Cost</c>, which calls
/// <see cref="Hook.ModifyMerchantPrice"/>. The special-shop buttons do not, so this helper
/// runs the same hook on the BetterRewards ladder price. Membership Card, The Courier, and
/// any future relic or mod that overrides <c>AbstractModel.ModifyMerchantPrice</c> then apply
/// automatically, without hardcoding relic ids.
/// </para>
/// </summary>
internal static class BetterRewardsShopPricing
{
    /// <summary>
    /// Returns the gold the given player actually pays for a BetterRewards listed price.
    /// Matches <c>MerchantEntry.Cost</c>: the hook runs only while
    /// <c>CurrentRoom</c> is a <see cref="MerchantRoom"/>, and the result is truncated toward zero.
    /// </summary>
    public static int ApplyOfficialMerchantPrice(Player player, int listedCost)
    {
        if (listedCost <= 0)
        {
            return listedCost;
        }

        if (player.RunState.CurrentRoom is not MerchantRoom)
        {
            return listedCost;
        }

        var token = FindPriceToken(player);
        if (token == null)
        {
            return listedCost;
        }

        var priced = Hook.ModifyMerchantPrice(
            player.RunState, player, token, listedCost);
        return (int)priced;
    }

    /// <summary>
    /// An existing shelf entry so the official hook has a <see cref="MerchantEntry"/> to receive.
    /// <para>
    /// This must not be a dummy subclass. 0.111's abstract <c>OnTryPurchase</c> became
    /// <c>OnTryPurchaseInternal</c> on 0.113; a type compiled against either build
    /// TypeLoadExceptions on the other during <c>ModManager.GetTypes()</c>, which is a
    /// startup crash rather than a missing discount.
    /// </para>
    /// Official discount relics ignore the entry. Relics and potions are preferred because
    /// they are never on sale, so a third-party hook that inspects the entry cannot apply a
    /// sale discount on top of our listed price.
    /// </summary>
    private static MerchantEntry? FindPriceToken(Player player)
    {
        var inventory = Sts2ApiCompat.FindInventoryFor(player);
        if (inventory == null)
        {
            return null;
        }

        foreach (var entry in inventory.RelicEntries)
        {
            if (entry != null)
            {
                return entry;
            }
        }

        foreach (var entry in inventory.PotionEntries)
        {
            if (entry != null)
            {
                return entry;
            }
        }

        foreach (var entry in Sts2ApiCompat.GetAllEntries(inventory))
        {
            if (entry != null)
            {
                return entry;
            }
        }

        return null;
    }
}
