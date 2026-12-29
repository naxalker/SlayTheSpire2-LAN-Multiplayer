using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Platform.Steam;
using Steamworks;

namespace LanMultiplayer;

/// <summary>Settings stored in %APPDATA%\SlayTheSpire2\lan_multiplayer.json.</summary>
public sealed class LanConfig
{
    public const ushort DefaultPort = 33771;
    public const int MaxNameLength = 24;
    private const string FilePath = "user://lan_multiplayer.json";

    public string? PlayerName { get; set; }
    public ushort HostPort { get; set; } = DefaultPort;
    public string LastAddress { get; set; } = "";

    /// <summary>
    /// Permanent ID of this player. Saved runs refer to players by ID, so it must never change.
    /// </summary>
    public ulong PlayerId { get; set; }

    /// <summary>Names of people we have played with, for saved runs and the run history.</summary>
    public Dictionary<ulong, string> KnownPlayers { get; set; } = new();

    public static LanConfig Current { get; private set; } = new();

    private static readonly ulong? IdOverride =
        CommandLineHelper.TryGetValue("clientId", out var raw) && ulong.TryParse(raw, out var id) ? id : null;

    /// <summary>PlayerId, or the --clientId launch argument (lets two copies run on one PC).</summary>
    public static ulong LocalId => IdOverride ?? Current.PlayerId;

    public static string LocalName
    {
        get
        {
            var name = CleanName(Current.PlayerName);
            if (name.Length == 0 && SteamInitializer.Initialized)
                name = CleanName(SteamFriends.GetPersonaName());
            return name.Length == 0 ? "Player" : name;
        }
    }

    public static string CleanName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length <= MaxNameLength ? clean : clean[..MaxNameLength].Trim();
    }

    public static void Load()
    {
        try
        {
            if (Godot.FileAccess.FileExists(FilePath))
                Current = JsonSerializer.Deserialize<LanConfig>(Godot.FileAccess.GetFileAsString(FilePath)) ?? new LanConfig();
        }
        catch (Exception e)
        {
            Log.Error($"[LanMultiplayer] Could not read settings, using defaults: {e}");
        }

        if (Current.HostPort == 0)
            Current.HostPort = DefaultPort;
        Current.KnownPlayers ??= new();
        if (Current.PlayerId <= 1) // 1 is always the host
        {
            Current.PlayerId = (ulong)Random.Shared.NextInt64(1_000_000, 1L << 53);
            Save();
        }
    }

    public static void Save()
    {
        try
        {
            using var file = Godot.FileAccess.Open(FilePath, Godot.FileAccess.ModeFlags.Write);
            if (file == null)
                throw new IOException(Godot.FileAccess.GetOpenError().ToString());
            file.StoreString(JsonSerializer.Serialize(Current, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping // readable Cyrillic names
            }));
        }
        catch (Exception e)
        {
            Log.Error($"[LanMultiplayer] Could not save settings: {e}");
        }
    }
}
