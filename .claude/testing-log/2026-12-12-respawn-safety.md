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

## The circle (2026-12-12, after run 3; builds, **not run in game yet**)

The hawk now faces the circle's centre while there is one (DECISIONS 2026-12-12). Simulation on the island's grid (3000 respawns per
radius, rides at 12-17 m/s, circle still or closing at 3.7 m/s and drifting, player never steers): outside the circle 0.0 % from
150 m up (0.1 % at 150 closing), 0.7 % at 120 closing, 1.7 % at 70; over the sea at most 0.1 %. The old heading ended outside for
10-100 %. The circle positions were random places on the island, not the game's own.

To check in game, on Day 2: the log line `facing the circle's centre (...)`, then `near the circle's centre, ...` for a circle under 300 m.

### Run 4 (01:55-02:05, two instances, logs `nightclash-f01f83d5…` and `nightclash-b63b97e4…`): FAIL, wrong direction

Seven respawns that aimed at the circle (two on Day 2's 368 m circle, five on smaller ones) flew away from it. The hawk flew exactly the
yaw the mod asked for (within a few degrees); the yaw was wrong. Cause: the centre was read raw, in the physics frame, without taking
off the local player's moving origin. Logged example: player at (-538, 1067), "centre" (1, -11), 1205 m away, radius 86.

With the origin put back (about the player's position, the logs do not hold it) all seven respawn points lie inside the circle and
both games agree on the centre: (-373, 874) and (-366, 885) at 368 m, (-486, 1006) and (-490, 1011) at 163 / 157 m. The flown yaw was
off by 111-148 degrees in five of the seven.

Fixed (builds, **not run in game yet**): `NightTideRepository.GetCircle` takes the origin off, and the respawn aims at the circle read
while the player was still dead (the origin jumps with the respawn's teleport). To check: `facing the circle's centre (...), N m away,
radius R` must have N <= R.

### Run 5 (02:10-02:17, two instances, logs `nightclash-36d76fa3…` and `nightclash-85a9e26f…`): direction PASS, last circles FAIL

| Game, respawn | Radius | Ride | Landing |
|---|---|---|---|
| host 1 / host 2 / client 1 | 700 / 368 / 368 | whole ride towards the centre | inside |
| host 3 / client 2 | 179 / 126 | dropped near the centre | inside |
| client 3 | 97 | 22 m from the centre at the respawn, flew on past it | **outside**: about 120 m from the centre, radius about 44 |

Every "N m away" was under the radius: the frame fix works. Why the last one failed: (1) the centre moves while the circle closes
(here to about (-1078, 317)), the hawk aimed at the centre of the moment and flew the other way; (2) a drop glides on about 50 m
and falls about 7 s, which was not counted.

`br_day2_secs 1700` was typed on the host only: the two clocks then ran at different speeds (36.0 and 145.7) and the client's
circle closed, then jumped back. Type it on both games.

Fixed (builds, **not run in game yet**): the hawk aims at the point the circle closes to, and drops 50 m before it, at the earliest 1 s
after the screen is back. Simulation with the logged flight profile, player never steers, % landing outside, before -> after:
radius 160: 2 -> 0; 110: 18 -> 0.4; 97: 41 -> 1; 80: 64 -> 7; 65: 77 -> 14; 50: 74 -> 22.

### Run 6 (02:25-02:30, two instances, logs `nightclash-1ec4a031…` and `nightclash-5c7d5303…`): aim PASS, drop next to the centre FAIL

| Game, respawn | To the point the circle closes to | Result |
|---|---|---|
| host 1 | 198 m | landed about 14 m from it |
| client 1 | 33 m | flew over it, landed about 75 m away, **killed by the tide** |
| client 2 | 33 m | flew about 45 m past it, lost half the HP, got back |

Cause: both client drops were ordered 2.7 s after the ride's start, during the takeoff animation, where the script has no exits
(TECHNICAL_NOTES §4b). The 3 s order ended at 5.7 s, about when the loop starts, and was lost; the falls at 10.1 s and 7.9 s were
probably the player's own button (not logged). Run 5's simulation assumed the drop works at once: its numbers for small circles are wrong.
The client's day still ran on 420 s (clock speed 145.7), the host's on 1700 s.

Changed (builds, **not run in game yet**): a drop during the takeoff ends the animation first; a player who respawns inside the last
circle is let go ("Disembark") as soon as the screen is back. Simulation, player never steers: 0 % outside at radius 45-200, for a fall that
drifts 0-40 m. To check in game: `dropping the local player (let go, takeoff cut)`, then `the script took it`; how far the fall
drifts; that the ground is loaded when they land, about 8 s after the lift (the game's world wait is cut).

### Run 7 (02:40-02:47, two instances, logs `nightclash-de69af34…` and `nightclash-3c73642e…`): PASS; "let go" not exercised

| Game, respawn | To the point the circle closes to | Landed from that point |
|---|---|---|
| host 1 | 193 m | about 13-17 m |
| client 1 | 206 m | about 26 m |
| client 2 | 41 m, takeoff cut | about 30 m, unhurt; walked out later and died in the tide |
| client 3 | 41 m, takeoff cut | down about 50 m from it, unhurt because it was invincible (see below) (the path bends after the drop: probably steered) |

- All four drops: `the script took it`. The takeoff cut works 2 of 2: falling 1.7-1.8 s after the order (before: 5-7 s, or never).
- The ground was there at both early landings (about 9-11 s after the lift).
- **"Let go" never ran**: the two close respawns were 41 m from the point, the limit is the last circle's 40 m. Seen in run 8.
- Leonardo: great, no complaints.

**Found on the way: the client stayed invincible from its respawn 3 to the end of the match (our bug).** It first looked like "a fall
into a chasm is not a death": at 02:45:21, (-125, 95, 328), and 02:45:50, (-142, 0, 166), the HP went 200 -> 1 in mid-fall and the game
put the player back on land about 5 s later. But the same player fell at the same place at 02:44:37 and 02:45:01 with HP reaching 0, a
normal death. What changed is respawn 3 (02:45:06): after it the tide, which took 34 HP a second at (-143, 102, 306) after respawn 2, took
nothing at (-143, 103, 314), and no hit landed until the end. `Set Character Invincibility` sets both "no damage" and "HP stops at 1".

Cause, read in our own event 99100911 (`WhileFlagOn`): every half second it restarted into "wait for the flag ON". When the mod turned the
flag OFF between the check and that wait, the event waited with the player still invincible. Simulated chance per respawn: 5.5 % at
60 fps, 11 % at 30 fps. Fixed: a pass that finds the flag OFF turns the state off before it waits (0 % in the simulation). The built
`common.emevd.dcx` holds the new events. Run 8 below is the first run with it.

This most likely also explains run 4's odd victory: that client took no damage after its respawn 3 (02:03:19), standing at (-489, 197, 1010)
in the area where the host died to the tide three times, and won. The Arena uses the same event between rounds.

The client's day ran on 420 s again, the host's on 1700 s: their deathmatches started 39 s apart.

### Run 8 (03:10-03:17, two instances, logs `nightclash-17bdd100…` host and `nightclash-80571674…` client): PASS

First run with the fixed protection event. Leonardo: everything worked.

- **The protection ends:** the host took tide damage after both of its respawns (34 HP a second, from 03:15:54 and from 03:16:27).
- **An abyss fall is a death:** host, 03:15:57 at (358, 52, -368), HP 104 -> 0 in mid-fall, then a hawk respawn.
- **"Let go" ran for the first time:** host respawn 2, 9 m from the closing point: ordered 0.1 s after the screen was back, `the script
  took it`, on the ground about 8 s later, 26 m from the point (last circle: 40 m), unhurt.
- **Deathmatch:** the host was already down when it started, and was defeated. The client won with no damage after its respawn, and that was
  right: it stood 35 m from the closing point, inside the circle, while the host was hurt at 44 m.
- Not in these logs: an abyss fall during the deathmatch, and the Arena with the new event. Two protections alone do not prove a fix for a
  5-11 % bug; the proof is the event's new order.
- The deathmatch started 38 s apart again: the host's Day 2 was set to 1700 s, the client's stayed on the default 420 s.
