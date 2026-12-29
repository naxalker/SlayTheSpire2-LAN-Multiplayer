using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Platform.Steam;
using MegaCrit.Sts2.Core.Runs;

namespace LanMultiplayer;

public static class Lan
{
    /// <summary>The game was really started with -fastmp (developer launch option).</summary>
    public static bool LaunchedWithFastMp;

    /// <summary>The player pressed one of the LAN buttons in the multiplayer menu.</summary>
    public static bool MenuActive;

    public static bool IsLan(INetGameService? net) =>
        net is { Platform: PlatformType.None, Type: NetGameType.Host or NetGameType.Client };

    /// <summary>True when multiplayer saves and scores belong to a LAN game, not to a Steam one.</summary>
    public static bool IsActive => RunManager.Instance.IsInProgress
        ? IsLan(RunManager.Instance.NetService)
        : MenuActive || !SteamInitializer.Initialized;

    public static bool IsPortFree(ushort port)
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>IPv4 addresses of this PC; home network ranges go first, VPN ranges after them.</summary>
    public static List<string> LocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString())
                .Where(a => !a.StartsWith("169.254."))
                .Distinct()
                .OrderByDescending(a => a.StartsWith("192.168."))
                .ThenByDescending(a => a.StartsWith("10."))
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    /// <summary>Parses "host" or "host:port". The host may be an IPv4 address or a computer name.</summary>
    public static bool TryParseAddress(string text, out string host, out ushort port)
    {
        text = text.Trim();
        host = text;
        port = LanConfig.DefaultPort;
        var colon = text.LastIndexOf(':');
        if (colon >= 0)
        {
            host = text[..colon];
            if (!ushort.TryParse(text[(colon + 1)..], out port) || port == 0)
                return false;
        }

        return Uri.CheckHostName(host) is UriHostNameType.IPv4 or UriHostNameType.Dns;
    }

    public static async Task<string?> Resolve(string host)
    {
        if (IPAddress.TryParse(host, out _))
            return host;
        try
        {
            var found = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork);
            return found.FirstOrDefault()?.ToString();
        }
        catch (SocketException)
        {
            return null;
        }
    }

    public static string Text(string en, string ru) => LocManager.Instance?.Language == "rus" ? ru : en;
}
