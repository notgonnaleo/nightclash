# 2026-12-14: custom matches, first version, two PCs on real Steam

Leonardo + Samuel, game 1.3.3.0, DLL of 13:17, Leonardo's log `nightclash-a19a8b4e`. Leonardo: "everything worked perfectly".

| What | Evidence | Result |
|---|---|---|
| Private room, Steam's invite window, the friend enters | log 13:20:22 to 13:21:33 (room created, window opened 3 times, "you can start") | PASS |
| Start from the room, as owner (Team A) | start 13:22:13, expedition 13:23:17 | PASS |
| The room survives the match | back 13:26:59, room left by hand 13:27:49 | PASS |
| Public room found in the list and entered | 13:28:01 search: 1 room, in at 13:28:10 | PASS |
| Match as guest (Team B) | start 13:28:20, expedition 13:30:11 | PASS |
| Two matches in the same room | each room played one match in this log | NOT SEEN |
| The normal queue after the change | no queue match in this log | NOT SEEN |

**Found:** both players were loaded at one Roundtable 8 s after the start, but the match moved on only 18 s and 70 s later. The second time
it did 3 s after Leonardo's last equipment change. The mod marked itself ready only once the session role was there, and that comes after
everybody pressed Commence. The same gap (3 to 116 s) is in every C# log since 2026-12-09. Fixed the same day, not run in the game yet.

## Second part, two instances on one PC (14:26 to 14:38, logs `nightclash-af7147de` owner, `nightclash-c7dba148` guest)

Leonardo alone, emulated Steam, DLL of 14:11.

| What | Evidence | Result |
|---|---|---|
| Public room, found in the list and entered, with emulated Steam | 14:32:57 search: 1 room, in at 14:32:58 | PASS |
| Both gathered at the owner's Roundtable | start 14:33:05, together 14:33:07 (it was 8 s, then 18 to 70 s of waiting, before) | PASS |
| Force start, seen by both | 14:33:11 countdown on both, 14:33:21 departure, expedition 14:33:55 | PASS |
| A pressed row acts only in the game of who pressed it | guest's Ready 14:33:16: "table: Ready" only in the guest's log | PASS |
| Battle Royale from the room | never `mode None -> BattleRoyale`: none of its rules on, the rival shown as a party member | **FAIL**, fixed |
| Quitting to the main menu leaves the room | 14:34:14 to 14:37:32 at the main menu; both still in the room after it | **FAIL**, fixed |
| Queue with no click, Arena from the room, Cancel match, Leave room at the table | not in these logs | NOT SEEN |

**Fixed the same day, not run in the game yet:** the mod says which mode a match is (MEMORY_MAP §12 card row, flag 10007603), and leaves
everything at the main menu (MEMORY_MAP §34). Simulation: 176 checks, with quitting as owner and as guest, in a match, in the room, while
searching and while the room is being made.
