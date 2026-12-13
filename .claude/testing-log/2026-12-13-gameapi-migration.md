# 2026-12-13: C# migration to Nightclash.GameApi, two instances

Game 1.3.3.0. Branch `csharp-migration-gameapi`, uncommitted on top of `538c4af`. Run by Leonardo, 02:09-02:17. Logs
`nightclash-9e3d69c1…` (game 1 below) and `nightclash-8b6a0dd6…` (game 2).

Leonardo: practically everything worked. No error in either log except the known `no join link` of the emulated Steam.

| Part | Seen in the logs | Result |
|---|---|---|
| Startup, hooks | all six rival HUD hooks, toasts, 81 enemy scaling rows applied and put back | PASS |
| Arena | spawns A / B, kit at level 15, two rounds, clock, score 2-0, win / loss endings, back at the Roundtable | PASS |
| Battle Royale, Day 1 | rival down, four hits each took 3 s off the bleed-out, gear dropped, hawk respawn, starting kit back | PASS |
| Battle Royale, end | Day 2, deathmatch, both defeated by the tide, spectator, rules reset | PASS |
| Loadout save / load | no line in the logs | NOT RUN here (see the second run) |

**The ultimate in both rounds is the rule** (DECISIONS 2026-11-17, one per round): used once in each, refilled in between, never twice in one.

**Bug found, older than the migration (same code at `538c4af`): a tide death counted as the rival's kill.** Game 1 was killed by the rival
at 02:15:24. One life later, 02:16:19-02:16:24, it lost 34 HP a second to the tide, about 340 m from the rival, and the log said `Downed …
killer 0x6002`, then `killed by a rival (hit 16 s before): dropping the gear`. The deathmatch death at 02:17:05 had the same pattern. Cause:
the game never clears the last attacker (TRAPS), so every HP loss without an attacker was stamped as that rival's hit: wrong killfeed,
gear dropped, graces locked. Fixed: the mod clears the field once it has read a rival's hit. **Builds, not run in game yet.**

## Second run, 02:24-02:30: loadouts and Arena

Logs `nightclash-e3877ed8…` (session role Host, spawn A, lost 0-2) and `nightclash-6181e60c…` (Client, spawn B, won 2-0). Battle Royale was
not run again (Leonardo's choice), so the tide fix above stays unproven in game.

| Part | Seen | Result |
|---|---|---|
| Loadout load | slot 2 and slot 1, `load done` on each game; Leonardo: works | PASS |
| Arena, round 1 | the host game stayed black and frozen for the whole round and was killed standing on its spawn | **FAIL** |
| Arena, round 2 and the ending | screen back, normal round | PASS |

**Cause of the black round (older than the migration: same code at `538c4af`).** A slow load: the warp flag waited 30 s for its event (1.5 s in
the first run). The host stood on its spawn at 02:28:57.8 and asked for the fade-in at 02:28:58.917, but its character only dropped to the
floor at 02:29:00.5-00.8 (0.1 s after the move in every other case), so its world was still stopped. `[HYPOTHESIS, fits every time in the log:
the black screen flag of the arrival and the fade-in flag were both still ON when the events started.]` Then the order decides: the game runs
events from the highest id to the lowest `[VERIFIED: static, MEMORY_MAP §27]`, so fade-in (99100903) ran first and black (99100902) last.

Fixed in two places: `ArenaModule` waits on the spawn until the black screen event has taken its flag, so the round no longer starts for a
player whose world is stopped; and fade-in is now event 99100901, so it wins if both flags are ever ON together (Battle Royale's respawn
uses the same two events). **Mod and game data build, not run in game yet.** A slow load shows `[ARENA] on the spawn, but the arena's events do not run yet: waiting`.

## Third run, 13:40-13:45: Arena after the black screen fix and the cleanup

Logs `nightclash-5f5eabd7…` and `nightclash-e8048ece…`. Two matches in a row, each game host once. Leonardo: much more consistent.

| Part | Seen | Result |
|---|---|---|
| Screen back in round 1, both matches, both games | fade-in on the spawn, both players move and fight in every round | PASS |
| Two matches without a restart | both back at the Roundtable, queue again, second match starts | PASS |
| Cleanup (direct entry code removed) | entry, rounds, endings and the way back unchanged | PASS |
| Waiting for late events on a slow load | `events do not run yet` in neither log: this time the warp took 0.5-1 s | **NOT EXERCISED** |
