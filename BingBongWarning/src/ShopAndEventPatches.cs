using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;

namespace BingBongWarning;

// ======================================================================== shop

/// <summary>Cards for sale: a bought card goes into your deck, so Bing Bong copies it.</summary>
internal static class ShopCards
{
    private static readonly AccessTools.FieldRef<NMerchantCard, Control> CardHolder =
        AccessTools.FieldRefAccess<NMerchantCard, Control>("_cardHolder");
    private static readonly AccessTools.FieldRef<NMerchantCard, NCard> CardNode =
        AccessTools.FieldRefAccess<NMerchantCard, NCard>("_cardNode");

    public static void Refresh(NMerchantCard slot)
    {
        try
        {
            var host = CardHolder(slot);
            if (host == null) return;
            var card = CardNode(slot);
            bool forSale = card != null && GodotObject.IsInstanceValid(card) && card.GetParent() == host;
            var owner = forSale ? card!.Model?.Owner : null; // the buyer: shop cards belong to the shopping player
            if (!forSale || !BingBongCheck.Applies(owner))
            {
                WarningUi.Remove(host);
                return;
            }
            // ×2 only: in the shop the merchant's hand comes down over the card, so Bing Bong rides the hand instead.
            Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(slot) && slot.Hitbox != null)
                    WarningUi.Decorate(host, slot.Hitbox, null, null, dancing: false);
            }).CallDeferred();
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] shop card patch failed: {ex}", 0);
        }
    }

    /// <summary>True when this slot is a card for sale that carries the ×2 tag.</summary>
    public static bool IsTagged(NMerchantCard slot)
    {
        try { var host = CardHolder(slot); return host != null && host.GetNodeOrNull(WarningUi.ChipName) != null; }
        catch { return false; }
    }

    public static Texture2D? ArtFor(NMerchantCard slot)
    {
        try { return BingBongCheck.Art(CardNode(slot)?.Model?.Owner); }
        catch { return null; }
    }

    public static void Clear(NMerchantCard slot)
    {
        try { var host = CardHolder(slot); if (host != null) WarningUi.Remove(host); }
        catch { /* cosmetic only */ }
    }
}

[HarmonyPatch(typeof(NMerchantCard), nameof(NMerchantCard.FillSlot))]
internal static class MerchantFillSlotPatch
{
    private static void Postfix(NMerchantCard __instance) => ShopCards.Refresh(__instance);
}

/// <summary>Runs every time the shop opens: picks up Bing Bong bought earlier, or removed since.</summary>
[HarmonyPatch(typeof(NMerchantCard), nameof(NMerchantCard.OnInventoryOpened))]
internal static class MerchantOpenedPatch
{
    private static void Postfix(NMerchantCard __instance) => ShopCards.Refresh(__instance);
}

/// <summary>The bought card flies off to your deck; take the tag off the now-empty slot.</summary>
[HarmonyPatch(typeof(NMerchantCard), "OnSuccessfulPurchase")]
internal static class MerchantPurchasePatch
{
    private static void Prefix(NMerchantCard __instance) => ShopCards.Clear(__instance);
}

/// <summary>
/// Bing Bong rides the merchant's hand while it points at a tagged card.
/// The game moves the hand sprite (NMerchantHand._parent) toward the hovered slot and tilts it by rotating a skeleton
/// bone ("rotate_me", NMerchantHand._bone). Bing Bong is a child of the sprite (so it draws on top of the hand) and is
/// re-placed every frame on a fixed point of that bone, so it stays on the same spot of the hand at every angle.
/// Visibility is also decided every frame from the hand's current target, so the order in which the game sends
/// "stop pointing at A" / "point at B" when you slide between cards doesn't matter.
/// </summary>
internal static class HandRider
{
    private const string RiderName = "BingBongRider";

    // Where the fingertip lands on the card it points at, as a fraction of the card's width/height
    // (measured from screenshots: about 62% across, 28% down).
    private const float FingertipAcross = 0.62f;
    private const float FingertipDown = 0.28f;
    // Where Bing Bong's feet go, in screen pixels from the fingertip: up the hand, onto its back.
    // Negative Y moves him up, positive X moves him right.
    private const float RideOffsetX = 10f;    // for a card on the left quarter of the screen
    private const float RideOffsetY = -120f;
    // The hand leans more the further right it reaches, so its back moves left of the fingertip:
    // shift him this many px left per screen width travelled to the right of the left quarter.
    private const float LeanShiftPerScreen = 240f;
    // Never let his feet go above this fraction of the screen height, so the top bar can't hide him.
    private const float MinFeetFraction = 0.19f;
    // Bottom-row cards: the hand stretches further, so its back sits lower. Move him down this many px.
    private const float LowerRowExtraY = 90f;
    private const float RiderSize = 76f;

