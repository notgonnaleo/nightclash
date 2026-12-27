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

## Second test: the scoreboard in the place of the game's Result (12:12 to 12:16)

On `41dbfedb` plus the uncommitted `ResultScreenHost`. One Arena match from the queue. Logs: `nightclash-i1-27148c50`, `nightclash-i2-48b3f162`.

| What | Evidence | Result |
|---|---|---|
| Our window instead of the map | both logs: `[RESULT] "Arena" takes the place of the game's Result screen`, 10.8 s after the ending flag; Leonardo's screenshot of both games | PASS |
| Same match in both | leo (Duchess) 2/0, GabrielChupeta (Wylder) 0/2, 77 s; "Victory 2 - 0" and "Defeat 0 - 2" | PASS |
| Emblems | both shown (screenshot) | PASS |
| Continue goes on to the Roundtable | back 4.0 s and 4.2 s after the row, i1 and i2 | PASS |
| Does not open again at the Roundtable | no window in the 8 s both logs still cover | PASS |
| Closing with Q | both used Continue | not tested |
| The game's rewards after it | the log does not say; not asked yet | not tested |
| Battle Royale | no such match | not tested |

No new error: only the known "no join link (emulated Steam)" in i1.

## Third test: the full-screen look with the game's textures (12:31 to 12:34)

On the code of `41dc0786`. One Arena match from the queue. Logs: `nightclash-i1-8e62928e`, `nightclash-i2-a264ee63`.

| What | Evidence | Result |
|---|---|---|
| How it looks: background, frames, portraits | Leonardo: it works (no screenshot) | PASS |
| Our window instead of the map | both logs, 10.8 s after the ending flag, layout `99_001_scoreboard` | PASS |
| The match | i1: "won 2 - 0", leo (Duchess) 2/0, GabrielChupeta (Ironeye) 0/2, 58 s; both games count the same kills and deaths | PASS |
| Continue goes on to the Roundtable | i1: back 3.9 s after the row | PASS |
| Closing with Q | i2 was closed with Alt-F4 while the scoreboard was open | not tested |
| Battle Royale | no such match | not tested |

No new error: only the known "no join link (emulated Steam)" in i1.
