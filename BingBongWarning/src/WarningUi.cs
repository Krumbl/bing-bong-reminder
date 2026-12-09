using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;

namespace BingBongWarning;

/// <summary>
/// Card decorations: a "×2" tag on a card's top-right corner, and the Bing Bong relic art, which pops up above the card
/// and hops while it is hovered or focused (hidden otherwise). Used on card rewards, packs, the shop and event previews.
/// Everything is plain Godot controls, added as the LAST children of the card's holder: they draw over that card but
/// under whatever the game draws later (keyword tooltips, card previews, other cards' hover). No .pck needed.
/// </summary>
internal static class WarningUi
{
    public const string ChipName = "BingBongChip";
    public const string MascotName = "BingBongMascot";

    // Tuning knobs (pixels, relative to the card's rectangle).
    private const float ChipInsetFromRight = 42f;
    private const float ChipOffsetTop = -22f;
    private const float MascotSize = 76f;
    private const float MascotGapAboveCard = 10f;
    private const float HopHeight = 14f;
    private const float WiggleRadians = 0.16f;

    private static readonly Color Gold = new(0.949f, 0.757f, 0.306f);
    private static readonly Color Dark = new(0.165f, 0.122f, 0.043f);

    /// <summary>What was added to one host, so it can be taken off again (signals included).</summary>
    private sealed class Decoration
    {
        public Control? Hover;
        public Control Chip = null!;
        public TextureRect? Mascot;
        public Vector2 Rest;
        public bool Dancing;      // always bouncing (event/loot preview cards), not hover-driven
        public Tween? Dance;
        public Callable? Enter, Exit;
    }

    private static readonly Dictionary<ulong, Decoration> Decorations = new();

    static WarningUi()
    {
        Settings.Changed += ApplySettings;
    }

    /// <summary>An option changed (ModConfig): update cards already on screen.</summary>
    private static void ApplySettings()
    {
        foreach (var deco in Decorations.Values)
        {
            if (GodotObject.IsInstanceValid(deco.Chip)) deco.Chip.Visible = Settings.ShowTags;
            if (deco.Mascot == null || !GodotObject.IsInstanceValid(deco.Mascot)) continue;
            if (!Settings.ShowMascot)
            {
                deco.Dance?.Kill();
                deco.Dance = null;
                deco.Mascot.Visible = false;
            }
            else if (deco.Dancing && !deco.Mascot.Visible)
            {
                deco.Dance = StartDance(deco.Mascot, deco.Rest, deco.Dance);
            }
        }
    }

    // ---------------------------------------------------------------- card rows (rewards, events, packs)

