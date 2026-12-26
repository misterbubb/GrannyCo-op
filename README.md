# Granny Co-op

Play [Granny](https://store.steampowered.com/app/962400/Granny/) on Steam with up to 4 players. Escape the house together, or let one of you play as Granny.

- Shared house: items, doors, traps and Granny herself are the same for everyone
- Granny mode: one player hunts the others
- Proximity voice chat, and Granny can hear you

## Install

1. In Steam, right-click Granny > **Manage** > **Browse local files**. This opens the game folder.
2. Download [BepInEx 6 (build 794)](https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip) and extract everything into the game folder, so that `winhttp.dll` is next to `Granny.exe`.
3. Download the mod from the [latest release](https://github.com/misterbubb/GrannyCo-op/releases/latest) and extract it into the game folder too.
4. Start Granny. The first start takes a minute or two and needs an internet connection.

To update, download the latest release and extract it over the old one.

Everyone needs the same version of the mod.

## Play

Click **Co-op** in the main menu. Host a game and invite your friends, or join a friend who is hosting. Without Steam friends, you can join by IP address (UDP port 27015).

To play as Granny, the host sets **Granny** to **Player** in the house rules.

| Key | Action |
| --- | --- |
| V (hold) | Talk |
| G | Hold out an item for a teammate |
| E | Take an offered item |

| As Granny | Action |
| --- | --- |
| Left click | Swing |
| E | Open doors, search hiding places |
| F (hold) | Set a trap |
| T | Taunt |

## Uninstall

Delete the folder `BepInEx/plugins/GrannyCoop`. To turn off BepInEx as well, delete `winhttp.dll`.

## Problems?

[Open an issue](https://github.com/misterbubb/GrannyCo-op/issues) and attach `GrannyCoop.log` and `LogOutput.log` from the `BepInEx` folder. Copy them before you start the game again, because each start overwrites them.

Want to help with the code? See [CONTRIBUTING.md](CONTRIBUTING.md).

---

Unofficial fan mod, not affiliated with DVloper. You need to own the game.
