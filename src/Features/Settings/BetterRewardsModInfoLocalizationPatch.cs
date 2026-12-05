using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;
using MegaCrit.Sts2.addons.mega_text;

namespace BetterRewards.Features.Settings;

/// <summary>
/// The official mod list and details card read the unlocalized manifest name and description.
/// After the game fills those widgets, swap in the existing settings_ui translations.
/// </summary>
[HarmonyPatch(typeof(NModInfoContainer), nameof(NModInfoContainer.Fill))]
internal static class BetterRewardsModInfoLocalizationPatch
{
    internal const string FallbackTitle = "Better Rewards: Better Neow Options";
    internal const string FallbackDescription =
        "Adds an opening-ancient bargain where you can sacrifice HP for gold, then shop in a special store with reroll, random relics, and random items.";

    public static void Postfix(NModInfoContainer __instance, Mod mod)
    {
        try
        {
            if (!IsBetterRewards(mod))
            {
                return;
            }

            var title = __instance.GetNodeOrNull<MegaRichTextLabel>("ModTitle");
            if (title != null)
            {
                title.Text = ResolveTitle();
            }

            var label = __instance.GetNodeOrNull<MegaRichTextLabel>("ModDescription");
            if (label == null)
            {
                return;
            }

            var localized = ResolveDescription();
            var manifestDescription = mod.manifest?.description ?? "No description";
            if (label.Text.Contains(manifestDescription, StringComparison.Ordinal))
            {
                label.Text = label.Text.Replace(manifestDescription, localized, StringComparison.Ordinal);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[BetterRewards] Failed to localize the mod details card: {ex.Message}");
        }
    }

    internal static bool IsBetterRewards(Mod? mod) =>
        string.Equals(mod?.manifest?.id, "BetterRewards", StringComparison.Ordinal);

    internal static string ResolveTitle() =>
        ResolveLoc("BETTERREWARDS.mod_title", FallbackTitle);

    internal static string ResolveDescription() =>
        ResolveLoc("BETTERREWARDS.mod_desc", FallbackDescription);

    private static string ResolveLoc(string key, string fallback)
    {
        BetterRewardsLocalization.TryMerge();
        try
        {
            var text = new LocString(BetterRewardsLocalization.SettingsTable, key)
                .GetFormattedText();
            if (string.IsNullOrWhiteSpace(text) ||
                text.Contains(key, StringComparison.Ordinal))
            {
                return fallback;
            }

            return text;
        }
        catch
        {
            return fallback;
        }
    }
}

[HarmonyPatch(typeof(NModMenuRow), nameof(NModMenuRow._Ready))]
internal static class BetterRewardsModListNameLocalizationPatch
{
    public static void Postfix(NModMenuRow __instance)
    {
        try
        {
            if (!BetterRewardsModInfoLocalizationPatch.IsBetterRewards(__instance.Mod))
            {
                return;
            }

            var title = __instance.GetNodeOrNull<MegaRichTextLabel>("Title");
            if (title == null)
            {
                return;
            }

            title.Text = BetterRewardsModInfoLocalizationPatch.ResolveTitle();
        }
        catch (Exception ex)
        {
            Log.Warn($"[BetterRewards] Failed to localize the mod list name: {ex.Message}");
        }
    }
}
