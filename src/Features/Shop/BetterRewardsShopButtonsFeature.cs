using System.Reflection;
using BetterRewards.Core;
using BetterRewards.Features.Multiplayer;
using BetterRewards.Features.Settings;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;

namespace BetterRewards.Features.Shop;

/// <summary>
/// Injects three special BetterRewards buttons into the top-left of the merchant screen
/// when a BetterRewards shop visit is active.
/// </summary>
internal static class BetterRewardsShopButtonsFeature
{
    private const string ContainerName = "BetterRewardsShopButtons";
    private const string RerollIconResourceName = "BetterRewards.RerollIconPng";
    private const string RandomRelicIconResourceName = "BetterRewards.RandomRelicIconPng";
    private const string RandomItemIconResourceName = "BetterRewards.RandomItemIconPng";
    private const string LocTableName = "better_rewards_shop";
    private const float ActionIconSize = 80f;
    private static readonly Vector2 ShopNormalScale = Vector2.One;
    private static readonly Vector2 ShopHoverScale = Vector2.One * 1.15f;

    private static Texture2D? _rerollIconTexture;
    private static Texture2D? _randomRelicIconTexture;
    private static Texture2D? _randomItemIconTexture;

    private static bool _isActiveShop;
    public static bool IsActiveShop
    {
        get => _isActiveShop;
        set
        {
            _isActiveShop = value;
            if (!value)
            {
                _activeRefreshAction = null;
                _activeButtons = null;
            }
        }
    }

    public static void TryAttachButtons(NMerchantInventory merchantInventory)
    {
        if (!IsActiveShop)
        {
            return;
        }

        // Attach to %SlotsContainer so buttons are positioned relative to the merchant rug,
        // not the full-screen inventory control (which is offset off-screen until opened).
        var slotsContainer = merchantInventory.GetNodeOrNull<Control>("%SlotsContainer");
        if (slotsContainer == null)
        {
            Log.Warn("[BetterRewards] %SlotsContainer not found on NMerchantInventory — buttons not attached.");
            return;
        }

        if (slotsContainer.GetNodeOrNull<Control>(ContainerName) != null)
        {
            return;
        }

        var container = new VBoxContainer
        {
            Name = ContainerName,
        };
        container.AddThemeConstantOverride("separation", 12);

        ShopActionUi[]? buttons = null;

        void RefreshLabels()
        {
            if (buttons == null)
            {
                return;
            }

            foreach (var btn in buttons)
            {
                SetCost(btn);
            }
        }

        _activeRefreshAction = RefreshLabels;

        _rerollIconTexture ??= LoadEmbeddedPngTexture(RerollIconResourceName);
        _randomRelicIconTexture ??= LoadEmbeddedPngTexture(RandomRelicIconResourceName);
        _randomItemIconTexture ??= LoadEmbeddedPngTexture(RandomItemIconResourceName);

        EnsureTooltipLocalization();

        // Prices are per player, so the label getters must read the owner of this inventory.
        // The owner is only known once Initialize runs, so resolve again from there too.
        BetterRewardsShopState.LocalPlayerId = ResolveLocalPlayerId(merchantInventory);

        var rerollButton = MakeIconAction(
            "reroll",
            _rerollIconTexture,
            () => PayableCost(BetterRewardsShopState.CurrentRerollCost),
            merchantInventory);
        var relicButton = MakeIconAction(
            "random_relic",
            _randomRelicIconTexture,
            () => PayableCost(BetterRewardsShopState.CurrentRelicCost),
            merchantInventory);
        var randomButton = MakeIconAction(
            "random_item",
            _randomItemIconTexture,
            () => PayableCost(BetterRewardsShopState.CurrentRandomItemCost),
            merchantInventory);

        buttons = new[] { rerollButton, relicButton, randomButton };
        _activeButtons = buttons;
        WireButtonGroupFocus(buttons);

        rerollButton.OnPressed = () =>
        {
            var player = GetLocalPlayer();
            if (player == null)
            {
                return;
            }

            var cost = BetterRewardsShopPricing.ApplyOfficialMerchantPrice(player, BetterRewardsShopState.CurrentRerollCost);
            ShopActionProbe.NotePress("Reroll", player, cost);
            if (player.Gold < cost)
            {
                return;
            }

            TaskHelper.RunSafely(DoReroll(player, cost, RefreshLabels, merchantInventory));
        };

        relicButton.OnPressed = () =>
        {
            var player = GetLocalPlayer();
            if (player == null)
            {
                return;
            }

            var cost = BetterRewardsShopPricing.ApplyOfficialMerchantPrice(player, BetterRewardsShopState.CurrentRelicCost);
            ShopActionProbe.NotePress("RandomRelic", player, cost);
            if (player.Gold < cost)
            {
                return;
            }

            TaskHelper.RunSafely(DoRandomRelic(player, cost, RefreshLabels));
        };

        randomButton.OnPressed = () =>
        {
            var player = GetLocalPlayer();
            if (player == null)
            {
                return;
            }

            var cost = BetterRewardsShopPricing.ApplyOfficialMerchantPrice(player, BetterRewardsShopState.CurrentRandomItemCost);
            ShopActionProbe.NotePress("RandomItem", player, cost);
            if (player.Gold < cost)
            {
                return;
            }

            TaskHelper.RunSafely(DoRandomItem(player, cost, RefreshLabels));
        };

        container.AddChild(rerollButton.Root);
        container.AddChild(relicButton.Root);
        container.AddChild(randomButton.Root);
        slotsContainer.AddChild(container);

        // Deferred so gold is readable after the node enters the tree.
        // Purchase event subscriptions happen in TrySubscribePurchaseEvents, called from
        // the Initialize patch (after Inventory is populated).
        Callable.From(RefreshLabels).CallDeferred();

        void PositionContainer()
        {
            if (!GodotObject.IsInstanceValid(container) || !GodotObject.IsInstanceValid(slotsContainer))
            {
                return;
            }

            var containerSize = container.GetCombinedMinimumSize();
            var availableSize = slotsContainer.Size;
            if (availableSize.X <= 0f || availableSize.Y <= 0f)
                availableSize = slotsContainer.GetRect().Size;

            // Bottom-left of the merchant window + 5% from the left, 10% up from the bottom.
            var x = availableSize.X * 0.075f;
            var y = availableSize.Y - containerSize.Y - availableSize.Y * 0.175f;

            container.Position = new Vector2(x, MathF.Max(0f, y));
        }

        slotsContainer.Resized += PositionContainer;
        Callable.From(PositionContainer).CallDeferred();
        Callable.From(() => WireShopFocusNeighbors(merchantInventory, _activeButtons)).CallDeferred();
    }

