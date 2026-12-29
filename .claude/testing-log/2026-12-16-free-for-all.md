# 2026-12-16 — Arena Free-for-All (C#), three instances

Build: branch `csharp-migration`, uncommitted FFA work (TASKS ARENA-FFA), `nclab start 3` (emulated Steam, one PC). Ids …438 (lab1),
…439 (lab2), …440 (lab3). Logs `nightclash-i1-5ab335fa`, `nightclash-i2-eeb5dbaf`, `nightclash-i3-ac15a1db` in the mod's publish folder.
Played by Leonardo through the game's UI only.

## Queue: three singles, 40 s fill wait — PASS

- Search on the Free-for-All card at 15:51:02 / :11 / :17; the third made it 3 and …439 (queue owner) wrote the start time at 15:51:19;
  all three toasted "3 players, starting in 40 s". The match went at 15:51:59, exactly 40 s later, host …439, roster one team per player.
- Expedition loaded on all three (15:52:54-57), spawns 1 / 2 / 3 of 3 on the circle: (0, 16.6) yaw 0, (13, -5.9) yaw 120, (-13, -5.9)
  yaw 240; every game reached its spawn and the screen came back. Leonardo: spawns and cameras looked right.
- Rounds, the same in all three logs: R1 lab2 won, R2 lab3 won, R3 lab3 won. lab3 WON 2-1, lab1 LOST 0-2, lab2 LOST 1-2, all back at the
  Roundtable. A player out while two still fought went to watch them (`watching player …`) every time.

## Custom room, mode Free-for-All — PASS

lab3's room (listed as "Free-for-All 1/3"), start at 15:56:29 with teams `…440;…438;…439;;;` (the empty teams of a 6-team mode are
harmless: spots come from the player list, 1 / 2 / 3 of 3). lab3 won 2-0, the other two LOST 0-2, back at the Roundtable.

No exception in any log. The only ERROR lines are the expected "no join link (emulated Steam)" on the lab.

Open: real Steam with 3+ players (TASKS ARENA-FFA acceptance 3); a party of 3 and 4-6 players not tried.