    private static readonly AccessTools.FieldRef<NMerchantHand, Node2D> HandSprite =
        AccessTools.FieldRefAccess<NMerchantHand, Node2D>("_parent");
    private static readonly AccessTools.FieldRef<NMerchantHand, Control> HandTarget =
        AccessTools.FieldRefAccess<NMerchantHand, Control>("_targetNode");
    private static readonly AccessTools.FieldRef<NMerchantHand, Vector2> HandGoal =
        AccessTools.FieldRefAccess<NMerchantHand, Vector2>("_targetPos");

    private sealed class Rider
    {
        public NMerchantHand Hand = null!;
        public Node2D Sprite = null!;
        public Node2D Node = null!;
        public TextureRect Pic = null!;
        public NMerchantCard? Slot;      // the tagged card the hand points at (kept while the hand moves away)
        public Control? LoggedFor;
        public bool Riding;
        public Tween? Dance;
        public Action? Tick;
    }

    private static readonly Dictionary<ulong, Rider> Riders = new();
    private static readonly Vector2 Rest = new(-RiderSize / 2f, -RiderSize);

    /// <summary>Make sure this hand has a rider that updates every frame. Cheap to call repeatedly.</summary>
    public static void Ensure(NMerchantHand hand, Texture2D art)
    {
        var sprite = HandSprite(hand);
        if (sprite == null || !GodotObject.IsInstanceValid(sprite)) return;
        if (Riders.ContainsKey(hand.GetInstanceId())) return;

        var node = new Node2D { Name = RiderName };
        var pic = new TextureRect
        {
            Texture = art,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = new Vector2(RiderSize, RiderSize),
            PivotOffset = new Vector2(RiderSize / 2f, RiderSize), // wiggle from its feet
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            Position = Rest,
        };
        node.AddChild(pic);
        sprite.AddChild(node); // children draw after their parent: on top of the hand

        var rider = new Rider { Hand = hand, Sprite = sprite, Node = node, Pic = pic };
        var id = hand.GetInstanceId();
        Riders[id] = rider;

        var tree = sprite.GetTree();
        rider.Tick = () => Update(rider);
        tree.ProcessFrame += rider.Tick;
        node.TreeExiting += () =>
        {
            tree.ProcessFrame -= rider.Tick;
            Riders.Remove(id);
        };
        Update(rider);
    }

    private static void Update(Rider r)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(r.Hand) || !GodotObject.IsInstanceValid(r.Node)) return;

            // 1) Should Bing Bong be on the hand right now?
            var target = HandTarget(r.Hand);
            bool onTagged = target is NMerchantCard slot && GodotObject.IsInstanceValid(slot) && ShopCards.IsTagged(slot);
            if (onTagged) r.Slot = (NMerchantCard)target!;
            bool want = onTagged && Settings.ShowMascot;
            if (want && !r.Riding) { r.Riding = true; r.Dance = WarningUi.StartDance(r.Pic, Rest, r.Dance); }
            else if (!want && r.Riding) { r.Riding = false; r.Dance = WarningUi.StopDance(r.Pic, Rest, r.Dance); }

            // 2) Keep its size steady whatever the sprite's scale is.
            var s = r.Sprite.GlobalScale;
            r.Node.Scale = new Vector2(s.X == 0 ? 1 : 1 / Math.Abs(s.X), s.Y == 0 ? 1 : 1 / Math.Abs(s.Y));

            // 3) Follow the fingertip. The game steers the hand toward a goal point next to the card, with some lag
            //    and wobble; the fingertip is a fixed spot on the card plus that same lag and wobble.
            var slotNow = r.Slot;
            if (slotNow == null || !GodotObject.IsInstanceValid(slotNow) || slotNow.Hitbox == null) return;
            var card = slotNow.Hitbox.GetGlobalRect();
            var fingertip = card.Position + card.Size * new Vector2(FingertipAcross, FingertipDown)
                            + (r.Sprite.GlobalPosition - HandGoal(r.Hand));
            var view = r.Node.GetViewport().GetVisibleRect();
            float across = view.Size.X > 0 ? (card.GetCenter().X - view.Position.X) / view.Size.X : 0.5f;
            float down = view.Size.Y > 0 ? (card.GetCenter().Y - view.Position.Y) / view.Size.Y : 0f;
            var feet = fingertip + new Vector2(RideOffsetX - LeanShiftPerScreen * (across - 0.25f),
                                               RideOffsetY + (down > 0.5f ? LowerRowExtraY : 0f));
            feet.Y = Math.Max(feet.Y, view.Position.Y + view.Size.Y * MinFeetFraction);
            r.Node.GlobalPosition = feet;

            if (want && r.LoggedFor != target)
            {
                r.LoggedFor = target;
                Log.Info($"[{ModEntry.ModId}] hand rider: card {card}, hand at {r.Sprite.GlobalPosition}, goal {HandGoal(r.Hand)}, fingertip {fingertip}, feet {r.Node.GlobalPosition}", 0);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] hand rider update failed: {ex.Message}", 0);
            if (r.Tick != null && GodotObject.IsInstanceValid(r.Sprite)) r.Sprite.GetTree().ProcessFrame -= r.Tick;
        }
    }
}