    /// <summary>
    /// Called from the Initialize patch once Inventory is populated.
    /// Subscribes RefreshLabels to every entry's PurchaseCompleted so that
    /// buying anything in the shop (card, relic, potion, card removal, or our
    /// own buttons) immediately updates our price label colors.
    /// </summary>
    public static void TrySubscribePurchaseEvents(NMerchantInventory merchantInventory)
    {
        if (!IsActiveShop) return;

        var slotsContainer = merchantInventory.GetNodeOrNull<Control>("%SlotsContainer");
        if (slotsContainer == null) return;

        var container = slotsContainer.GetNodeOrNull<Control>(ContainerName);
        if (container == null) return;

        // Inventory is populated by now, so this is the first reliable point to learn whose
        // price ladder these buttons should display.
        BetterRewardsShopState.LocalPlayerId = ResolveLocalPlayerId(merchantInventory);
        // Find the RefreshLabels closure captured in TryAttachButtons by looking for
        // the buttons node — we need to call SetCost on all ShopActionUi children.
        // Simpler: just keep a static registry of active refresh delegates.
        if (_activeRefreshAction == null) return;

        if (merchantInventory.Inventory == null) return;

        foreach (var entry in Sts2ApiCompat.GetAllEntries(merchantInventory.Inventory))
        {
            entry.PurchaseCompleted += (_, _) =>
            {
                _activeRefreshAction?.Invoke();
                Callable.From(() => WireShopFocusNeighbors(merchantInventory, _activeButtons)).CallDeferred();
            };
        }

        Callable.From(() => WireShopFocusNeighbors(merchantInventory, _activeButtons)).CallDeferred();
    }

    internal static void ShowStockedSlots(NMerchantInventory nInventory)
    {
        foreach (var slot in nInventory.GetAllSlots())
        {
            if (slot.Entry.IsStocked)
            {
                slot.Visible = true;
            }
        }
    }

    // Stores the most recent RefreshLabels delegate and buttons so Initialize / reroll can refresh and re-wire focus.
    private static Action? _activeRefreshAction;
    private static ShopActionUi[]? _activeButtons;

    private static readonly MethodInfo? _setCardRemovalUsed =
        typeof(MerchantCardRemovalEntry).GetProperty("Used", BindingFlags.Public | BindingFlags.Instance)
            ?.GetSetMethod(nonPublic: true);

