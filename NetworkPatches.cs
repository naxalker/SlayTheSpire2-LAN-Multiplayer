using MegaCrit.Sts2.Core.Saves;
using System.Collections;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Daily;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport.ENet;
using MegaCrit.Sts2.Core.Platform.Steam;
using MegaCrit.Sts2.Core.Saves.Managers;

namespace LanMultiplayer;

/// <summary>
/// The game can already host over ENet (plain UDP), but only when started with -fastmp or without Steam.
/// While a LAN button is active we answer "yes" to that check, so the game's own hosting code does the work.
/// </summary>
[HarmonyPatch(typeof(CommandLineHelper), nameof(CommandLineHelper.HasArg))]
internal static class FastMpPatch
{
    private static void Postfix(string key, ref bool __result)
    {
        if (key == "fastmp" && Lan.MenuActive && SteamInitializer.Initialized)
            __result = true;
    }
}

[HarmonyPatch(typeof(NetHostGameService), nameof(NetHostGameService.StartENetHost))]
internal static class StartENetHostPatch
{
    private static void Prefix(ref ushort port) => port = LanConfig.Current.HostPort;

    private static void Postfix(NetHostGameService __instance, ushort port, NetErrorInfo? __result)
    {
        // The game ignores this return value and would open a dead lobby.
        if (__result.HasValue)
            throw new InvalidOperationException($"Could not open UDP port {port}: {__result.Value.GetReason()}");
        Log.Info($"[LanMultiplayer] Hosting on UDP port {port}");
        PlayerNames.SetUpHost(__instance);
    }
}

/// <summary>
/// The game's ENet host ignores dropped connections: if a client crashes or loses the network,
/// everybody waits for them forever. Report such peers as disconnected.
/// </summary>
[HarmonyPatch(typeof(ENetHost), nameof(ENetHost.Update))]
internal static class DroppedClientPatch
{
    private static readonly MethodInfo HandleDisconnection =
        AccessTools.DeclaredMethod(typeof(ENetHost), "HandleClientDisconnection")
        ?? throw new MissingMethodException("ENetHost.HandleClientDisconnection");

    private static readonly FieldInfo PeerField =
        AccessTools.Field(HandleDisconnection.GetParameters()[0].ParameterType, "peer")
        ?? throw new MissingFieldException("ENetHost.ClientConnection.peer");

    private static void Postfix(ENetHost __instance, IList ____connectedPeers)
    {
        for (var i = ____connectedPeers.Count - 1; i >= 0; i--)
        {
            if (i >= ____connectedPeers.Count)
                continue;
            var connection = ____connectedPeers[i]!;
            var peer = (ENetPacketPeer)PeerField.GetValue(connection)!;
            if (peer.IsActive())
                continue;
            Log.Warn("[LanMultiplayer] A client dropped without saying goodbye");
            HandleDisconnection.Invoke(__instance, [connection, NetError.Timeout, true]);
        }
    }
}

/// <summary>LAN runs get their own save file, so they never replace a saved Steam co-op run.</summary>
[HarmonyPatch(typeof(RunSaveManager), "CurrentMultiplayerRunSavePath", MethodType.Getter)]
internal static class SavePathPatch
{
    private static void Postfix(ref string __result)
    {
        if (SaveOwnerPatch.SavingLanRun ?? Lan.IsActive)
            __result = __result.Replace(RunSaveManager.multiplayerRunSaveFileName, "current_run_lan_mp.save");
    }
}

/// <summary>
/// When a saved run is resumed, the game writes it again before the run is in progress and after the menu is gone.
/// So the file is chosen by the save itself: only the host of a LAN game has ID 1.
/// </summary>
[HarmonyPatch(typeof(RunSaveManager), nameof(RunSaveManager.SaveRun), typeof(SerializableRun), typeof(bool))]
internal static class SaveOwnerPatch
{
    public static bool? SavingLanRun;

    // The path is read before the first await, so the flag is only needed while the method itself is on the stack.
    private static void Prefix(SerializableRun save) => SavingLanRun = save.Players.Any(p => p.NetId == 1);

    private static void Finalizer() => SavingLanRun = null;
}

[HarmonyPatch(typeof(RunSaveManager), nameof(RunSaveManager.LoadAndCanonicalizeMultiplayerRunSave))]
internal static class LoadSavePatch
{
    private static void Prefix(ref ulong localPlayerId)
    {
        if (Lan.IsActive)
            localPlayerId = 1; // the save belongs to the host, whose ID in a LAN game is always 1
    }
}

/// <summary>LAN player IDs are not Steam IDs: never send them to the Steam daily leaderboard.</summary>
[HarmonyPatch(typeof(DailyRunUtility), nameof(DailyRunUtility.UploadScore))]
internal static class UploadScorePatch
{
    private static bool Prefix(ref Task __result)
    {
        if (!Lan.IsActive || !SteamInitializer.Initialized)
            return true;
        __result = Task.CompletedTask;
        return false;
    }
}
