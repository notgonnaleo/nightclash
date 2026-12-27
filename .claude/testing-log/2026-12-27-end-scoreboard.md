# 2026-12-27: the scoreboard at the end of a match, first test (two instances, emulated Steam, game 1.3.3.0)

Leonardo, 11:54 to 11:59, on the code of `f172ae46`. One Arena match from the queue. Logs: `nightclash-i1-762de42e`, `nightclash-i2-840a609e`.

| What | Evidence | Result |
|---|---|---|
| Opens by itself at the Roundtable | on the screen 5.0 s (i1) and 1.2 s (i2) after the player was back | PASS |
| Both games show the same match | both logs: leo (Duchess) 2/0, GabrielChupeta (Wylder) 0/2, 113 s; i1 "won 2 – 0", i2 "lost 0 – 2" | PASS |
| The hero number at `[PlayerIns+0x5A0]+0xC7` | both games read the same two Nightfarers, each for its own player and the rival | PASS |
| Stays until Continue | open for 14.6 s and 21.0 s, closed by the row "Continue" in both | PASS |
| `scoreboard_test duo` | i2: opened and closed | PASS |
| How it looks | Leonardo: it works | PASS |
| Battle Royale: places, order, match time | no Battle Royale match in these logs | not tested |
| Red deathmatch clock | the same | not tested |

No error in either log but the known "no join link (emulated Steam)".