    // NMerchantCardRemoval._isUnavailable is a private bool that gate-keeps UpdateVisual.
    // Once true it never resets, so we must reflect to clear it before re-enabling the slot.
    private static readonly FieldInfo? _isUnavailableField =
        typeof(NMerchantCardRemoval).GetField("_isUnavailable", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly FieldInfo? _animatorField =
        typeof(NMerchantCardRemoval).GetField("_animator", BindingFlags.NonPublic | BindingFlags.Instance);

    /// <summary>
    /// <c>NMerchantRelic._relic</c>, the relic the node will animate on purchase. Reflected because
    /// the reroll has to keep it in step with the entry; see <see cref="SyncRelicSlotCache"/>.
    /// </summary>
    private static readonly Lazy<FieldInfo?> NMerchantRelicRelicField = new(() =>
        typeof(NMerchantRelic).GetField("_relic", BindingFlags.NonPublic | BindingFlags.Instance));

    private static async Task DoReroll(Player player, int cost, Action refreshLabels, NMerchantInventory nInventory)
    {
        using var probe = ShopActionProbe.Begin("Reroll", player, cost);

        await PlayerCmd.LoseGold(cost, player, GoldLossType.Spent);
        BetterRewardsShopState.RecordRerollUse(player.NetId);

        var inventory = nInventory.Inventory;
        if (inventory == null)
        {
            Log.Warn("[BetterRewards] DoReroll: MerchantInventory not found.");
            refreshLabels();
            return;
        }

        var pulledRelics = new List<BetterRewardsPulledRelic>();

        // Re-populate card entries, then notify UI for each one individually.
        // (CalcCost throws if CreationResult is null, so we must Populate before notifying.)
        foreach (var entry in inventory.CardEntries)
        {
            Sts2ApiCompat.PopulateCardEntry(entry, inventory);
            entry.OnMerchantInventoryUpdated();
        }

        // Re-populate relic and potion entries (including purchased/cleared slots).
        // Record which relics this leaves the grab bag, because peers must remove the same ids.
        foreach (var entry in inventory.RelicEntries)
        {
            RestockRelicAndRecordPulls(entry, inventory, pulledRelics);
        }

        foreach (var entry in inventory.PotionEntries)
        {
            BetterRewardsShopSyncService.RestockOwnEntry(entry, inventory);
        }

        // Reset card removal — re-enable the service for this rerolled shop visit.
        var cardRemoval = inventory.CardRemovalEntry;
        if (cardRemoval != null)
        {
            _setCardRemovalUsed?.Invoke(cardRemoval, new object[] { false });
            cardRemoval.CalcCost();

            var cardRemovalNode = nInventory.GetNodeOrNull<NMerchantCardRemoval>("%MerchantCardRemoval");
            if (cardRemovalNode != null)
            {
                _isUnavailableField?.SetValue(cardRemovalNode, false);

                if (_animatorField?.GetValue(cardRemovalNode) is AnimationPlayer animator)
                {
                    animator.CurrentAnimation = "Used";
                    animator.Seek(0.0, true);
                    animator.Stop();
                }

                var hitbox = cardRemovalNode.Hitbox;
                if (hitbox != null)
                {
                    hitbox.MouseFilter = Control.MouseFilterEnum.Stop;
                    cardRemovalNode.FocusMode = Control.FocusModeEnum.All;
                }
            }

            cardRemoval.OnMerchantInventoryUpdated();
        }

        // NMerchantCard.UpdateVisual sets Visible=false on purchase but never re-shows it.
        // After re-populating all entries, force all slots visible again.
        ShowStockedSlots(nInventory);

        // The relic slots now hold new models, but each node still caches the model it had when
        // FillSlot last ran. Buying one before the next purchase would animate that stale (often
        // null) model and throw inside AnimateRelic, losing the fly-in.
        SyncRelicSlotCache(nInventory);

        refreshLabels();
        Callable.From(() => WireShopFocusNeighbors(nInventory, _activeButtons)).CallDeferred();

        BetterRewardsShopState.GetUseCounts(player.NetId, out var rerolls, out var relics, out var items);
        // Read the shelves before the publish so the log can state how many slots went out. An
        // empty array here (a failed entry lookup) still publishes the action, so the count is the
        // only way to tell "sent the new stock" from "sent nothing".
        var slots = BetterRewardsShopSyncService.CaptureSlots(inventory);
        BetterRewardsShopSyncService.PublishAction(new BetterRewardsShopActionMessage
        {
            ActorNetId = player.NetId,
            Kind = BetterRewardsShopActionKind.Reroll,
            PaidCost = cost,
            RerollUseCount = rerolls,
            RelicUseCount = relics,
            RandomItemUseCount = items,
            PulledRelics = pulledRelics.ToArray(),
            // The engine replays purchases against each peer's copy of this player's shop, so
            // the rerolled stock has to travel with the action or teammates buy the old shelves.
            Slots = slots,
        }, player);

        Log.Info($"[BetterRewards] Shop rerolled in place ({pulledRelics.Count} relics pulled, " +
                 $"{slots.Length} slots carried).");
    }

    /// <summary>
    /// Points each relic slot node's cached relic at the entry's current model.
    /// <para>
    /// <c>NMerchantRelic</c> keeps the relic it will animate in a private <c>_relic</c> field that
    /// is only refreshed in two places: <c>FillSlot</c> (first population) and
    /// <c>OnSuccessfulPurchase</c> (after the animation). A reroll swaps the entry's model but
    /// never runs either, so the field keeps the pre-reroll value. Vanilla only ever clears a
    /// relic entry, so it never meets this state; once the slot has been rerolled the stale value
    /// can be null, and <c>OnSuccessfulPurchase</c> passes it straight to
    /// <c>NRelicInventory.AnimateRelic</c>, which throws
    /// <c>ArgumentNullException (Parameter 'relic')</c> and loses the fly-in animation for that
    /// purchase. The purchase itself still succeeds, so this is a visual-only defect.
    /// </para>
    /// <para>
    /// Called after the entries are restocked and before any new press can complete. Peers that
    /// replay the reroll are unaffected: their own copy of the actor's shop is never rendered.
    /// </para>
    /// </summary>
    private static void SyncRelicSlotCache(NMerchantInventory nInventory)
    {
        var field = NMerchantRelicRelicField.Value;
        if (field == null)
        {
            Log.Warn("[BetterRewards] Could not reflect NMerchantRelic._relic; " +
                     "a purchased relic may skip its fly-in animation after a reroll.");
            return;
        }

        var synced = 0;
        foreach (var node in nInventory.GetAllSlots())
        {
            if (node is not NMerchantRelic relicNode)
            {
                continue;
            }

            try
            {
                var model = relicNode.Entry is MerchantRelicEntry relicEntry ? relicEntry.Model : null;
                field.SetValue(relicNode, model);
                synced++;
            }
            catch (Exception ex)
            {
                Log.Warn($"[BetterRewards] Could not sync a relic slot's cached model: {ex.Message}");
            }
        }

        Log.Info($"[BetterRewards] Synced {synced} relic slot cache(s) after reroll.");
    }

    /// <summary>
    /// Restocks one of the acting player's relic slots and records the relic the restock consumed.
    /// <para>
    /// <c>RestockAfterPurchase</c> pulls a fresh relic with <c>RelicFactory.PullNextRelicFromBack</c>,
    /// which removes that relic from both the player's bag and the shared bag. The pulled relic's
    /// id is only known after the restock runs, so it is read back afterwards and sent to peers
    /// so they can remove the same relic.
    /// </para>
    /// </summary>
    private static void RestockRelicAndRecordPulls(
        MerchantRelicEntry entry,
        MerchantInventory inventory,
        List<BetterRewardsPulledRelic> pulled)
    {
        var before = entry.Model?.Id.ToString();
        BetterRewardsShopSyncService.RestockOwnEntry(entry, inventory);
        var after = entry.Model?.Id.ToString();

        // A restock that produced the same relic drew from the fallback, so nothing left the bag.
        if (string.Equals(before, after, StringComparison.Ordinal))
        {
            return;
        }

        RecordPulled(entry.Model, pulled);
    }

    private static async Task DoRandomRelic(Player player, int cost, Action refreshLabels)
    {
        using var probe = ShopActionProbe.Begin("RandomRelic", player, cost);

        if (player.Gold < cost)
        {
            return;
        }

        var pulledRelics = new List<BetterRewardsPulledRelic>();
        var entry = RollRelicOffer(player, pulledRelics);
        if (entry?.Model == null)
        {
            Log.Warn("[BetterRewards] Random Relic → no relic could be rolled.");
            refreshLabels();
            return;
        }

        await PlayerCmd.LoseGold(cost, player, GoldLossType.Spent);

        var relic = entry.Model;
        var mutable = relic.IsMutable ? relic : relic.ToMutable();
        Log.Info($"[BetterRewards] Random Relic → {relic.Rarity} relic: {relic.Id} for {cost} gold");
        await RelicCmd.Obtain(mutable, player);

        BetterRewardsShopState.RecordRelicUse(player.NetId);

        BetterRewardsShopState.GetUseCounts(player.NetId, out var rerolls, out var relics, out var items);
        BetterRewardsShopSyncService.PublishAction(new BetterRewardsShopActionMessage
        {
            ActorNetId = player.NetId,
            Kind = BetterRewardsShopActionKind.RandomRelic,
            PaidCost = cost,
            GrantedModelId = relic.Id.ToString(),
            RerollUseCount = rerolls,
            RelicUseCount = relics,
            RandomItemUseCount = items,
            PulledRelics = pulledRelics.ToArray(),
        }, player);

        refreshLabels();
    }

    private static async Task DoRandomItem(Player player, int cost, Action refreshLabels)
    {
        using var probe = ShopActionProbe.Begin("RandomItem", player, cost);

        if (player.Gold < cost)
        {
            return;
        }

        var pulledRelics = new List<BetterRewardsPulledRelic>();
        var offer = RollItemOffer(player, pulledRelics);
        if (offer == null || !offer.IsReady)
        {
            Log.Warn("[BetterRewards] Random Item → no item could be rolled.");
            refreshLabels();
            return;
        }

        Log.Info($"[BetterRewards] Random Item rolled type: {offer.Type}");
        var grantedId = string.Empty;
        var cardUpgraded = false;

        try
        {
            switch (offer.Type)
            {
                case RandomItemType.Relic:
                {
                    var relic = offer.Relic!.Model!;
                    var mutable = relic.IsMutable ? relic : relic.ToMutable();
                    Log.Info($"[BetterRewards] Random Item (Relic) → {relic.Rarity}: {relic.Id} for {cost} gold");
                    await PlayerCmd.LoseGold(cost, player, GoldLossType.Spent);
                    await RelicCmd.Obtain(mutable, player);
                    grantedId = relic.Id.ToString();
                    break;
                }
                case RandomItemType.Card:
                {
                    var card = offer.Card!.CreationResult!.Card;
                    Log.Info($"[BetterRewards] Random Item (Card) → {card.Rarity}: {card.Id} for {cost} gold");
                    if (!(await CardPileCmd.Add(card, PileType.Deck)).success)
                    {
                        Log.Warn("[BetterRewards] Random Item (Card) could not be added to the deck.");
                        break;
                    }

                    await PlayerCmd.LoseGold(cost, player, GoldLossType.Spent);
                    AnimateCardToDeck(card, player);
                    grantedId = card.Id.ToString();
                    cardUpgraded = card.IsUpgraded;
                    break;
                }
                case RandomItemType.Potion:
                {
                    var potion = offer.Potion!.Model!;
                    Log.Info($"[BetterRewards] Random Item (Potion) → {potion.Rarity}: {potion.Id} for {cost} gold");
                    var result = await PotionCmd.TryToProcure(potion, player);
                    if (!result.success)
                    {
                        Log.Warn("[BetterRewards] Random Item (Potion) could not be procured.");
                        break;
                    }

                    await PlayerCmd.LoseGold(cost, player, GoldLossType.Spent);
                    grantedId = potion.Id.ToString();
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[BetterRewards] Random item grant failed: {ex.Message}\n{ex.StackTrace}");
        }

        if (!string.IsNullOrEmpty(grantedId))
        {
            BetterRewardsShopState.RecordRandomItemUse(player.NetId);

            BetterRewardsShopState.GetUseCounts(player.NetId, out var rerolls, out var relics, out var items);
            BetterRewardsShopSyncService.PublishAction(new BetterRewardsShopActionMessage
            {
                ActorNetId = player.NetId,
                Kind = BetterRewardsShopActionKind.RandomItem,
                PaidCost = cost,
                GrantedModelId = grantedId,
                GrantedCardUpgraded = cardUpgraded,
                RerollUseCount = rerolls,
                RelicUseCount = relics,
                RandomItemUseCount = items,
                PulledRelics = pulledRelics.ToArray(),
            }, player);
        }

        refreshLabels();
    }
    private static void AnimateCardToDeck(CardModel card, Player player)
    {
        try
        {
            var globalUi = NRun.Instance?.GlobalUi;
            if (globalUi == null) return;

            var cardNode = NCard.Create(card);
            if (cardNode == null) return;
            cardNode.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            var trailContainer = globalUi.TopBar.TrailContainer;
            trailContainer.AddChildSafely(cardNode);

            // Start from the merchant inventory region (center of screen is a safe default).
            cardNode.GlobalPosition = new Vector2(globalUi.Size.X * 0.5f, globalUi.Size.Y * 0.5f);

            var vfx = NCardFlyVfx.Create(cardNode, PileType.Deck, isAddingToPile: true, player.Character.TrailPath);
            if (vfx != null)
            {
                trailContainer.AddChildSafely(vfx);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[BetterRewards] AnimateCardToDeck failed (non-fatal): {ex.Message}");
        }
    }

    /// <summary>
    /// Listed BetterRewards price after official merchant discounts for the local player.
    /// Falls back to the listed ladder when the inventory owner is not yet known.
    /// </summary>
    private static int PayableCost(int listedCost)
    {
        var player = GetLocalPlayer();
        return player == null
            ? listedCost
            : BetterRewardsShopPricing.ApplyOfficialMerchantPrice(player, listedCost);
    }

    private static Player? GetLocalPlayer()
    {
        // NMerchantRoom.Inventory is NMerchantInventory; its .Inventory is MerchantInventory which holds Player.
        var player = NMerchantRoom.Instance?.Inventory?.Inventory?.Player;
        if (player != null && LocalContext.IsMe(player))
        {
            return player;
        }

        return null;
    }

    /// <summary>
    /// Identifies whose price ladder the buttons should show.
    /// <para>
    /// <c>NMerchantInventory.Inventory</c> is null while <c>_Ready</c> runs (the room assigns it
    /// in <c>Initialize</c> afterwards), so fall back to the local net id, which is what
    /// <c>MerchantSynchronizer.GetLocalInventory()</c> will hand this node anyway.
    /// </para>
    /// </summary>
    private static ulong ResolveLocalPlayerId(NMerchantInventory merchantInventory)
    {
        var owner = merchantInventory.Inventory?.Player
            ?? NMerchantRoom.Instance?.Inventory?.Inventory?.Player;

        if (owner != null)
        {
            return owner.NetId;
        }

        return LocalContext.NetId
            ?? BetterRewardsNetSupport.FindLocalPlayer()?.NetId
            ?? 0UL;
    }

    private static readonly CardType[] ShopCharacterCardTypes =
    {
        CardType.Attack, CardType.Attack, CardType.Skill, CardType.Skill, CardType.Power
    };

    private static readonly CardRarity[] ShopColorlessCardRarities =
    {
        CardRarity.Uncommon, CardRarity.Rare
    };

    private const int ShopRelicSlotCount = 3;
    private const int ShopCardSlotCount = 7;
    private const int ShopPotionSlotCount = 3;

    /// <summary>
    /// Rolls the offer the Random Relic button will sell, at the moment it is pressed.
    /// <para>
    /// Rolling lazily is deliberate. An eagerly "prepared" offer would consume
    /// <c>PlayerRng.Shops</c> and pull a relic out of the grab bag just by opening the shop,
    /// on the acting peer only, which desynchronises the checksummed per-player bag even if
    /// nobody presses anything.
    /// </para>
    /// </summary>
    private static MerchantRelicEntry? RollRelicOffer(Player player, List<BetterRewardsPulledRelic> pulled)
    {
        var rarity = RelicFactory.RollRarity(player.PlayerRng.Shops);
        var entry = new MerchantRelicEntry(rarity, player);
        if (!entry.IsStocked)
        {
            return null;
        }

        RecordPulled(entry.Model, pulled);
        return entry;
    }

    /// <summary>
    /// Records a relic the shop just pulled, so peers can remove the same relic from their copy
    /// of the actor's grab bags.
    /// </summary>
    private static void RecordPulled(RelicModel? relic, List<BetterRewardsPulledRelic> pulled)
    {
        var id = relic?.Id.ToString();
        if (string.IsNullOrEmpty(id) || pulled.Any(entry => entry.ModelId == id))
        {
            return;
        }

        pulled.Add(new BetterRewardsPulledRelic { ModelId = id });
    }

    /// <summary>
    /// Rolls the offer the Random Item button will sell, at the moment it is pressed. The type
    /// ratio matches a vanilla merchant: 3 relics, 7 cards, 3 potions.
    /// </summary>
    private static PreparedItemOffer? RollItemOffer(Player player, List<BetterRewardsPulledRelic> pulled)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            switch (RollItemType(player))
            {
                case RandomItemType.Relic:
                {
                    var entry = RollRelicOffer(player, pulled);
                    if (entry != null)
                    {
                        return PreparedItemOffer.FromRelic(entry);
                    }
                    break;
                }
                case RandomItemType.Card:
                {
                    var entry = CreateShopCardEntry(player);
                    if (entry.IsStocked)
                    {
                        return PreparedItemOffer.FromCard(entry);
                    }
                    break;
                }
                case RandomItemType.Potion:
                {
                    var potion = PotionFactory.CreateRandomPotionOutOfCombat(player, player.PlayerRng.Shops);
                    if (potion != null)
                    {
                        return PreparedItemOffer.FromPotion(new MerchantPotionEntry(potion.ToMutable(), player));
                    }
                    break;
                }
            }
        }

        return null;
    }

    private static MerchantCardEntry CreateShopCardEntry(Player player)
    {
        var rng = player.PlayerRng.Shops;
        var characterSlots = ShopCharacterCardTypes.Length;
        var colorlessSlots = ShopColorlessCardRarities.Length;
        var slot = rng.NextInt(characterSlots + colorlessSlots);
        var inventory = NMerchantRoom.Instance?.Inventory?.Inventory;

        MerchantCardEntry entry;
        if (slot < characterSlots)
        {
            var type = ShopCharacterCardTypes[slot];
            var pool = player.Character.CardPool.GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint);
            entry = Sts2ApiCompat.CreateCardEntry(player, inventory, pool, type);
            Sts2ApiCompat.PopulateCardEntry(entry, inventory);
            if (rng.NextInt(characterSlots) == 0)
            {
                entry.SetOnSale();
            }
            Log.Info($"[BetterRewards] Prepared character {type} {entry.CreationResult?.Card.Rarity}: {entry.CreationResult?.Card.Id}");
        }
        else
        {
            var rarity = ShopColorlessCardRarities[slot - characterSlots];
            var pool = ModelDb.CardPool<ColorlessCardPool>().GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint);
            entry = Sts2ApiCompat.CreateCardEntry(player, inventory, pool, rarity);
            Sts2ApiCompat.PopulateCardEntry(entry, inventory);
            Log.Info($"[BetterRewards] Prepared colorless {rarity}: {entry.CreationResult?.Card.Id}");
        }

        return entry;
    }

