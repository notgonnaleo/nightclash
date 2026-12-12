# 2026-12-11: faster Battle Royale clock, killfeed, toast hitch (C# mod)

Game 1.03.3 (exe 1.3.3.0), C# mod on branch `csharp-migration` (uncommitted changes), two instances on one PC unless noted.

## Faster clock, with Samuel (log `nightclash-11d2237e…`)

- **PASS:** Day 1 took 7:04, Day 2 exactly 7:00 (clock speed 41.4 -> 145.7 at the Day 2 morning); match about 15 min.
- The Day 1 -> Day 2 move took 47 s (32-34 s in earlier runs, counted from flag 7502); Leonardo died during it.

## Killfeed, with Samuel (log `nightclash-9b88274e…`)

- **PASS:** lines both ways in the Arena and the Battle Royale.

## Hitch on downed / killed / matchmaking toasts

- Removing the hardware breakpoints (game-thread jobs through the `exe+0x637EEE` call-site hook, Commence and the revive check
  as code detours) removed a periodic 11-31 ms pass, but **not** the hitch: logs `0b50412c…` / `12dd0727…` show no `[PERF]`
  line, the revive check in 254 frames, and Leonardo still felt the same hitch at each downed and kill.
- Killfeed module off: no hitch. Killfeed on with only the toast off (logs `4ae23611…` / `2c9db257…`): no hitch; the network
  still delivered both lines in under 100 ms, so the network and the name reads are not the cause.
- **PASS, fix:** toasts shown from the menu update's call `exe+0x7B5DD4` (as the Rust build), the tables found on the mod
  thread, the text written in one call (logs `01ae5c2c…` / `5538af0a…`, 14:10-14:18): 3 downed + 3 killed toasts, both
  directions, no `[TOAST] not shown`. Leonardo: no hitch on downed, killed, or the Commence / matchmaking toasts.
- **PASS, matchmaking:** after a disband, "match missed: the party broke up" ~3 s later on both games, search again worked
  (logs `fd74585f…` / `6f3fafe4…`).

## Respawn rides off the map: log review and the walkable grid (no new run)

- Player "pyro" (Rust build, `Desktop\pyro-log.log`, 2026-12-10 23:00): no position lines during rides; it only shows a
  respawn moved to a kept place and a mob death 25 s after the drop. Not conclusive.
- Leonardo's C# logs: **off the map = `nightclash-3fdd30ed…` 12:41:54-12:43:00.** The respawn ride flew 47 s (our hold is 15 s:
  "ride hold over" does not end the ride), east past the island's walkable edge, and the player fell to y −800. The ride faced
  the respawn module's `MapCentre`, a fixed world point; world positions shift by multiples of 256 m between expeditions
  (MEMORY_MAP §32), so in that match the "centre" lay ~900 m east of the real one.
- Other findings: respawn-far kept places in the air (hawk positions entered the pool: y 236 / 402, so later lifts started at
  386 and 552 m, log `9b88274e…`); two rides never started and the screen came back with the player 150 m up (`be8f8ff3…`
  17:50, `18ee218e…`); the void death was reported as "killed by a rival (hit 1 s before)" and the killfeed showed the player killing themself; why a hit was recorded during the fall: UNKNOWN.
- New tool `Nightclash.Tools navgrid`: the walkable grid from the game's navmeshes (MEMORY_MAP §32). Checked against the logs:
  35,621 ground positions of 18 expeditions all on walkable cells, 0 off; the off-map ride leaves the grid at x ≈ 900.
- Implemented in the C# mod (uncommitted, not run in game yet): `IslandMapService` (embedded grid, frame shift from the map
  location), `BattleRoyaleRescueModule` (falling through the ground or off the island -> nearest safe ground, 4 s invincible),
  respawn ride: faces the island's middle in this match's frame, a fence drops the rider 160 m before the walkable edge, the
  hawk drops the player when the 15 s hold ends (384 answered 2000), places kept only on walkable ground in the absolute frame,
  a ride that never started puts the player back on the ground. Offline check with the 3fdd30ed numbers: the fence would have
  fired at absolute x ≈ 824 (that ride left the island at ≈ 926), the rescue target is safe ground 300 m west.
