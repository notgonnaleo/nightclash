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

## Fourth and fifth matches, 11:35 and 11:38 (log `nightclash-2d7e9fb8`), with the end of the match fixed

Leonardo: "agora ficou melhor" (better now).

| What | Evidence | Result |
|---|---|---|
| The end of the match | `everyone ready after 94 ms`, then `match over: WON 2-0`, both matches | PASS |
| Bots hurt the players | Leonardo down to 318/860 in round 2 of the first match | PASS |
| A bot kills | `Bot 4 killed Bot 1` | PASS |
| The result screen | `won 2 – 0 after 103 s`, all six with their numbers | PASS |
| Who falls is out of the round | second match, round 2: Bot 3 out at 11:39:00, seen with state 2 and 330/660 HP at 11:39:07 and 11:39:22, fighting in between | **FAIL**, fixed after the run (a downed bot now dies), not run yet |

## First Battle Royale alone with 5 bots, 11:54 to 11:57 (log `nightclash-b6402c33`)

| What | Evidence | Result |
|---|---|---|
| The match starts with bots | `match with 5 bot(s)`, all in the game 0.2 to 0.6 s after they were made | PASS |
| They stay in the match | Bots 2 to 5 gone at 11:55:40, 3 s later: `load step 4 of 2, reasons 52` | **FAIL**, fixed after the run |
| A lost bot comes back | Bots 2 and 3 once more, then `the game made no character` 142 times | **FAIL**, fixed after the run |
| They farm | Bot 1 alone, 780/780 HP to the end, stuck at height 92 to 96 under an enemy at 124 | **FAIL**, fixed after the run |
| Tide, coming back after a death, deathmatch | Leonardo left at 11:57:00, before any of it | not seen |

## Second Battle Royale alone with 5 bots, 12:33 to 12:48 (log `nightclash-4445c363`)

| What | Evidence | Result |
|---|---|---|
| They stay loaded far away | bots read at 300 to 415 m for minutes | PASS |
| Far bots are brought near | 11 hunts, one a minute, from 263-415 m to 93-126 m | PASS |
| They come and fight | Bot 2 from 126 m to 1 m, 50 s of melee; Bots 3 and 5 together for 80 s | PASS |
| They come back 14 s after a death, not in the deathmatch | Bot 2 dead 12:39:47, new 12:40:01; `died, out of the match` from 12:46:50 on | PASS |
| Level | `level N (given N)` in all 768 lines, 1 to 11 | PASS; max HP stays the same |
| Records | 37 of 40 taken, one refusal, right again 2 s later | PASS |
| They farm and leave the tide far away | 372 samples with an enemy as goal beyond 160 m: 20% moved | **FAIL**; tide fixed after the run |
| The deathmatch | all 5 bots 249 to 398 m from the player and outside the circle when it began; 2 died in the tide | **FAIL**, fixed after the run |
| The match is decided | `this player lost`, winner Bot 4, result screen with all six | PASS |
| A beaten bot dies | Bots 2, 5 and 1 took the player's hits for up to 14 s after their death was reported, until the new character came | **FAIL**, fixed after the run (102130 was taken off too early) |
| Somebody to fight early | first bot within 30 m at 12:38:51, 4 min 40 s after the landing; Bot 3 stood at (609, 75, 160) for over a minute | **FAIL**, fixed after the run |
| Life and damage | Leonardo: no problem noticed | no change |