    private enum RandomItemType { Relic, Card, Potion }

    private static RandomItemType RollItemType(Player player)
    {
        var total = ShopRelicSlotCount + ShopCardSlotCount + ShopPotionSlotCount;
        var roll = player.PlayerRng.Shops.NextInt(total);
        if (roll < ShopRelicSlotCount)
        {
            return RandomItemType.Relic;
        }

        if (roll < ShopRelicSlotCount + ShopCardSlotCount)
        {
            return RandomItemType.Card;
        }

        return RandomItemType.Potion;
    }

    private static void EnsureTooltipLocalization()
    {
        BetterRewardsLocalization.TryMerge();
    }

    private static ShopActionUi MakeIconAction(string id, Texture2D? iconTexture, Func<int> getCost, NMerchantInventory merchantInventory)
    {
        var root = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        root.AddThemeConstantOverride("separation", 4);

        var action = new TextureButton
        {
            MouseFilter = Control.MouseFilterEnum.Stop,
            FocusMode = Control.FocusModeEnum.All,
            CustomMinimumSize = new Vector2(ActionIconSize, ActionIconSize),
            PivotOffset = new Vector2(ActionIconSize * 0.5f, ActionIconSize * 0.5f),
            IgnoreTextureSize = true,
            StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
            TextureNormal = iconTexture,
        };

        // Extract gold icon texture and font from a live slot's Cost node, then build
        // our own small HBoxContainer — bypasses all Godot container scaling issues.
        var (goldTexture, costFont) = ExtractCostAssets(merchantInventory);

        var costRow = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
        };
        costRow.AddThemeConstantOverride("separation", 3);

