# LAN Multiplayer for Slay the Spire 2

Play co-op over a local network by IP address. Up to 4 players.

![Two players in combat](screenshots/combat.png)

## Install

Extract the zip from Releases into `<game folder>/mods/`. Every player needs the mod and the same game version (made for 0.111.1).

## Play

- **Host:** Multiplayer → **LAN: Host**. Your IP address is shown at the top of the lobby.
- **Join:** Multiplayer → **Join** → enter the host's IP address on the right.
- **Continue a run:** the host clicks **LAN: Host from Save**, and the others join as usual.

If you cannot connect, allow the game in Windows Firewall on the host's computer.

![Join panel](screenshots/join.png)

## Build

```
dotnet build -c Release -p:GameDir="<game folder>"
```

## Credits

Inspired by [SlayTheSpire2.LAN.Multiplayer](https://github.com/kmyuhkyuk/SlayTheSpire2.LAN.Multiplayer) by kmyuhkyuk. Made with the help of AI. GPL-3.0.
