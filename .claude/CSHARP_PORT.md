# C# rewrite of the mod: roadmap

Status: **draft for review** (Leonardo + Sam, 2026-12-07). Branch `csharp-migration`. Scope: the mod DLL.

**Decision (Leonardo, 2026-12-07):** Rust is abandoned 100%. This is a **rewrite, not a port**: we use what players liked and
what we learned to build the mod again, in C#, in a way we can read, maintain and explain ourselves.

Starting point: `Source/Nightclash.Mod/` (Sam, `ad44c67`): a net10.0 NativeAOT console app printing Hello World.

## 0. Ground rules

1. **Rust is frozen.** No new Rust work. Players keep v0.4.x until the first C# release. The Rust code stays in git as a
   **reference** ("how did we find or do X?"), never as something to translate line by line.
2. **Knowledge comes from the docs, not from the Rust.** Offsets, AOBs and game behaviour come from
   [re/MEMORY_MAP.md](re/MEMORY_MAP.md) with their `§` reference; the rules from [re/PROJECT_SCOPE.md](re/PROJECT_SCOPE.md);
   known pitfalls from [TRAPS.md](TRAPS.md). If something is only in the Rust, write it into the right doc first, then code it.
3. **Write only what we understand.** If a Rust piece is unclear, find out why it exists (doc, git log, ask) and write the
   simplest C# that does the same job, or drop it if nobody needs it.
4. **Every milestone ends with something you can see in the game.** Done = shown in game (or by a unit test for pure rules),
   not "it compiles".
5. **One milestone = one PR to `dev`.**
6. **Never crash the game:** every hook body and every exported or callback function has a `try/catch`; no allocation in
   per-frame hooks; zero AOT warnings (IL2026/IL3050/IL3000).
7. Hard rules from CLAUDE.md still apply: never online with mods, never modify or redistribute Seamless Co-op, pin versions.

## 1. Architecture (Leonardo, 2026-12-12)

```
Source/Nightclash.GameApi/   THE GAME. The only project that touches memory; compiled into the mod's DLL
  Game/            internal: offsets (each with its MEMORY_MAP section), raw reads/writes, breakpoints, call-site patches
  Models/          Session, Character > Player > LocalPlayer, PlayerData, DownedState, inventory, clock
  Repositories/    reads by key: flags, params, texts, night tide, game lobby
  Services/        hooks and game functions: toasts, hawk ride, death hold, item drop, enemy scaling
Source/Nightclash.Mod/       OUR RULES. No address, no offset, no `unsafe` on game memory
  Modules/         one class per rule, Update(Session session) once per tick
  Threads/         the mod thread (reads one Session per tick, calls every module) and the network thread
  Services/        what is ours and not the game's: Steam, console, keyboard, island map
Source/Nightclash.Shared/    ids both the mod and the game-data builder need
```

- `Session.Players` / `Session.Local` are a photo of the tick. Values that change inside a tick are live and say so in their
  comment (`Local.Downed`, `LastAttacker`, `GetData()`, `Session.Role`).
- What only works on our own player is on `LocalPlayer`, so using it on a rival does not compile.
- A job for the game thread runs later: it asks `GameSnapshotRepository.GetGameSnapshot()` again and compares with `IsSame`.
- Nothing public in GameApi exposes an address (`nint`). A new game value = an offset in `Game/Offsets.cs` (with its MEMORY_MAP
  section) + a property or method on the model; then the module uses it.

## M0: a DLL that me3 loads (the one real unknown)

- csproj: `OutputType` `Exe` → `Library`; add `RuntimeIdentifier=win-x64`, `AllowUnsafeBlocks=true`, `AssemblyName=nrpvp`
  (keeps the launcher and zip layout), `IsAotCompatible=true`, and a `Dev` property that defines `DEV`.
- Replace `Program.cs` with `Entry.cs`: one `[UnmanagedCallersOnly(EntryPoint = "...")]` export that starts the mod thread and
  returns at once. C# has no `DllMain`; the runtime only starts when an export is called.
- **UNKNOWN, find first:** the signature me3 v0.11.0 uses to call a native's `initializer = { function = "..." }`. Read
  `crates/mod-host/src/host.rs` (`load_native`) at the v0.11.0 tag; write the answer in TECHNICAL_NOTES.
- me3 profile: point `[[natives]]` at the C# DLL with that initializer. `scripts/build.ps1` / `launch.ps1` call `dotnet publish`.
- Debugging: Sam's VS Code "launch" entry cannot debug a DLL inside the game. Use an **attach** to `nightreign.exe`
  (`cppvsdbg`; after AOT the code is native). C# breakpoints work with the PDB next to the DLL.

**Done when:** the game starts through me3 with Seamless Co-op, and `nrpvp.log` holds a line written from C#.

## M1: foundation

- `Core/`: file logger (log next to the DLL), config from `nrpvp.toml`, startup banner (mod version, game exe version, module
  base), crash guard around the mod thread.
- First real feature, as a warm-up: **presence heartbeat** to our API (CLOUD.md). Share the request/response models with
  `cloud/Nightclash.Api` through a small shared project (source-generated `System.Text.Json`, no reflection).

**Done when:** the banner is in the log and the API sees the heartbeat.

## M2: read the game

- `Game/Memory/`: safe reads, PE sections, pattern scan, singleton discovery (`WorldChrMan` and the rest; MEMORY_MAP).
- `Game/World/`: the main loop (slow outside a world, fast in one) builds a `World` each tick: local player, other players, HP,
  position, team.

