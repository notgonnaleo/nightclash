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

## Third part: sizes and teams, simulated only (no game run)

The mod's own code, one copy per simulated game, with 300 ms between the games.

| What | Result |
|---|---|
| Room: 248 checks with up to 7 games (sizes 2 to 6, Arena 1x3 and 2x2, Solo, Duo, Trio, swaps, a full room, owner's crash; every game agrees on who is a teammate) | PASS |
| Arena rounds: 58 checks with 2 to 6 games (1v1, 2v2, 1x3, 3v3, watching, overtime, players leaving) | PASS |

**Found by it, also in the 1v1 already played:** two players falling within the delay between the games each saw only their own fall, so both games
counted a lost round and the scores split (1-1 here, 0-2 there). Fixed: the verdict waits 0.6 s and nobody can be hurt meanwhile.

What a simulation cannot show, so the game has to: the boxes of the room hiding, the hidden player and the camera, four games in one
session, teammates' revives. Test: CUSTOM_MATCHES §10b.

## Fourth part, three players on one PC (18:07 to 18:19, four instances open, the fourth never used)

Leonardo alone, emulated Steam, DLL of 17:43, game 1.3.3.0. Logs `nightclash-21648aa1` (owner, nro3), `73387677` (nro1), `30744cc8` (nro2).

| What | Evidence | Result |
|---|---|---|
| Room size 2 to 6 with players inside, wraps to 3, not under the 3 who are in | 18:14:43 to 18:17:51, every value in the rows | PASS |
| Mode and Solo / Duo / Trio, told to both guests | 18:15:06 to 18:18:25 | PASS |
| Change team in Duo and Arena: the three games start with the same teams | 18:18:04 `3;1;2` (one each), 18:18:36 `3,2;1` (2 against 1) | PASS |
| Cancel match, everyone back in the room, started again | 18:18:12, 18:18:36 | PASS |
| Three players gathered at the owner's Roundtable | start 18:18:36, all loaded 18:18:57 (21 s; 2 s with two games) | PASS |
| Force start, departure, one session of three (one Host, two Clients), mode Arena in all three | 18:19:00, 18:19:10, 18:19:14 | PASS |
| The Arena loads, rounds, teammates, watching | all four games closed between 18:19:50 and 18:19:54, 41 to 44 s after the departure; the Arena takes 26 to 39 s with two games | NOT SEEN |
| The boxes of the room screen | not in the logs | Leonardo's eyes |

The end is the usual one of a game that is closed: "players: none", then the known crash on quit (0xC0000374; one of the four 0xC0000005) seconds later, also in the
fourth game, which was in no match. No error line before it. Leonardo closed them himself. Whether the departure was stuck or only slow is UNKNOWN.

Also seen:
- The third player entered a room of 2 that was full (18:14:33) and got a place only when the owner chose size 3 (18:14:43). The emulated Steam
  seems to ignore the member limit and the "free places" filter; real Steam refuses the entry `[HYPOTHESIS for our call, not run there]`. Leonardo saw it too and wants an error for that player: **fixed the same
  day**, "This room is full", and a full room is not in the list. Simulated with a Steam that ignores the limit (272 checks in all), not run in the game.
- 11 to 12 s after the cancelled start both guests still entered the owner's abandoned game lobby (late invites). The next start worked anyway.

## Fifth part, three players, matches played (19:04 to 19:22): PARTIAL

Leonardo alone, three instances, emulated Steam, DLL of 18:33 (sha256 `8b7447e62766c211`), game 1.3.3.0. He says the matches themselves were fine. Logs
copied to `.claude/experiments/2026-12-14-custom-3p/`: `1a139f1a` (nro1), `4d4d90b4` (nro2, the owner), `51537dbb` (nro3).

| What | Evidence | Result |
|---|---|---|
| A full room is not in the list | nro1 searches at 19:04:42 and 19:04:45: 0 rooms; size 3 chosen 19:04:50: 1 room | PASS |
| "This room is full" for who tries anyway | not tried | NOT SEEN |
| Arena 2 against 1 loads for three | departure 19:07:12, loaded 19:08:02 to 19:08:05 | PASS |
| Three rounds, same score in the three games, 2-1 for the player alone | 19:09:31, 19:10:25, 19:11:07 | PASS |
| A beaten player watches the teammate, then is back for the next round | nro2 rounds 1 and 3, nro1 round 2 | PASS |
| The next match in the same room | Battle Royale Solo 19:12:00: never started, see below | **FAIL** |
| Battle Royale with three from the room | 19:14:13, loaded 19:15:12; downs, kills, drops, respawns in the three games | PASS, not played to the deathmatch |
| The owner's game closes: the room closes for the others | closed 19:19:55; at 19:21:10 and 19:21:33 the guests still open the room, with the owner in it | **FAIL** |
| Quitting to the main menu leaves the room | nro1 and nro3 had no player for 57 s and 21 s (no other load in the last 40 logs passes 15 s, but for the two known quits), then "Your room is still open". The mod logged no arrival at the main menu | **FAIL** |
| Duo, teammate revive | not played | NOT SEEN |

**The match that never started.** At 19:12:02 nro2 and nro3 had all three players loaded; nro1 had only nro3, and never the owner, for 93 s. A game
says "here" only when it sees everybody, so nro1 never did, and neither Force start nor everybody's Ready could pass. nro1 leaving the room made
the owner's game drop its party; the next start made a new one and all three met in 2 s (19:14:01). Why nro1's game missed the owner:
`[HYPOTHESIS]` the owner's game ended the old party (19:11:33.44) while nro1 was still loading the Roundtable (there at 19:11:33.55), so that game
kept a dead connection. nro3 was back 3 s before and had no problem; with two players a second match always worked.
Meanwhile the screens misled: the owner read "already about to start", nro1 counted 3/3 ready.

**The room that stayed.** The emulated Steam keeps a closed game in the lobby, as owner too, for at least 110 s; what real Steam does there is
UNKNOWN. The mod believes Steam's list and has no sign of life of its own. The main menu: UNKNOWN why `MainMenuService` did not fire, the static
reading of MEMORY_MAP §34 does not explain it; it was never seen to fire in a game.

**Changed after this run (not run in the game yet,** DLL sha256 `d44469ac644b8ffd`**):** the party ends only when everyone is back, and is made again when a
game stays stuck; signs of life in the room; Force start with no countdown; the main menu is followed through three of its steps. Simulation: 345
checks for the room, 58 for the Arena, all OK. The test is CUSTOM_MATCHES §10c.
