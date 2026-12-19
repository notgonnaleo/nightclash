# Nightclash Lab (`nclab`): several games with the mod on one PC

**Owner of:** how the C# project runs 2 to 6 game instances on one PC: how it works, the commands, the setup on a new PC, the plan.
Code: `Source/Nightclash.Lab` (exe `nclab`), run through `Source/Nightclash.Lab/nclab.cmd` (everything the lab needs lives in that folder: emulator in `gbe_fork/`, this PC's `lab.local.json`). Decided 2026-12-15 (Leonardo: an
official tool that Samuel can use too; name and C# console agreed in chat; the emulator is committed, DECISIONS 2026-12-15). It replaces
`Source/Nightclash.Mod/Launch2Instances.*`, `scripts/four-instances.ps1` and the Rust `nro`'s instance staging (`crates/nro/src/emu.rs`);
those stay until the first lab run passes, then go. Deep history (why each piece exists): [orchestrator/MULTI-INSTANCE.md](orchestrator/MULTI-INSTANCE.md).

Developer tool only: never shipped to players. The instances talk inside this PC only and never reach Steam.

## 1. How it works

An instance is the game running with a **fake Steam account**. Six pieces:

| Piece | What | Code |
|---|---|---|
| Instance folder | `<Root>\i<n>\game` looks like the game folder but costs almost no disk: files are hard links (one file, two names; needs the game's drive), folders are junctions. Real copies: `nightreign.exe` (each process needs its own path), `SeamlessCoop\` (the game's own `nrsc.dll` path crashes an instance at startup, 2026-12-07) and the emulator. Also `nightclash-lab.txt` (`<n> <steam id>`: the mod names its log `nightclash-i<n>-….log`) and next to it `nightclash.me3.toml` | `Stager.cs` |
| Steam emulator | gbe_fork's experimental `steamclient64.dll` (open source, LGPL-3.0), committed in `Source/Nightclash.Lab/gbe_fork/` (its README: release, hash) and checked by hash + `steam_settings\` written per instance: account `lab<n>`, Steam id, one LAN port per instance, LAN only (`disable_lan_only=0`), invites sent and accepted with no window. Lobbies, invites and peer-to-peer messages between instances all go through it | `Emulator.cs`, `Identities.cs` |
| Steam's registry key | `HKCU\Software\Valve\Steam\ActiveProcess` (`SteamClientDll64`, `pid`) is where the game looks for the running Steam. Pointed at the instance's emulator while it starts, put back once the game has loaded it. One key for the whole PC, so instances start one at a time. `pid` = explorer.exe, so `nclab` may exit `[HYPOTHESIS: steam_api only checks the pid is alive]` | `SteamKey.cs` |
| me3 profile | Per instance: that folder's `nrsc.dll`, then the mod (`Nightclash.Mod` Release publish), then `dist/csharp-gamedata`; launched with `--skip-steam-init` | `Stager.cs`, `Launcher.cs` |
| Two blockers | `SekiroMutex` (the game's "one copy only" lock) and me3's `DEARXAN_*` section (points into the first game's memory: the next game crashed in ntdll). Closed from outside in each running game | `GameHandles.cs` |
| Shared things | `GraphicsConfig.xml` (one file for all instances and the real game: saved as `.before-lab`, set to a 960x540 window, all LOW, put back by `restore` / `stop all`); saves per Steam id in `%APPDATA%\Nightreign\<id>\` (a character belongs to its id: a new id needs the new-game start once); Windows Firewall (one block-inbound rule per instance exe, so no prompt mid-run) | `Graphics.cs`, `Doctor.cs` |

Every change to the PC is noted in `<Root>\state.json` before it is made; the next command undoes what a crash left behind.

## 2. Commands

In VSCode: F5 on the launch profile **"Nightclash Lab (nclab)"** opens a cmd window with the prompt `nclab>` (type the commands below, `exit` closes it). From a terminal: `Source\Nightclash.Lab\nclab.cmd <command>`, or no command for the same prompt.

| Command | Does |
|---|---|
| `nclab setup [--game] [--root] [--me3] [--count n]` | Finds the game (Steam's library list) and me3, writes `Source/Nightclash.Lab/lab.local.json` (gitignored), makes folders 1..n (default 4), runs `doctor`. `start`, `add`, `stage` and `firewall` run it by themselves on first use |
| `nclab doctor` | Every requirement, one line each, with the fix |
| `nclab stage [n…]` | Makes or refreshes instance folders (follows a game update) |
| `nclab start <n> [--no-build] [--close-apps]` | Builds game data + mod, closes Steam, lab window settings, starts 1..n |
| `nclab add <k>` | k more instances next to the running ones (example: start 2, make the party, `add 2`) |
| `nclab stop [n\|all]`, `nclab list`, `nclab restore` | Close; show (pid, id, RAM, not responding); put the key and window settings back |
| `nclab firewall` | One block-inbound rule per instance (one administrator prompt) |

Steam ids: instances 1 to 6 = `76561199023125438` to `…443`. The first four have characters on Leonardo's PC.

## 3. A new PC (Samuel)

1. Game with Seamless Co-op, me3, .NET 10 SDK, the repository. 2. `nclab firewall` (once; it runs setup first if needed).
3. `nclab start 1`, play the new-game start, `nclab stop all`; the same for instances 2 to 4 (`nclab doctor` lists the ids with no character).
Needs about 4 to 7 GB of RAM per game.

## 4. State and plan

| Item | State |
|---|---|
| Phase 1: setup, doctor, stage, start, add, stop, list, restore, firewall; per-instance log name | **Built 2026-12-15**; `setup` ran on Leonardo's PC (folders equal to the old ones, emulator identical); no game started through it yet |
| Emulator in the repository | gbe_fork `release-2025_11_27`'s `steamclient_experimental/steamclient64.dll` is byte for byte the Nucleus build every lab run used (`A3D78CDA…`) `[VERIFIED: downloaded once and hashed, 2026-12-15]`; license text in `gbe_fork/` still to add (Leonardo) |
| `pid` = explorer.exe instead of a process that stays open | `[HYPOTHESIS]`, first lab run shows it |
| Phase 2: windows tiled on screen, `logs <n>` | Planned |
| Phase 3: scripted test steps (what `nro` did) | Only if it pays |

Known limit (2026-12-15): with four instances already running, an invite pulls all of them into one lobby (auto-accept), and leaving
that party crashed the game. A premade party plus randoms: `start 2`, invite, then `add 2`.
