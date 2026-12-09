using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace BingBongWarning;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public const string ModId = "BingBongWarning";
    public const string HarmonyId = "sts2mods.bingbongreminder";

    public static void Initialize()
    {
        new Harmony(HarmonyId).PatchAll(typeof(ModEntry).Assembly);
        ModConfigBridge.DeferredRegister(); // optional: options in Settings -> Mods when ModConfig is installed
        Log.Info($"[{ModId}] loaded", 0);
    }
}
