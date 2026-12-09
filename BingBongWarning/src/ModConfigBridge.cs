using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Logging;

namespace BingBongWarning;

/// <summary>
/// Optional integration with the ModConfig mod (https://github.com/xhyrzldf/ModConfig-STS2, MIT), which adds a
/// Mods tab to the game's Settings. Everything goes through reflection, so there is no DLL reference: without
/// ModConfig installed, this does nothing and the options stay at their defaults (both on).
/// ModConfig saves the values itself, to user://ModConfig/BingBongWarning.json.
/// </summary>
internal static class ModConfigBridge
{
    private const string ConfigId = ModEntry.ModId;
    private const string DisplayName = "Bing Bong Reminder";
    private const string KeyTags = "showX2";
    private const string KeyMascot = "showBingBong";

    private static Type? _api, _entry, _configType;

    /// <summary>Call from Initialize(). Waits two frames: ModConfig may load after this mod.</summary>
    public static void DeferredRegister()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        int frames = 0;
        Action? tick = null;
        tick = () =>
        {
            if (++frames < 2) return;
            tree.ProcessFrame -= tick;
            TryRegister();
        };
        tree.ProcessFrame += tick;
    }

    private static void TryRegister()
    {
        try
        {
            var types = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
                .ToArray();
            _api = types.FirstOrDefault(t => t.FullName == "ModConfig.ModConfigApi");
            _entry = types.FirstOrDefault(t => t.FullName == "ModConfig.ConfigEntry");
            _configType = types.FirstOrDefault(t => t.FullName == "ModConfig.ConfigType");
            if (_api == null || _entry == null || _configType == null)
            {
                Log.Info($"[{ModEntry.ModId}] ModConfig not installed: options stay on", 0);
                return;
            }

            var entries = Array.CreateInstance(_entry, 2);
            entries.SetValue(Toggle(KeyTags, "Show ×2 tag on cards",
                "Put a ×2 tag on each card Bing Bong would copy.", v => Settings.ShowTags = v), 0);
            entries.SetValue(Toggle(KeyMascot, "Show bouncing Bing Bong",
                "Bing Bong pops up and bounces above the card you hover, and rides the merchant's hand in the shop.",
                v => Settings.ShowMascot = v), 1);

            var register = _api.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.Name == "Register")
                .OrderByDescending(m => m.GetParameters().Length)
                .First();
            object[] args = register.GetParameters().Length == 4
                ? new object[] { ConfigId, DisplayName, new Dictionary<string, string> { ["en"] = DisplayName }, entries }
                : new object[] { ConfigId, DisplayName, entries };
            register.Invoke(null, args);

            // ModConfig loads saved values on Register but doesn't call OnChanged for them: read them now.
            Settings.ShowTags = GetBool(KeyTags, true);
            Settings.ShowMascot = GetBool(KeyMascot, true);
            Log.Info($"[{ModEntry.ModId}] ModConfig options: ×2 tags {(Settings.ShowTags ? "on" : "off")}, " +
                     $"Bing Bong {(Settings.ShowMascot ? "on" : "off")}", 0);
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] ModConfig registration failed (options stay as they are): {ex.Message}", 0);
        }
    }

    private static object Toggle(string key, string label, string description, Action<bool> onChanged)
    {
        var e = Activator.CreateInstance(_entry!)!;
        Set(e, "Key", key);
        Set(e, "Label", label);
        Set(e, "Labels", new Dictionary<string, string> { ["en"] = label });
        Set(e, "Type", Enum.Parse(_configType!, "Toggle"));
        Set(e, "DefaultValue", (object)true);
        Set(e, "Description", description);
        Set(e, "Descriptions", new Dictionary<string, string> { ["en"] = description });
        Set(e, "OnChanged", new Action<object>(v =>
        {
            try { onChanged(Convert.ToBoolean(v)); }
            catch (Exception ex) { Log.Warn($"[{ModEntry.ModId}] option {key} change failed: {ex.Message}", 0); }
        }));
        return e;
    }

    private static bool GetBool(string key, bool fallback)
    {
        try
        {
            var v = _api!.GetMethod("GetValue", BindingFlags.Public | BindingFlags.Static)!
                .MakeGenericMethod(typeof(bool))
                .Invoke(null, new object[] { ConfigId, key });
            return v is bool b ? b : fallback;
        }
        catch { return fallback; }
    }

    private static void Set(object obj, string name, object value) => obj.GetType().GetProperty(name)?.SetValue(obj, value);
}