        if (goldTexture != null)
        {
            var goldIcon = new TextureRect
            {
                Texture = goldTexture,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                CustomMinimumSize = new Vector2(20f, 20f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            costRow.AddChild(goldIcon);
        }

        var priceLabel = new Label
        {
            Text = getCost().ToString(),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (costFont != null)
        {
            priceLabel.AddThemeFontOverride("font", costFont);
        }
        priceLabel.AddThemeFontSizeOverride("font_size", 18);
        costRow.AddChild(priceLabel);

        var ui = new ShopActionUi(root, action, priceLabel, getCost);

        Tween? activeTween = null;
        var isHovered = false;
        var isFocused = false;

        void UpdateHighlight(bool highlighted)
        {
            activeTween?.Kill();
            activeTween = action.CreateTween();
            if (highlighted)
            {
                activeTween.TweenProperty(action, "scale", ShopHoverScale, 0.08)
                    .SetEase(Tween.EaseType.Out)
                    .SetTrans(Tween.TransitionType.Back);
                ShowHoverTip(action, id);
            }
            else
            {
                activeTween.TweenProperty(action, "scale", ShopNormalScale, 0.15)
                    .SetEase(Tween.EaseType.Out)
                    .SetTrans(Tween.TransitionType.Expo);
                HideHoverTip(action);
            }
        }

        action.MouseEntered += () =>
        {
            isHovered = true;
            UpdateHighlight(true);
        };
        action.MouseExited += () =>
        {
            isHovered = false;
            if (!isFocused)
            {
                UpdateHighlight(false);
            }
        };
        action.FocusEntered += () =>
        {
            isFocused = true;
            UpdateHighlight(true);
        };
        action.FocusExited += () =>
        {
            isFocused = false;
            if (!isHovered)
            {
                UpdateHighlight(false);
            }
        };
        action.GuiInput += (@event) =>
        {
            if (!action.Disabled
                && @event is not InputEventMouse
                && !@event.IsEcho()
                && (@event.IsActionPressed(MegaInput.select) || @event.IsActionPressed(MegaInput.confirm)))
            {
                ui.OnPressed?.Invoke();
                action.AcceptEvent();
            }
        };
        action.Pressed += () =>
        {
            ui.OnPressed?.Invoke();
        };

        root.AddChild(action);
        root.AddChild(costRow);

        return ui;
    }

    private static void WireButtonGroupFocus(ShopActionUi[] buttons)
    {
        if (buttons.Length == 0)
        {
            return;
        }

        for (var i = 0; i < buttons.Length; i++)
        {
            var current = buttons[i].ActionRoot;
            if (!GodotObject.IsInstanceValid(current) || !current.IsInsideTree())
            {
                continue;
            }

            var prev = buttons[(i - 1 + buttons.Length) % buttons.Length].ActionRoot;
            var next = buttons[(i + 1) % buttons.Length].ActionRoot;
            if (GodotObject.IsInstanceValid(prev) && prev.IsInsideTree())
            {
                var prevPath = prev.GetPath();
                current.FocusNeighborTop = prevPath;
                current.FocusPrevious = prevPath;
            }

            if (GodotObject.IsInstanceValid(next) && next.IsInsideTree())
            {
                var nextPath = next.GetPath();
                current.FocusNeighborBottom = nextPath;
                current.FocusNext = nextPath;
            }

            current.FocusNeighborLeft = current.GetPath();
        }
    }

    private static void WireShopFocusNeighbors(NMerchantInventory merchantInventory, ShopActionUi[]? buttons)
    {
        if (!GodotObject.IsInstanceValid(merchantInventory) || !merchantInventory.IsInsideTree()
            || buttons == null || buttons.Length == 0)
        {
            return;
        }

        var actionControls = buttons
            .Select(static b => b.ActionRoot)
            .Where(static c => GodotObject.IsInstanceValid(c) && c.IsInsideTree())
            .ToArray();
        if (actionControls.Length == 0)
        {
            return;
        }

        WireButtonGroupFocus(buttons);

        var shopControls = new List<Control>();
        foreach (var slot in merchantInventory.GetAllSlots())
        {
            if (slot is Control c && GodotObject.IsInstanceValid(c) && c.IsInsideTree()
                && c.Visible && c.IsVisibleInTree() && c.FocusMode != Control.FocusModeEnum.None)
            {
                shopControls.Add(c);
            }
        }

        var cardRemovalNode = merchantInventory.GetNodeOrNull<NMerchantCardRemoval>("%MerchantCardRemoval");
        if (cardRemovalNode is Control cr && GodotObject.IsInstanceValid(cr) && cr.IsInsideTree()
            && cr.Visible && cr.IsVisibleInTree() && cr.FocusMode != Control.FocusModeEnum.None
            && !shopControls.Contains(cr))
        {
            shopControls.Add(cr);
        }

        if (shopControls.Count == 0)
        {
            return;
        }

        foreach (var btn in actionControls)
        {
            var btnCenter = GetControlCenter(btn);
            Control? bestRight = null;
            var bestScore = float.MaxValue;

            foreach (var candidate in shopControls)
            {
                var candidateCenter = GetControlCenter(candidate);
                if (candidateCenter.X <= btnCenter.X)
                {
                    continue;
                }

                var score = MathF.Abs(candidateCenter.Y - btnCenter.Y) * 2f + (candidateCenter.X - btnCenter.X);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestRight = candidate;
                }
            }

            if (bestRight == null)
            {
                foreach (var candidate in shopControls)
                {
                    var candidateCenter = GetControlCenter(candidate);
                    var score = MathF.Abs(candidateCenter.Y - btnCenter.Y) * 2f + MathF.Abs(candidateCenter.X - btnCenter.X);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestRight = candidate;
                    }
                }
            }

            if (bestRight != null)
            {
                btn.FocusNeighborRight = bestRight.GetPath();
            }
        }

        foreach (var candidate in shopControls)
        {
            var candidateCenter = GetControlCenter(candidate);
            var rowTolerance = MathF.Max(candidate.Size.Y, 60f);
            var hasLeftSibling = shopControls.Any(other =>
            {
                if (ReferenceEquals(other, candidate))
                {
                    return false;
                }

                var otherCenter = GetControlCenter(other);
                return otherCenter.X < candidateCenter.X - 20f
                    && MathF.Abs(otherCenter.Y - candidateCenter.Y) < rowTolerance;
            });

            if (hasLeftSibling)
            {
                continue;
            }

            Control? closestBtn = null;
            var bestYDist = float.MaxValue;
            foreach (var btn in actionControls)
            {
                var dist = MathF.Abs(GetControlCenter(btn).Y - candidateCenter.Y);
                if (dist < bestYDist)
                {
                    bestYDist = dist;
                    closestBtn = btn;
                }
            }

            if (closestBtn != null)
            {
                candidate.FocusNeighborLeft = closestBtn.GetPath();
            }
        }
    }

