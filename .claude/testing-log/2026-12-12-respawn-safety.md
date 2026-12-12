# 2026-12-12: respawn safety net, first run (Leonardo, two instances, 00:19-00:32)

Logs `nightclash-7e0cc842…` (the player who died) and `nightclash-5d91fd22…`. Uncommitted C# build of 2026-12-11.

| Test | Result |
|---|---|
| 1 frame shift | **FAIL**: right on the ground, but five wrong shifts during one match (169-179 m off a whole tile, or a stale height); in the last match it was never learned (why: UNKNOWN, the map id was not logged) |
| 2 drop at 15 s | **PASS** (respawn 1): `dropping the local player: ride hold over`, landed on walkable ground 14 s after the screen came back. The place it started from was wrong (a place kept under a wrong shift, converted under the right one) |
| 3 fence | **Not tested**: no hawk came in respawns 2 and 3 |
| 4 rescue net | **Not tested**: both players landed on the island (y 196-199), and the frame was unknown, so the net was off |

- **Black screen:** 8.2 / 8.4 / 8.4 s. Respawns 2 and 3 waited the whole 8 s limit for a hawk that never came, then were put back
  on the ground at the game's respawn point.
- Cause: see run 2 (the first reading, "the 150 m lift holds the player", was wrong).

Changed after the run (builds, **not run in game yet**; decision of 2026-12-12 in DECISIONS.md):
- Respawn far, the fence and `BattleRoyaleRescueModule` are removed. The hawk starts above the game's own respawn point, facing
  the middle of the island. Offline, from all 17,216 walkable cells: the points 160-360 m along that heading have walkable ground
  within 48 m every time (within 16 m for 99.9 %). The logged rides went about 150-330 m. No known frame = no hawk.
- The ride is asked on the ground, the lift follows once the script started it (lab 1794103992: a ride starts on the ground);
  no ride in 1.5 s = the screen comes back at once, on the ground, invincible for 3 s; never black longer than 3.5 s.
- `IslandMapService` takes a map location only when it fits the player (within 5 m of a whole tile and 5 m in height): 8 of the
  12 logged shifts fail the new rule, the 4 that remain are all (-1024, -256); a shift unknown for 60 s is logged with the map id.

## Run 2 (00:53-00:58, two instances, logs `nightclash-60c7374f…` and `nightclash-b069aec4…`)

| Respawn | Result |
|---|---|
| Host 1 and 2, killed by the rival | **FAIL**: no hawk within 1.5 s, screen back on the ground after 1.7 / 2.0 s of black |
| Host 3 | **PASS**: the ride started on the ground 0.5 s after the HP came back, the lift worked in the middle of the ride, 2.2 s of black, 255 m, landed on walkable ground |
| Other player, by the coast | **FAIL**: no hawk within 1.5 s; did not move for the 11 s until the match was left |

- **Cause: the game keeps a respawned character still after it gives the HP back.** The player script asks for the hawk (env 377) in
  every frame it runs (`Update` and every state call `ExecBirdAct`, studied script), so no answer means it is not running. In the 49
  logged respawns with a ride it started 2.1-6.8 s after the HP came back (mostly 3-4 s), once 0.5 s. A limit of 1.5 s gave up before that.
- **At some places the hold lasts much longer:** 15.8, 31.7, 32.5 and 34.0 s hanging in the air with no gravity, 8-26 s of that after
  our screen was back (so our black screen does not cause it). Absolute (815, 58) by the coast did it 2 of 2, and was still holding
  after 11 s in this run. Why, and whether the vanilla respawn does it there too: UNKNOWN (`br_hawk_secs 0` gives the vanilla respawn).
- Our trigger was wrong: "HP is back" is not "the player stands".

Changed after run 2 (builds, **not run in game yet**): the ride is asked when the HP comes back and waits with no time limit; the screen
is black from then until the hawk carries the player (Leonardo: the player must only see the flight), and comes back meanwhile if
the game holds the player longer than 7 s; the lift follows the ride's start at once; the 15 s hold counts from the ride's start; the player is invincible while the game holds them; `br_hawk_secs 0` = no hawk.

## Why the game holds the player (static read, 2026-12-12, same day)

The respawn event `CSDeathRestartEvent` ends with two waits before it lets the player go: no file loading (`ResLoadEnd`), then the
world around them ready (`StableAllEnd`). Neither has a time limit (MEMORY_MAP §17). This fits the logs: 0.5 s, the fastest ride, is the
event's fixed delay with both waits already done. Which part of the world is slow at (815, 58) is UNKNOWN.

Changed (run 3 below), replacing the 7 s rule above: for a hawk respawn the mod answers both waits "ready"
(`RespawnWaitService`), so the ride should start about 0.5 s after the HP, anywhere. The screen stays black until the hawk carries the
player, at least 1.5 s after the lift (the game's own fade ends then). If no ride starts in 5 s: error in the log, no hawk, screen
back. The log line `the game let the player go after X s (...)` says what the game would still have waited for.

## Run 3 (01:35-01:40, two instances, logs `nightclash-2413c81c…` and `nightclash-256748fe…`, game 1.3.3.0)

| Respawn | Result |
|---|---|
| 1, killed by the rival | **PASS**: ride 0.5 s after the mod saw the HP back, 2.2 s of black, 173 m, landed on walkable ground (file queues 0xB and the world were still loading when cut) |
| 2, killed by an enemy, a fall or the tide, at the coast point (absolute 815, 58) that held 2 of 2 before | **PASS for the start**: ride after 0.4 s, 2.1 s of black, flew inland. Landing **not seen**: the match was left 1.2 s after the drop, still at y 144 |

Leonardo: the feeling is much better. Frame shift read once, (256, -256), and kept for the whole match.
**Not tested:** getting off the hawk in the first seconds (is the ground loaded by then?).
