# 2026-12-28: Arena alone with 5 bots, first run (one instance, game 1.3.3.0)

Leonardo, 00:39 and 00:41, custom room of 6, Arena, "Fill with bots: yes", on `2b8271f5` plus the uncommitted bots. Log: `nightclash-5f2b5633`.

| What | Evidence | Result |
|---|---|---|
| The room starts alone, bots take the free places | `match of round 1 starts: Arena`, 3 against 3 | PASS |
| Entry and spawn | `session role Host`, `moved from ... to spawn A` | PASS |
| The game makes the 5 characters | `Bot 1 is in the game: Raider, handle FFFFFFFF10E00008, HP 780/780`, 0.1 s after the creation, places 0, 4, 8, 12, 16 | PASS |
| Three are marked as rivals, the round starts | `slot 14 ... is now a rival`, `everyone up (3 against 3), fight` | PASS |
| The bots are to be seen and fight | Leonardo: only he was in the arena | **FAIL** |

Cause `[HYPOTHESIS, from the game's code]`: we changed the bots before their body was loaded, ran the Revenant's step on all of them (3 more
characters each) and never asked for the animation they appear with (MEMORY_MAP §42). Changed after the run: the game's own order, and a line
per bot in the log every 5 s. Not run yet.

## Second run, 01:01 (log `nightclash-6347a2c7`), with the change above

| What | Evidence | Result |
|---|---|---|
| The bodies load | `Loading for 18.2 s`, then `its character never loaded`, for all 5, twice | **FAIL** |
| The round starts | `no rival to fight after 30 s: screen back, still waiting` (the longer black screen Leonardo saw) | FAIL, follows from the first |

The order of the steps was not the cause. Cause `[HYPOTHESIS, from the game's code]`: in a session the game loads no body for a character without
an owner; offline it gives one by itself (MEMORY_MAP §42). Changed after the run: `CreateBot` registers this game as the owner, and the log line
of a loading bot shows its load step and reasons. Not run yet.

## Third run, 01:10 (log `nightclash-8dad2f5a`), with the owner registered

| What | Evidence | Result |
|---|---|---|
| The bodies load | `is in the game after 109 ms` to `438 ms`, load step 4 of 4, both rounds | PASS |
| They hold during the countdown, then fight | within 5 m of their spawns until `fight`, then across the arena; HP falls on both sides; Leonardo 860 to 708 in round 2 | PASS |
| Deaths and the killfeed | `leo killed Bot 3` and 5 more | PASS |
| New bots each round, the match decided | 5 new characters in round 2, `match over: WON 2-0`, result screen | PASS |
| The end of the match | `a bot is not ready after 15 s`: 15 s of black screen after the last round, waiting for bots that do not come back | **FAIL**, fixed after the run |
| The allies fight | Bot 4 fought; Bot 2 kept 720/720 the whole round 1, 15 to 20 m from its opponent. No kill by a bot | open, difficulty |
