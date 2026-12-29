using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Platform.Null;

namespace LanMultiplayer;

/// <summary>
/// Client to host: own name. Host to clients: everybody's names.
/// The client sends it right before its join request, so names always arrive before the lobby is drawn.
/// </summary>
public struct LanPlayerNamesMessage : INetMessage
{
    private const int MaxEntries = 64;

    public Dictionary<ulong, string>? names;

    public bool ShouldBroadcast => false;
    public NetTransferMode Mode => NetTransferMode.Reliable;
    public LogLevel LogLevel => LogLevel.Debug;
    public bool ShouldBuffer => false;

    public void Serialize(PacketWriter writer)
    {
        writer.WriteInt(names?.Count ?? 0);
        foreach (var (id, name) in names ?? [])
        {
            writer.WriteULong(id);
            writer.WriteString(name);
        }
    }

    public void Deserialize(PacketReader reader)
    {
        names = new Dictionary<ulong, string>();
        var count = reader.ReadInt();
        if (count is < 0 or > MaxEntries)
            throw new InvalidDataException($"Bad player name count {count}");
        for (var i = 0; i < count; i++)
        {
            var id = reader.ReadULong();
            names[id] = LanConfig.CleanName(reader.ReadString());
        }
    }
}

public static class PlayerNames
{
    private const ulong HostId = 1;

    /// <summary>Name of the host we joined; null while we are not a client.</summary>
    public static string? RemoteHostName;

    public static string Get(ulong id)
    {
        if (id == HostId)
            return RemoteHostName ?? LanConfig.LocalName;
        if (id == LanConfig.LocalId)
            return LanConfig.LocalName;
        return LanConfig.Current.KnownPlayers.TryGetValue(id, out var name) ? name : $"Player {id % 10000}";
    }

    public static void SetUpHost(NetHostGameService host)
    {
        RemoteHostName = null;
        host.RegisterMessageHandler<LanPlayerNamesMessage>((message, sender) =>
        {
            // A client may only name itself.
            if (message.names == null || !message.names.TryGetValue(sender, out var name) || name.Length == 0)
                return;
            Remember(sender, name);

            var ids = host.ConnectedPeers.Select(p => p.peerId).Append(HostId);
            var table = new LanPlayerNamesMessage { names = ids.ToDictionary(id => id, Get) };
            foreach (var peer in host.ConnectedPeers.ToList())
                host.SendMessage(table, peer.peerId);
        });
    }

    public static void SendToHost(INetClientGameService client)
    {
        client.RegisterMessageHandler<LanPlayerNamesMessage>((message, _) =>
        {
            foreach (var (id, name) in message.names ?? [])
            {
                if (name.Length == 0 || id == LanConfig.LocalId)
                    continue;
                if (id == HostId)
                    RemoteHostName = name;
                else
                    Remember(id, name);
            }
        });
        client.SendMessage(new LanPlayerNamesMessage
        {
            names = new Dictionary<ulong, string> { [client.NetId] = LanConfig.LocalName }
        });
    }

    private static void Remember(ulong id, string name)
    {
        var known = LanConfig.Current.KnownPlayers;
        if (known.TryGetValue(id, out var old) && old == name)
            return;
        known[id] = name;
        LanConfig.Save();
    }
}

[HarmonyPatch(typeof(NullPlatformUtilStrategy), nameof(NullPlatformUtilStrategy.GetPlayerName))]
internal static class GetPlayerNamePatch
{
    // mp_names.json is the game's own debug override: leave it alone if somebody uses it.
    private static bool Prefix(ulong playerId, List<NullMultiplayerName>? ____mpNames, ref string __result)
    {
        if (____mpNames != null)
            return true;
        __result = PlayerNames.Get(playerId);
        return false;
    }
}

[HarmonyPatch]
internal static class JoinRequestPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(JoinFlow), "AttemptJoin");
        yield return AccessTools.DeclaredMethod(typeof(JoinFlow), "AttemptLoadJoin");
    }

    private static void Prefix(JoinFlow __instance)
    {
        if (Lan.IsLan(__instance.NetService))
            PlayerNames.SendToHost(__instance.NetService);
    }
}
