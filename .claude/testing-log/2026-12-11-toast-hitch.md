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