**Done when:** in a solo expedition the log shows the local player's HP and position changing as you play.

## M3: change the game

- `Game/Hooks/`: the call-site patch (trampoline near the exe) and hardware breakpoints (debug registers + vectored exception
  handler). These are the two techniques the whole mod relies on; build them once, well, with logs on install.
- Game messages on screen (toast).
- **Several game instances on one PC** (close the engine's single-instance mutex, dev only): this is how one PC tests two
  players from M4 on.
- A small dev command channel (`#if DEV`), our own design, to trigger things while testing. Keep it minimal; grow it per milestone.

**Done when:** a dev command shows our message in game, and two instances run side by side.

## M4: first playable: PvP

What players liked first: **rivals are hostile, teams come from player IDs, PvE stays on.**

- Teams and hostility (MEMORY_MAP: team type), the downed/death rule between rivals.
- Unit tests for the team and death rules.

**Done when:** in a Seamless Co-op lobby made by hand (two instances, or a friend), the two players can hurt and defeat each
other while enemies still attack both.

## M5: Battle Royale match

In the order a match needs them (rules: PROJECT_SCOPE):

1. The Battle Royale card in the expedition list, Commence starts it
2. Match rules: rival or tide kill = out for good, mob/boss/fall = the game's respawn, free Day 1, the match ends when one team is
   left, the final circle closes to a point
3. Spectate after defeat
4. Defeat drops, team-only runes, hidden rivals (map, compass, name tags, pins), Sites of Grace off in a fight
5. Killfeed and K/D scoreboard
6. Hawk crossing at the start

**Done when:** a full BR match on a hand-made lobby plays from Commence to the winner screen.

## M6: matchmaking (largest, riskiest)

- Steam queue, the host's game makes the lobby, no click after Commence, Solo/Duo/Trio, filling a short party, private room.
- Mod-to-mod messages (kills, match state). Read [MATCHMAKING.md](MATCHMAKING.md) and [NETWORKING.md](NETWORKING.md) first.
  NETWORKING plans to replace Seamless Co-op: decide here whether the new code is built for that from the start.

**Done when:** three players on real Steam queue Solo, and the match starts with no click after Commence.

## M7: Arena

1v1 best of 3, then Duo/Trio, then Free-for-All (rules: PROJECT_SCOPE, STATUS §1). Free-for-All: built 2026-12-16, not seen in
game (TASKS ARENA-FFA).

**Done when:** a 1v1 Arena plays to the end on two instances, then on real Steam.

**Open investigations (Leonardo, 2026-12-09: for Samuel):**

1. **Cancel the attacks still in flight at a round end.** A spell cast just before a round ends can land after the reset
   (Leonardo forced it on two instances). Today `ArenaRoundModule` covers this with invincibility (`InvincibleFlag`, event
   99100911, `Set Character Invincibility` 2004:15) from the round end until 1.5 s into the next round, capped at 15 s.
   Leonardo wants the real fix: remove every bullet / spell the local player owns at the round end, so nothing carries over.
   - What is known: the NR instruction list (DarkScript3 `nr-common.emedf.json`) has `Shoot Bullet` (2003:5, 2003:125) and
     `Create Bullet Owner` (2004:7), but no instruction that deletes bullets `[SOURCE: emedf]`. So the fix is likely in memory:
     the game's bullet manager (look for a `CSBulletManager` / `CSBulletIns` RTTI class in the exe, its list of live bullets
     and each bullet's owner handle, then the game's own function that ends a bullet). `UNKNOWN`: all of it.
   - Test: two instances, Arena; spam a slow or homing spell at the last second of round 1. Done when the rival starts round 2
     at full HP with the invincibility window removed.
2. **No damage with empty hands.** In the Arena, punches with an empty hand did not hit the rival. Suspect: the kit apply
   clears a hand with `EquipWeapon(slot, -1)` (`InventoryRepository.ClearHand`) instead of equipping the game's own Unarmed
   item (110000), and that state may have no attack hitbox `[HYPOTHESIS]`. First check: unequip the weapon by hand in the
   game's own menu inside the Arena and punch: a hit means the bug is ours.

## M8: bots and extras

Bots for offline practice (BR against 5, Arena against 1), ultrawide, anything else still worth having. Before porting each
one, ask: did players use it? If not, drop it.

## M9: first C# release

- Player build (no `DEV`), the same zip layout, the launcher installs it.
- One Friend Session (TESTING §6) on the C# zip. After it passes: delete `crates/nrpvp` in its own PR.

## Open questions for review

1. **Architecture (§1):** keep it, or change it before M1? It is cheap to change now and expensive later.
2. **Test tooling:** `nro`, `nrcon` and the scenarios are Rust and talk to the old mod. Drop them, or rebuild a small C# one later?
   Until decided: unit tests + hand tests on two instances.
3. **Launcher:** it is Rust too and players use it. Keep it as is for now (it only installs files), or rewrite it after M9?
4. **Folder:** keep `Source/Nightclash.Mod/` or align with `cloud/` (e.g. `mod/`)?
5. **Who does which milestone.** M0–M3 are a chain; after M4, M5 and M6 can run in parallel.
6. **Docs:** CLAUDE.md, ARCHITECTURE.md, TOOLS.md describe the Rust project. Rewrite them when the C# shape settles (after M3).
