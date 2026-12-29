using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace LanMultiplayer;

[ModInitializer(nameof(Initialize))]
public static class Plugin
{
    public static void Initialize()
    {
        Lan.LaunchedWithFastMp = CommandLineHelper.HasArg("fastmp");
        LanConfig.Load();

        // Patch class by class: after a game update one broken patch must not take the others down,
        // and the log must say exactly which one it was.
        var harmony = new Harmony("LanMultiplayer");
        var failed = new List<string>();
        foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
        {
            if (type.GetCustomAttribute<HarmonyPatch>() == null)
                continue;
            try
            {
                harmony.CreateClassProcessor(type).Patch();
            }
            catch (Exception e)
            {
                failed.Add(type.Name);
                Log.Error($"[LanMultiplayer] Patch {type.Name} failed: {e}");
            }
        }

        if (failed.Count > 0)
            throw new InvalidOperationException(
                $"LanMultiplayer is not fully compatible with this game version. Failed: {string.Join(", ", failed)}");
        Log.Info($"[LanMultiplayer] Ready. Player ID {LanConfig.LocalId}, host port {LanConfig.Current.HostPort}");
    }
}