/// <summary>Hooks the hand once it starts pointing; the rider then manages itself every frame.</summary>
[HarmonyPatch(typeof(NMerchantHand), nameof(NMerchantHand.PointAtTarget))]
internal static class MerchantHandPointPatch
{
    private static void Postfix(NMerchantHand __instance, Control target)
    {
        try
        {
            if (target is NMerchantCard slot && ShopCards.IsTagged(slot) && ShopCards.ArtFor(slot) is Texture2D art)
                HandRider.Ensure(__instance, art);
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] hand rider failed: {ex.Message}", 0);
        }
    }
}

// ======================================================================== events

/// <summary>Event options that put a card in your deck, e.g. "Add Decay to your Deck." Curses included.</summary>
internal static class EventOptions
{
    public const string MetaKey = "bing_bong_adds_card";

    // English words that mean the shown card is NOT being added (only checked when the text is English).
    private static readonly string[] NotAdding = { "remove", "transform", "upgrade", "enchant", "lose", "replace" };

    /// <summary>
    /// The game doesn't say what an option will do, so this reads its tooltip: an option that shows a card
    /// (a CardHoverTip, like Decay in "Capture the Wisp") adds that card, unless its text says remove/transform/upgrade.
    /// </summary>
    public static bool AddsCardToDeck(EventOption? option)
    {
        if (option == null || option.IsLocked || option.IsProceed) return false;
        var tips = option.HoverTips?.OfType<CardHoverTip>().ToList();
        if (tips == null || tips.Count == 0) return false;

        string text = "";
        try { text = option.Description?.GetFormattedText()?.ToLowerInvariant() ?? ""; } catch { /* text is a hint only */ }
        return !NotAdding.Any(text.Contains);
    }
}

[HarmonyPatch(typeof(NEventOptionButton), nameof(NEventOptionButton._Ready))]
internal static class EventOptionButtonPatch
{
    private static void Postfix(NEventOptionButton __instance)
    {
        try
        {
            if (!BingBongCheck.Applies(__instance.Event?.Owner)) return;
            if (!EventOptions.AddsCardToDeck(__instance.Option)) return;
            // No visible tag on the button itself: just remember it, so its preview card gets ×2 and Bing Bong.
            __instance.SetMeta(EventOptions.MetaKey, true);
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] event option patch failed: {ex}", 0);
        }
    }
}

/// <summary>Combat loot such as "Add Lantern Key to your deck." (a SpecialCardReward): Bing Bong copies it too.</summary>
[HarmonyPatch(typeof(NRewardButton), "Reload")]
internal static class RewardButtonPatch
{
    private static void Postfix(NRewardButton __instance)
    {
        try
        {
            var reward = __instance.Reward;
            if (reward is SpecialCardReward && BingBongCheck.Applies(reward.Player))
                __instance.SetMeta(EventOptions.MetaKey, true);
            else if (__instance.HasMeta(EventOptions.MetaKey))
                __instance.RemoveMeta(EventOptions.MetaKey);
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] reward button patch failed: {ex}", 0);
        }
    }
}

/// <summary>When such an option or reward shows its card preview, tag the preview card and put Bing Bong above it.</summary>
[HarmonyPatch(typeof(NHoverTipSet), nameof(NHoverTipSet.CreateAndShow),
    new[] { typeof(Control), typeof(IEnumerable<IHoverTip>), typeof(HoverTipAlignment) })]
internal static class EventOptionPreviewPatch
{
    private static readonly AccessTools.FieldRef<NHoverTipSet, NHoverTipCardContainer> CardContainer =
        AccessTools.FieldRefAccess<NHoverTipSet, NHoverTipCardContainer>("_cardHoverTipContainer");

    private static void Postfix(Control owner, NHoverTipSet __result)
    {
        try
        {
            if (__result == null || owner == null || !owner.HasMeta(EventOptions.MetaKey)) return;
            var player = owner switch
            {
                NEventOptionButton b => b.Event?.Owner,
                NRewardButton b => b.Reward?.Player,
                _ => null,
            };
            var container = CardContainer(__result);
            if (container == null) return;
            var art = BingBongCheck.Art(player);

            // The tooltip lays its cards out after this call; decorate once it has.
            Callable.From(() =>
            {
                if (!GodotObject.IsInstanceValid(container)) return;
                foreach (var child in container.GetChildren())
                {
                    if (child is Control tip && tip.Size.X > 1)
                        WarningUi.Decorate(tip, tip, null, art, dancing: true);
                }
            }).CallDeferred();
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] event preview patch failed: {ex}", 0);
        }
    }
}