    private static Vector2 GetControlCenter(Control control)
    {
        var rect = control.GetGlobalRect();
        return rect.Position + rect.Size * 0.5f;
    }

    private static void ShowHoverTip(Control owner, string id)
    {
        NHoverTipSet.Remove(owner);
        var tip = new HoverTip(
            new LocString(LocTableName, $"{id}.title"),
            new LocString(LocTableName, $"{id}.description"));
        var tipSet = NHoverTipSet.CreateAndShow(owner, tip);
        if (tipSet != null)
        {
            tipSet.GlobalPosition = owner.GlobalPosition + new Vector2(ActionIconSize + 8f, -40f);
        }
    }

    private static void HideHoverTip(Control owner)
    {
        NHoverTipSet.Remove(owner);
    }

    private static (Texture2D? goldTexture, Font? font) ExtractCostAssets(NMerchantInventory merchantInventory)
    {
        Texture2D? goldTexture = null;
        Font? font = null;

        // Look in the card removal node and all slots for the Cost subtree.
        var candidates = new List<Node?> { merchantInventory.GetNodeOrNull<NMerchantCardRemoval>("%MerchantCardRemoval") };
        candidates.AddRange(merchantInventory.GetAllSlots().Cast<Node?>());

        foreach (var candidate in candidates)
        {
            if (candidate == null) continue;

            // Find first TextureRect anywhere in the subtree as the gold icon.
            if (goldTexture == null)
            {
                goldTexture = FindFirstTextureRect(candidate)?.Texture;
            }

            // Find the MegaLabel for the font.
            if (font == null)
            {
                var megaLabel = FindFirstMegaLabel(candidate);
                if (megaLabel != null)
                {
                    font = megaLabel.GetThemeFont("font");
                }
            }

            if (goldTexture != null && font != null) break;
        }

        return (goldTexture, font);
    }

