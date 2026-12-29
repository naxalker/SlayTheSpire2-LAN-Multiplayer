# LAN Multiplayer for Slay the Spire 2

Play co-op over a local network by IP address, without Steam lobbies. A VPN such as Radmin VPN should work too.

- Up to 4 players (the game's own limit)
- Standard, daily and custom runs
- Save and continue; LAN runs have their own save file, separate from the Steam co-op save
- Custom player names
- English and Russian interface

Made for game version **0.111.1**. Game updates may break the mod.

![Two players in combat](screenshots/combat.png)

| Host lobby | Join panel |
| --- | --- |
| ![Lobby with the LAN address](screenshots/lobby.png) | ![LAN game panel](screenshots/join.png) |

## Install

Every player needs the mod and the same game version.

1. Download the zip from Releases.
2. Extract it into `<game folder>/mods/` (create the `mods` folder if it does not exist), so that you get `mods/LanMultiplayer/LanMultiplayer.dll`.
3. Start the game and allow mods if it asks.

The game keeps a separate profile for modded play, so your usual progress may not show up. It is not deleted.

## Host a game

1. Multiplayer → **LAN: Host** → choose a mode.
2. Your addresses are shown at the top of the lobby. Click one to copy it.
   - `192.168.x.x` is usually your home network.
   - `26.x.x.x` is Radmin VPN.
3. If Windows Firewall asks, allow access on both private and public networks. The game uses UDP port 33771.

## Join a game

Multiplayer → **Join** → enter your name and the host's IP address in the **LAN game** panel on the right → **Join**.

## Continue a run

The host clicks **LAN: Host from Save**, and the others join as usual. Only players who were in the run can join.

You cannot rejoin a run that is already in progress. If someone drops out, the host should return to the menu and load the save.

## Cannot connect?

- Check that both computers are on the same network: run `ipconfig` and compare the addresses.
- Turn off VPNs you are not using for the game.
- Avoid guest Wi-Fi, and turn off "AP isolation" / "client isolation" in the router.
- Allow the game in Windows Firewall and in your antivirus.

## Settings

`%APPDATA%\SlayTheSpire2\lan_multiplayer.json` stores the player name, `HostPort` and the last address.

- If the host changes the port, join with `192.168.0.10:port`.
- Do not change `PlayerId` or copy it to another player: saves use it to recognise players.

## Tested

Two players: lobby, map, combat, saving and loading, daily and custom modes, disconnects. Games with 3 or 4 players have not been tested yet.

If something breaks, open an issue and attach `godot.log` from both computers (`%APPDATA%\SlayTheSpire2\logs`). Logs may contain your IP address and Windows user name, so check them first.

## Build

Requires the .NET 9 SDK and an installed copy of the game (Windows).

```
dotnet build -c Release -p:GameDir="D:\SteamLibrary\steamapps\common\Slay the Spire 2"
```

The build also installs the mod into `<GameDir>\mods\LanMultiplayer`.

## Credits

Inspired by [SlayTheSpire2.LAN.Multiplayer](https://github.com/kmyuhkyuk/SlayTheSpire2.LAN.Multiplayer) by kmyuhkyuk, which targets older game versions. This is a new implementation, written with the help of AI (Claude).

Licensed under GPL-3.0. This is an unofficial fan mod, not affiliated with Mega Crit.
