using System;

namespace BingBongWarning;

/// <summary>The player's options. Both default on; ModConfig (if installed) can change them in Settings → Mods.</summary>
internal static class Settings
{
    private static bool _showTags = true;
    private static bool _showMascot = true;

    /// <summary>Raised after any option changes, so cards already on screen can update.</summary>
    public static event Action? Changed;

    /// <summary>The "×2" tag on each card.</summary>
    public static bool ShowTags
    {
        get => _showTags;
        set { if (_showTags == value) return; _showTags = value; Changed?.Invoke(); }
    }

    /// <summary>Bing Bong popping up and bouncing above hovered cards (and riding the shop hand).</summary>
    public static bool ShowMascot
    {
        get => _showMascot;
        set { if (_showMascot == value) return; _showMascot = value; Changed?.Invoke(); }
    }
}
