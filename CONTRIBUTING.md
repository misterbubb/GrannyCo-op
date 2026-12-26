# Contributing

Bug reports and pull requests are welcome. For bigger changes, please open an issue first.

## Building

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download) and a copy of Granny with BepInEx installed (see the [README](README.md)). Start the game once, because BepInEx generates the assemblies the project references on first launch.

```
dotnet build -c Release -p:GameDir="C:\Path\To\Granny"
```

Add `-p:Deploy=true` to copy the result into the game's plugin folder. There are no NuGet packages to restore.

## Code layout

| Folder | Contents |
| --- | --- |
| `src/Net` | Steam and UDP transports, sessions, messages |
| `src/World` | Syncing objects, doors, items and physics |
| `src/Players` | Teammates, held items, spectating |
| `src/Enemies` | Granny and the other enemies |
| `src/Game` | Days, exits and round flow |
| `src/Versus` | Granny mode |
| `src/Lobby` | Lobby scene, house rules, intro |
| `src/Voice` | Voice chat |
| `src/UI` | Menu and HUD |
| `src/Patches` | Harmony patches |

Clients connect to the host, who relays all messages. Each enemy is simulated on one player's machine and synced to the others. If you change the format of any message, raise `ProtocolVersion` in `src/Net/Session.cs`.

## Testing on one PC

1. Start Granny from Steam and host a game.
2. Copy `tools/second-copy.bat` into the game folder and run it. It opens a second, windowed copy.
3. Join `127.0.0.1` with **Play by IP address**.

The mod logs to `BepInEx/GrannyCoop.log`.