    /// <param name="row">The screen's card row or pack row; each child that is a card holder or pack is decorated.</param>
    /// <param name="art">Bing Bong's relic art from the game; the mascot is skipped if it's missing.</param>
    public static void AddChips(Control? row, Texture2D? art)
    {
        if (row == null) return;
        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(row)) return;
            foreach (var child in row.GetChildren())
            {
                if (child is Control host && TargetOf(child) is Control target)
                    Decorate(host, target, target, art, dancing: false);
            }
        }).CallDeferred();
    }

    /// <summary>Remove any decorations under a row (stale ones from pooled holders, or when Bing Bong isn't held).</summary>
    public static void RemoveChips(Control? row)
    {
        if (row == null || !GodotObject.IsInstanceValid(row)) return;
        foreach (var child in row.GetChildren())
            if (child is Control host && TargetOf(child) != null) Remove(host);
    }

    // ---------------------------------------------------------------- general

    /// <summary>
    /// Decorate one card. host: the node the decorations are added to (moves/scales with the card).
    /// rect: the control whose rectangle is the card. hover: the control whose hover/focus makes Bing Bong appear
    /// (null with dancing=true: Bing Bong shows and hops all the time, used on event preview cards).
    /// Card holders are pooled by the game, so everything is removed as soon as the host leaves the screen.
    /// </summary>
    public static void Decorate(Control host, Control rect, Control? hover, Texture2D? art, bool dancing)
    {
        if (!GodotObject.IsInstanceValid(host) || host.GetNodeOrNull(ChipName) != null) return;

        // Positions are worked out on the card's rectangle and converted into the host's space.
        var toHost = host.GetGlobalTransform().AffineInverse() * rect.GetGlobalTransform();
        Vector2 OnCard(float x, float y) => toHost * new Vector2(x, y);

        var chip = Pill("×2", 24, Dark, Gold, new Vector2(58, 40), 10);
        chip.Name = ChipName;
        chip.Visible = Settings.ShowTags; // kept (hidden) when off, so turning it back on shows it
        chip.Position = OnCard(Math.Max(0, rect.Size.X - ChipInsetFromRight), ChipOffsetTop);
        host.AddChild(chip);

        var deco = new Decoration { Hover = hover, Chip = chip };
        if (art != null)
        {
            var mascot = new TextureRect
            {
                Name = MascotName,
                Texture = art,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = new Vector2(MascotSize, MascotSize),
                PivotOffset = new Vector2(MascotSize / 2f, MascotSize), // wiggle from its feet
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
            var rest = OnCard((rect.Size.X - MascotSize) / 2f, -MascotSize - MascotGapAboveCard);
            mascot.Position = rest;
            host.AddChild(mascot);
            deco.Mascot = mascot;
            deco.Rest = rest;
            deco.Dancing = dancing;

            if (dancing)
            {
                if (Settings.ShowMascot) deco.Dance = StartDance(mascot, rest, null);
            }
            else if (hover != null)
            {
                deco.Enter = Callable.From(() =>
                {
                    if (Settings.ShowMascot) deco.Dance = StartDance(mascot, rest, deco.Dance);
                });
                deco.Exit = Callable.From(() =>
                {
                    if (mascot.Visible) deco.Dance = StopDance(mascot, rest, deco.Dance);
                });
                hover.Connect(Control.SignalName.MouseEntered, deco.Enter.Value);
                hover.Connect(Control.SignalName.MouseExited, deco.Exit.Value);
                hover.Connect(Control.SignalName.FocusEntered, deco.Enter.Value);
                hover.Connect(Control.SignalName.FocusExited, deco.Exit.Value);
            }
        }

        Decorations[host.GetInstanceId()] = deco;
        host.Connect(Node.SignalName.TreeExiting, Callable.From(() => Remove(host)), (uint)GodotObject.ConnectFlags.OneShot);
    }

    /// <summary>Take this mod's decorations off a host (safe to call when there are none).</summary>
    public static void Remove(Control host)
    {
        if (!GodotObject.IsInstanceValid(host)) return;
        if (Decorations.Remove(host.GetInstanceId(), out var deco))
        {
            if (deco.Hover != null && GodotObject.IsInstanceValid(deco.Hover))
            {
                Disconnect(deco.Hover, Control.SignalName.MouseEntered, deco.Enter);
                Disconnect(deco.Hover, Control.SignalName.MouseExited, deco.Exit);
                Disconnect(deco.Hover, Control.SignalName.FocusEntered, deco.Enter);
                Disconnect(deco.Hover, Control.SignalName.FocusExited, deco.Exit);
            }
            Free(deco.Chip);
            if (deco.Mascot != null) Free(deco.Mascot);
        }
        // Belt and braces: anything left over by name.
        if (host.GetNodeOrNull(ChipName) is Node chip) Free(chip);
        if (host.GetNodeOrNull(MascotName) is Node mascot) Free(mascot);
    }

    // ---------------------------------------------------------------- animation

    internal static Tween StartDance(Control mascot, Vector2 rest, Tween? previous)
    {
        previous?.Kill();
        mascot.Position = rest;
        mascot.Rotation = 0;

        // Pop in: grow and fade from small/transparent, then start hopping.
        mascot.Visible = true;
        mascot.Scale = new Vector2(0.5f, 0.5f);
        mascot.Modulate = new Color(1, 1, 1, 0);
        var pop = mascot.CreateTween().SetParallel(true);
        pop.TweenProperty(mascot, "scale", Vector2.One, 0.16).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        pop.TweenProperty(mascot, "modulate:a", 1f, 0.12);

        var t = mascot.CreateTween().SetLoops();
        t.SetParallel(true);
        // Hop with a lean to one side...
        t.TweenProperty(mascot, "position:y", rest.Y - HopHeight, 0.18).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        t.TweenProperty(mascot, "rotation", -WiggleRadians, 0.18).SetTrans(Tween.TransitionType.Sine);
        t.Chain().TweenProperty(mascot, "position:y", rest.Y, 0.18).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        t.TweenProperty(mascot, "rotation", 0f, 0.18).SetTrans(Tween.TransitionType.Sine);
        // ...then hop with a lean to the other.
        t.Chain().TweenProperty(mascot, "position:y", rest.Y - HopHeight, 0.18).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        t.TweenProperty(mascot, "rotation", WiggleRadians, 0.18).SetTrans(Tween.TransitionType.Sine);
        t.Chain().TweenProperty(mascot, "position:y", rest.Y, 0.18).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        t.TweenProperty(mascot, "rotation", 0f, 0.18).SetTrans(Tween.TransitionType.Sine);
        return t;
    }

    internal static Tween? StopDance(Control mascot, Vector2 rest, Tween? dance)
    {
        dance?.Kill();
        if (!GodotObject.IsInstanceValid(mascot)) return null;
        // Pop out: shrink and fade, then hide.
        var settle = mascot.CreateTween().SetParallel(true);
        settle.TweenProperty(mascot, "position", rest, 0.12);
        settle.TweenProperty(mascot, "rotation", 0f, 0.12);
        settle.TweenProperty(mascot, "scale", new Vector2(0.5f, 0.5f), 0.12);
        settle.TweenProperty(mascot, "modulate:a", 0f, 0.12);
        settle.Chain().TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(mascot)) mascot.Visible = false; }));
        return settle; // kept so a quick re-hover cancels the pop-out before it hides the mascot
    }

    // ---------------------------------------------------------------- helpers

    private static Control? TargetOf(Node child) => child switch
    {
        NCardHolder holder => holder.Hitbox ?? (Control)holder,
        NCardBundle bundle => bundle.Hitbox ?? (Control)bundle,
        _ => null,
    };

    private static void Disconnect(Control target, StringName signal, Callable? callable)
    {
        if (callable.HasValue && target.IsConnected(signal, callable.Value)) target.Disconnect(signal, callable.Value);
    }

    private static void Free(Node node)
    {
        if (!GodotObject.IsInstanceValid(node)) return;
        node.GetParent()?.RemoveChild(node);
        node.QueueFree();
    }

    private static PanelContainer Pill(string text, int fontSize, Color fg, Color bg, Vector2 minSize, int radius)
    {
        var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = minSize };
        var style = new StyleBoxFlat { BgColor = bg, BorderColor = new Color(0, 0, 0, 0.6f) };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(radius);
        pill.AddThemeStyleboxOverride("panel", style);

        var label = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", fg);
        pill.AddChild(label);
        return pill;
    }
}