    private static TextureRect? FindFirstTextureRect(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is TextureRect rect && rect.Texture != null)
            {
                return rect;
            }

            var found = FindFirstTextureRect(child);
            if (found != null) return found;
        }

        return null;
    }

    private static MegaLabel? FindFirstMegaLabel(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MegaLabel label)
            {
                return label;
            }

            var found = FindFirstMegaLabel(child);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static void SetCost(ShopActionUi ui)
    {
        var cost = ui.GetCost();
        if (ui.PriceLabel != null)
        {
            ui.PriceLabel.Text = cost.ToString();
            ui.PriceLabel.Modulate = HasEnoughGold(cost) ? StsColors.cream : StsColors.red;
        }
    }

    /// <summary>
    /// True when the local player can afford the given price, which is what colours the label.
    /// </summary>
    private static bool HasEnoughGold(int cost)
    {
        var player = GetLocalPlayer();
        return player != null && player.Gold >= cost;
    }

    private static Texture2D? LoadEmbeddedPngTexture(string resourceName)
    {
        try
        {
            var assembly = typeof(BetterRewardsShopButtonsFeature).Assembly;
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream == null)
            {
                Log.Warn($"[BetterRewards] Missing embedded icon resource: {resourceName}");
                return null;
            }

            var bytes = new byte[stream.Length];
            var read = stream.Read(bytes, 0, bytes.Length);
            if (read != bytes.Length)
            {
                Log.Warn($"[BetterRewards] Could not read full icon resource: {resourceName}");
                return null;
            }

            var image = new Image();
            if (image.LoadPngFromBuffer(bytes) != Error.Ok)
            {
                Log.Warn($"[BetterRewards] Could not decode icon resource: {resourceName}");
                return null;
            }

            return ImageTexture.CreateFromImage(image);
        }
        catch (Exception ex)
        {
            Log.Warn($"[BetterRewards] Failed loading icon resource {resourceName}: {ex.Message}");
            return null;
        }
    }

    private sealed class PreparedItemOffer
    {
        private PreparedItemOffer(RandomItemType type, MerchantRelicEntry? relic, MerchantCardEntry? card, MerchantPotionEntry? potion)
        {
            Type = type;
            Relic = relic;
            Card = card;
            Potion = potion;
        }

        public RandomItemType Type { get; }

        public MerchantRelicEntry? Relic { get; }

        public MerchantCardEntry? Card { get; }

        public MerchantPotionEntry? Potion { get; }

        public bool IsReady => Type switch
        {
            RandomItemType.Relic => Relic?.IsStocked == true,
            RandomItemType.Card => Card?.IsStocked == true,
            RandomItemType.Potion => Potion?.IsStocked == true,
            _ => false,
        };

        public static PreparedItemOffer FromRelic(MerchantRelicEntry entry) => new(RandomItemType.Relic, entry, null, null);

        public static PreparedItemOffer FromCard(MerchantCardEntry entry) => new(RandomItemType.Card, null, entry, null);

        public static PreparedItemOffer FromPotion(MerchantPotionEntry entry) => new(RandomItemType.Potion, null, null, entry);
    }

    private sealed class ShopActionUi
    {
        public ShopActionUi(VBoxContainer root, TextureButton actionRoot, Label? priceLabel, Func<int> getCost)
        {
            Root = root;
            ActionRoot = actionRoot;
            PriceLabel = priceLabel;
            GetCost = getCost;
        }

        public VBoxContainer Root { get; }

        public TextureButton ActionRoot { get; }

        public Label? PriceLabel { get; }

        public Func<int> GetCost { get; }

        public Action? OnPressed { get; set; }
    }
}
