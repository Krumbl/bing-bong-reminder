using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;

namespace BingBongWarning;

/// <summary>True when the local player owns Bing Bong (every card added to the deck gets a copy).</summary>
internal static class BingBongCheck
{
    public static bool Applies(Player? owner)
    {
        if (owner == null) return false;
        try
        {
            return LocalContext.IsMe(owner) && owner.Relics.Any(r => r is BingBong);
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] relic check failed: {ex.Message}", 0);
            return false;
        }
    }

    /// <summary>The relic's big art (images/relics/bing_bong.png), falling back to the small relic-bar icon.</summary>
    public static Texture2D? Art(Player? owner)
    {
        try
        {
            var relic = owner?.Relics.OfType<BingBong>().FirstOrDefault();
            return relic?.BigIcon ?? relic?.Icon;
        }
        catch { return null; }
    }

    public static bool InCombat()
    {
        try { return CombatManager.Instance != null && CombatManager.Instance.IsInProgress; }
        catch { return false; }
    }
}

/// <summary>Combat card reward ("Choose a Card" after a fight). RefreshOptions runs from _Ready and on reroll.</summary>
[HarmonyPatch(typeof(NCardRewardSelectionScreen), nameof(NCardRewardSelectionScreen.RefreshOptions))]
internal static class CardRewardScreenPatch
{
    private static readonly AccessTools.FieldRef<NCardRewardSelectionScreen, Control> CardRow =
        AccessTools.FieldRefAccess<NCardRewardSelectionScreen, Control>("_cardRow");

    private static void Postfix(NCardRewardSelectionScreen __instance, IReadOnlyList<CardCreationResult> options)
    {
        try
        {
            var owner = options?.FirstOrDefault()?.Card?.Owner;
            if (!BingBongCheck.Applies(owner))
            {
                WarningUi.RemoveChips(CardRow(__instance));
                return;
            }
            WarningUi.AddChips(CardRow(__instance), BingBongCheck.Art(owner));
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] card reward patch failed: {ex}", 0);
        }
    }
}

/// <summary>Event / relic "choose a card" screens. Only outside combat: in combat the pick goes to your hand, not your deck.</summary>
[HarmonyPatch(typeof(NChooseACardSelectionScreen), nameof(NChooseACardSelectionScreen._Ready))]
internal static class ChooseACardScreenPatch
{
    private static readonly AccessTools.FieldRef<NChooseACardSelectionScreen, IReadOnlyList<CardModel>> Cards =
        AccessTools.FieldRefAccess<NChooseACardSelectionScreen, IReadOnlyList<CardModel>>("_cards");
    private static readonly AccessTools.FieldRef<NChooseACardSelectionScreen, Control> CardRow =
        AccessTools.FieldRefAccess<NChooseACardSelectionScreen, Control>("_cardRow");

    private static void Postfix(NChooseACardSelectionScreen __instance)
    {
        try
        {
            if (BingBongCheck.InCombat()) return;
            var owner = Cards(__instance)?.FirstOrDefault()?.Owner;
            if (!BingBongCheck.Applies(owner))
            {
                WarningUi.RemoveChips(CardRow(__instance));
                return;
            }
            WarningUi.AddChips(CardRow(__instance), BingBongCheck.Art(owner));
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] choose-a-card patch failed: {ex}", 0);
        }
    }
}

/// <summary>"Choose a pack" screen: every card in the chosen pack gets a copy, so each pack gets the ×2 tag.</summary>
[HarmonyPatch(typeof(NChooseABundleSelectionScreen), nameof(NChooseABundleSelectionScreen._Ready))]
internal static class ChooseABundleScreenPatch
{
    private static readonly AccessTools.FieldRef<NChooseABundleSelectionScreen, IReadOnlyList<IReadOnlyList<CardModel>>> Bundles =
        AccessTools.FieldRefAccess<NChooseABundleSelectionScreen, IReadOnlyList<IReadOnlyList<CardModel>>>("_bundles");
    private static readonly AccessTools.FieldRef<NChooseABundleSelectionScreen, Control> BundleRow =
        AccessTools.FieldRefAccess<NChooseABundleSelectionScreen, Control>("_bundleRow");

    private static void Postfix(NChooseABundleSelectionScreen __instance)
    {
        try
        {
            var owner = Bundles(__instance)?.FirstOrDefault()?.FirstOrDefault()?.Owner;
            if (BingBongCheck.InCombat() || !BingBongCheck.Applies(owner))
            {
                WarningUi.RemoveChips(BundleRow(__instance));
                return;
            }
            WarningUi.AddChips(BundleRow(__instance), BingBongCheck.Art(owner));
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] choose-a-pack patch failed: {ex}", 0);
        }
    }
}
