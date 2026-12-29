# 2026-12-26: a room with Samuel, 0.5.0-beta.5 (game 1.3.3.0)

Leonardo (owner) and Samuel, real Steam, one room, three matches, 00:20 to 00:59. Read from Leonardo's log `nightclash-3ab5e295`; Samuel's is not here yet.

| What | Evidence | Result |
|---|---|---|
| Arena, Battle Royale Solo, Arena in the same room | rounds 1 to 3 at 00:22:04, 00:29:33, 00:47:33; all played to the end | PASS |
| A loadout put on while waiting for Ready is the match's | "Loadout equipped: your match uses it" 00:23:55, "Your loadout: 2. Test" 00:24:38 | PASS |
| "Open room" is the table's first row | Leonardo: it was not | **FAIL**, changed (TRAPS, talk menu rows) |
| The players stay together after a match | 2 members to 1 right after each return (00:28:21, 00:46:21) | **FAIL**, changed (CUSTOM_MATCHES §2) |

**Pace of the Battle Royale (two players):** loaded 00:30:20, Day 2 at 00:38:11, deathmatch 00:45:11. The first fight between the two is at 00:45:16,
after 15 minutes; Leonardo is down at 00:45:47 and the match is decided at 00:46:05. Two players say little about the pace with six.

## Second part, after the changes: two instances on one PC, emulated Steam (commit `ffce4cc0`, 12:07 to 12:12)

Logs: owner `nightclash-i2-9f4f3382`, guest `nightclash-i1-86f9f165`. No new error in either.

| What | Evidence | Result |
|---|---|---|
| Rows of the table's menu | Leonardo: in the right order | PASS |
| The players stay together after a match | match over 12:11:24; both games show 2 players from 12:11:45 until the guest quits at 12:11:55, and the guest no longer leaves the party's lobby | PASS |
| Another match right after, in the same party | not in the logs: the first start was cancelled, one match was played, then both quit | not tested |
| The guest leaves the room and is back in the own Roundtable | not in the logs: the guest quit to the main menu | not tested |
