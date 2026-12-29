# 2026-12-27: the sound of the deathmatch (two lab instances, game 1.3.3.0)

Leonardo, 17:35 to 17:42, commit `d75f981e` (tested just before it). Logs: `nightclash-i1-6a265d61`, `nightclash-i2-38634e0d`. Battle Royale Solo from a room, `deathmatch`
typed on lab2 only.

| What | Evidence | Result |
|---|---|---|
| The deathmatch starts with the sound of the night's arrival | lab2 17:41:33 `deathmatch started ... sound asked for`; Leonardo: works | PASS |
| The end of the match | lab1 went down at 17:41:36 and died at 17:41:52 (no rival hit seen: enemies, a fall or the tide); lab2: `this player won`, then our scoreboard in place of the Result, closed with the button | PASS |
| lab1 respawned on a hawk instead of being out | expected: `deathmatch` works in one game only | - |
| The red clock "Circle closes in" | he did not say whether he looked | not confirmed |
| The deathmatch by itself, on Night 2 | not reached | not tested |

The only error is lab2's `no join link`, with the emulated Steam; it joined through the invite 1 s later. The local server was off.
