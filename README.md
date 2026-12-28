<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="Documentation/Brand/flame-dark.svg">
    <img src="Documentation/Brand/flame-light.svg" alt="Nightclash logo" width="140">
  </picture>
</p>

# NIGHTCLASH
Nightclash is a PVP and PVPVE mod for ELDEN RING NIGHTREIGN with new game modes as Arena and Battle Royale, lobbies up to 6 players including Solo/Duo and Trios setups, it includes it's own matchmaking system, weapons & items loadout manager and custom matches setup for private gaming sessions with friends.
You can start your gameplay with a fully unlocked game save or import your own steam save and test your relics, weapons and characters build ideas. 

## Playing
- You do not need to clone this repository to play the mod. All you need is just download the launcher at [nightclash.com](https://nightclash.com/) and it does everything for you.
- The mod today only includes the two new game modes. Expeditions, DOP and Everdark bosses are not included in this state of the build because of the current project scope.

## Core Depedency
The entire mod relies on ELDEN RING NIGHTREIGN Seamless Coop Mod by LukeYui, you must have this mod installed both for playing it with a stable version or for development purposes.

## Development Tools
| Tool | Used for | Version | Download | Documentation |
|---|---|---|---|---|
| .NET 10 SDK | Builds every project | 10.0 | [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/10.0) | [Guide](Documentation/Tools/dotnet-sdk.md) |
| Visual Studio Build Tools | The C++ linker (MSVC) that the mod's dll needs. Pick "Desktop development with C++" | 2026 | [visualstudio.microsoft.com](https://visualstudio.microsoft.com/downloads/) | [Guide](Documentation/Tools/visual-studio-build-tools.md) |
| me3 (ModEngine 3) | Starts the game with the mod and Seamless Co-op | 0.11.0 | [GitHub](https://github.com/garyttierney/me3/releases/tag/v0.11.0) | [Guide](Documentation/Tools/me3.md) |
| Seamless Co-op | The co-op mod Nightclash runs on, with the game on version 1.03.3 | 1.1.3 | [Nexus Mods](https://www.nexusmods.com/eldenringnightreign/mods/3?tab=files) | [Guide](Documentation/Tools/seamless-coop.md) |
| Smithbox | Nightclash.Tools and Nightclash.Gfx use its libraries to build the game data. Also a param and map editor | 3.0.0 | [GitHub](https://github.com/vawser/Smithbox/releases/tag/3.0.0) | [Guide](Documentation/Tools/smithbox.md) |
| ESDLang (esdtool) | Nightclash.Tools uses it to build the NPC dialogues (.esd) | 0.5.1 | [GitHub](https://github.com/thefifthmatt/ESDLang/releases/tag/v0.5.1) | [Guide](Documentation/Tools/esdlang.md) |
| PostgreSQL | The database of Nightclash.Server. Only needed to work on the server | 17 | [postgresql.org](https://www.postgresql.org/download/windows/) | [Guide](Documentation/Tools/postgresql.md) |
| Nuxe | Unpacks the original game files. Only use the unpack, never the option that changes the game's exe | 1.2.1 | [GitHub](https://github.com/JKAnderson/Nuxe/releases/tag/v1.2.1) | [Guide](Documentation/Tools/nuxe.md) |
| WitchyBND | Opens and repacks the game's file bundles by hand | 3.0.1.0 | [GitHub](https://github.com/ividyon/WitchyBND/releases) | [Guide](Documentation/Tools/witchybnd.md) |
| DarkScript3 | Reads and edits the event scripts (.emevd) by hand | 3.6.3 | [GitHub](https://github.com/AinTunez/DarkScript3/releases/tag/3.6.3) | [Guide](Documentation/Tools/darkscript3.md) |
| JPEXS FFDec | Reads and edits the menus and the HUD (.gfx) by hand | 26.4.0 | [GitHub](https://github.com/jindrapetrik/jpexs-decompiler/releases/tag/version26.4.0) | [Guide](Documentation/Tools/jpexs-ffdec.md) |

## Architecture
- Most projects in this repository use the [repository pattern](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design): only the repositories read and change data, and the other layers ask them for it.
- The code rules are in [CODE_GUIDELINES.md](/CODE_GUIDELINES.md).
- How we number versions is in [VERSION.md](/VERSION.md).

### How the project eco-system works
```mermaid
flowchart LR
    subgraph PC["Player's PC"]
        Launcher[Nightclash.Launcher]
        subgraph Game["The game (nightreign.exe)"]
            Mod[Nightclash.Mod] --> GameApi[Nightclash.GameApi]
        end
        subgraph Files["Folders"]
            LocalData[("%LOCALAPPDATA%\Nightclash")]
            GameFolder[("Game\Nightclash")]
            Saves[("%APPDATA%\Nightreign")]
        end
    end
    Launcher -->|settings, sign-in| LocalData
    Launcher -->|installs the mod| GameFolder
    Launcher -->|game saves| Saves
    Mod --->|loadouts| LocalData
    Mod --->|logs| GameFolder
    Tools[Nightclash.Tools] -->|game data files| Mod
    Gfx[Nightclash.Gfx] -->|menu files| Tools
    Editor[Nightclash.Editor] -->|screens in JSON| Gfx
    Mod <--->|"Steam API (ISteamNetworkingMessages)"| Others[The other players' mods]
    Mod --->|online status, matches, loadouts, player events| Server[Nightclash.Server]
    Launcher ---->|stable releases| GitHub[GitHub Releases]
    Launcher --->|sign-in, release list, betas| Server
    Web[Nightclash.Web] --->|launcher download| GitHub
    Web -->|sign-in, player count, player list| Server
    Tools -->|beta releases| Server
    Bot[Nightclash.Bot] -->|player count| Server
    Bot --> Discord
    Server -->|confirms the sign-ins| Steam
    Server --> Database[(PostgreSQL)]
```

- **The game is never edited on disk.** me3 loads Seamless Co-op, our dll and our modified game data when the game starts.
- **Seamless Co-op keeps the players in the same session.** Our mods only send small messages to each other, such as the kills for the killfeed, through [ISteamNetworkingMessages](https://partner.steamgames.com/doc/api/ISteamNetworkingMessages), the Steam API that carries data between players. It has nothing to do with the Steam chat.
- **A match does not depend on our server.** It keeps the history, the releases and the player count. When it is down, players can still play.
- **The stable releases are on GitHub.** The launcher downloads a stable from there and a beta from our server, and the site's download button gives the launcher from GitHub.
- **The launcher and the site sign in with Steam.** The server confirms every sign-in with Steam and never sees the password, by authenticating to Steam we can then let the player communicate with our own servers.

## Projects
| Project | Description | Documentation |
|---|---|---|
| Nightclash.Mod | The mod itself, a dll that me3 loads into the game: the Battle Royale, Arena and Free-for-All rules, matchmaking, custom rooms, loadouts and scoreboard | Not written yet |
| Nightclash.GameApi | The library that reads and changes the game's memory (players, inventory, menus, HUD). Only the mod uses it | Not written yet |
| Nightclash.Launcher | The players' desktop app: installs the mod, signs in with Steam and manages saves, loadouts and settings | [LAUNCHER.md](Source/Nightclash.Launcher/LAUNCHER.md) |
| Nightclash.Server | The API and its database: sign-in, releases, online players, matches and log uploads | [SERVER.md](Source/Nightclash.Server/SERVER.md) |
| Nightclash.Web | The site (Blazor WebAssembly): the landing page with the players online and the launcher download, the Steam sign-in and the admin's pages: who is online and in which mode, the matches and what happened in each, the list of players, each player's page to give beta or admin access, and the players' logs to download | Not written yet |
| Nightclash.Bot | The Discord bot that shows how many players are online | Not written yet |
| Nightclash.Shared | The models and enums that the other projects share | Not written yet |
| Nightclash.Gfx | Library that turns our UI files (`Nightclash.Shared/UI`, JSON) into the game's layout files |
| Nightclash.Editor | The drag-and-drop editor of our screens, a web page on your own PC ([how to use](.claude/UI_EDITOR.md)) |
| Nightclash.Tools | Command line tool that builds the mod's game data (dialogues, events, texts, params and menus) from the original game files, builds the releases and uploads the betas | Not written yet |
| Nightclash.Lab | Command line tool (`nclab`) that opens 2 to 6 copies of the game on one PC to test multiplayer. Never shipped to players | [LAB.md](.claude/LAB.md) |
| Nightclash.Mod.Tests | The unit tests of the mod's rules, which run without the game | [TESTS.md](TESTS.md) |

## Credits
Nightclash is mostly a one-person project, but it would not exist without the help of others and the work the community shares. Thank you!

**Developers**
- **[notgonnaleo](https://github.com/notgonnaleo)**: creator and project lead (game modes, matchmaking, launcher, server).
- **[SamuelFontes](https://github.com/SamuelFontes)**: contributor (loadouts, dev console).

**The mod runs on**
- [Seamless Co-op](https://www.nexusmods.com/eldenringnightreign/mods/3) by LukeYui: keeps the players in the same session.
- [me3](https://github.com/garyttierney/me3) by garyttierney: loads the mod into the game.

**The fully unlocked save**
- [The save on Nexus Mods](https://www.nexusmods.com/eldenringnightreign/mods/904), created by Iron Reich and uploaded by [ChadEnergyJames](https://www.nexusmods.com/eldenringnightreign/users/249574281): the save players can download and start with. It is not included in Nightclash.

**What we learned about the game from**
- [fromsoftware-rs](https://github.com/vswarte/fromsoftware-rs) by vswarte (Chain) and its contributors: how the game's data is organized in memory.
- [from-singleton](https://github.com/Dasaav-dsv/from-singleton) by Dasaav-dsv: how to find the game's main objects.
- [Paramdex](https://github.com/soulsmods/Paramdex) by the soulsmods community: the names of the game's params.
- The Cheat Engine tables by Hexinton and Matthew80: item IDs and the first memory leads.

**Tools**
- [Smithbox](https://github.com/vawser/Smithbox) by vawser, and the SoulsFormats library inside it, created by TKGP
- [Nuxe](https://github.com/JKAnderson/Nuxe) by TKGP (JKAnderson)
- [ESDLang](https://github.com/thefifthmatt/ESDLang) by thefifthmatt
- [DarkScript3](https://github.com/AinTunez/DarkScript3) by AinTunez and thefifthmatt
- [WitchyBND](https://github.com/ividyon/WitchyBND) by ividyon
- [JPEXS FFDec](https://github.com/jindrapetrik/jpexs-decompiler) by jindrapetrik
- [gbe_fork](https://github.com/Detanup01/gbe_fork) by Detanup01 (LGPL-3.0): only used by Nightclash.Lab for tests on one PC

**Libraries and fonts**
- [Avalonia](https://github.com/AvaloniaUI/Avalonia), [SkiaSharp](https://github.com/mono/SkiaSharp), [Dapper](https://github.com/DapperLib/Dapper), [Npgsql](https://github.com/npgsql/npgsql) and [NetCord](https://github.com/NetCordDev/NetCord)
- [Cormorant Garamond](https://github.com/CatharsisFonts/Cormorant) and [DM Sans](https://github.com/googlefonts/dm-fonts)

ELDEN RING NIGHTREIGN belongs to FromSoftware and Bandai Namco Entertainment. Nightclash is a fan project, with no connection to them or to the authors above.
