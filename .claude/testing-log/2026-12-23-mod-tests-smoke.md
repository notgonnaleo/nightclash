# 2026-12-23: smoke test of the Mod after the unit test work (branch `mod-unit-tests`)

Build: commit `22df1a96`, Nightclash.Mod.dll `daceec5057456f9d` (13:09), game 1.3.3.0. Two lab instances on one PC, played by Leonardo through
the game's UI, 13:09 to 13:21. Our server was off. Logs: `.claude/experiments/2026-12-23-mod-tests-smoke/`.

## Run 1: PARTIAL (the end of a Battle Royale and the reports to the server are not covered)

- PASS, custom room, Arena: created, found in the list, entered, team changed, both ready, three rounds. Both games agree: lab1 won 2-1.
- PASS, queue, Arena Solo: loadout chosen at Commence on both, match found, each loadout applied, lab1 won 2-0 on both games.
- PASS, room, Battle Royale Solo: hawk crossing, Sites of Grace locked in the fight, downed, killed, 1 item dropped, respawn on a hawk
  with the starting loadout. Killfeed and score agree on both games.
- NOT COVERED: the deathmatch and the end of a Battle Royale. Both games went to the main menu right after the first respawn.
- NOT COVERED: matches, events, presence and loadouts on the server (every call refused, `localhost:5126`), so also the party columns.
- `[CLOCK] this PC's clock is right` on both. No proof of a correction: the lab uses a Steam emulator.
- No panic. The only ERROR line, `no join link`, is the lab's usual one (older runs have it too).
- Seen: lab2 put a loadout on after the room's match had started and fought with the starting weapons. The Arena loadout is locked
  when the match is found, so this is the rule; the toast then says "Load one at the Roundtable".

## Run 2: PARTIAL (no winner in the Battle Royale, so the victory is not covered)

Same build, server on this PC (`localhost:5126`), 13:40 to 13:46. Battle Royale Solo through the queue. The clock was moved twice from the
console (to 23:58:30) to reach the deathmatch.

- PASS: queue, match, downed, killed, 1 item dropped, respawns, kill runes only for the killer, Day 1, Day 2, deathmatch, defeat, player held
  dead until the result, back at the Roundtable.
- PASS: loadouts, events and the match sent by both games, no `[API]` failure. What the database holds was not read.
- NOT COVERED: a victory. The tide took both players, 2.1 s apart (lab1 13:45:13.3, lab2 13:45:15.4), and both games said "lost". Same as
  2026-12-13 02:17. The games do not agree on the winner: lab1 reports lab2, lab2 reports nobody.
- DEFECT, not from this branch (also 2026-12-18 18:08): after every decided Battle Royale both games show "Connection lost: the match ended"
  and load the Roundtable a second time. `BattleRoyaleEndModule` forgets the result when the expedition unloads, so
  `MatchmakingModule.WatchMatchSession` counts the normal way back as a lost session.

## Run 3: PARTIAL (the games were at the main menu before the Roundtable came back)

Uncommitted build of 13:56:53 (the "Connection lost" fix and the console command `win`), server on this PC, 13:57 to 14:00. Battle Royale
Solo through the queue, ended with `win` on lab1 37 s after the start.

- PASS: both games agree, lab1 won and lab2 lost.
- PASS: no "Connection lost" for the 13 s (lab1) and 15 s (lab2) after the expedition closed. In run 2 it came after 5 s.
- NOT COVERED: the way back to the Roundtable (once, not twice) and the match sent to the server. Both games were at the main menu 13 to
  15 s after the expedition closed (a normal way back takes 6 to 9 s). The log does not say why.
- NOT COVERED: a victory by being the last one standing: `win` skips that rule.

## Run 4: PASS for the "Connection lost" fix, one new defect

Uncommitted build of 14:08:29 (the console command `deathmatch` instead of `win`), server on this PC, 14:08 to 14:14. Two Battle Royale
Solo matches through the queue. The log shows the deathmatch started on lab2 only, in both matches.

- PASS: lab2 won match 1 and lost match 2. Both times it went back to the Roundtable once, with no "Connection lost", 8 s and 16 s after
  the expedition closed (the old code warned after 5 s).
- PASS: both games sent both matches to the server.
- EXPECTED: lab1 showed "Connection lost" in both matches. It was not in the deathmatch, so for it the match was still on when lab2 left:
  it was the host and stayed alone for 5 s.
- DEFECT: lab1 sent 1 kill for match 1 and had 0. After the lost session its player gets the session id the other player had, and the
  match report reads the score by that id (`MatchReportModule.GetScore`). Fixed after this run (the score is read only while the player
  has their own Steam id), not run in the game.
- NOT COVERED: both games in the deathmatch in the same match.
