# 2026-12-28: Arena with friends and bots, first run (BOTS-5)

Arena 3v3, two instances on one PC (`nclab`), game 1.03.3, C# mod, Leonardo. Logs `nightclash-i1-dd82e094` (host), `nightclash-i2-968fa2c0`.
Host + Bot 1 + Bot 3 against the other player + Bot 2 + Bot 4. Two rounds, 0-2 for the host. **PASS with two problems.**

| Question | Result |
|---|---|
| The same bots, HP, deaths, score and K/D on both? | **Yes**: 4 of 4 bots in both rounds, deaths within 0.3 s, K/D equal in both logs |
| Do the other player's hits count on a bot? | **Yes**: Bot 3 died to them in both rounds, and the feed named them |
| Does the host's game keep the bots? | **Almost**: Bots 1 and 3 had no owner once, 13:57:48.760, 1.7 s after their creation, and were taken back in the same tick. Never the other game |

Problems, both with a change written and **not run**:

1. Host, end of round 1: black screen, then a second death. Their last teammate fell 1 s after they left for the bench, so there was nobody to watch.
   The screen only came back with somebody to watch, and at the score the body got its gravity back on the bench, 120 m outside the arena: it fell to
   y -237 and the game had to respawn it. About 11 s from the end of the round to the spawn. Now the player goes back to where they fell.
2. Round 2: Bots 1 and 3 had not moved 2.0 s after the start; Bots 2 and 4 had walked 6 m. The cause is **UNKNOWN**. They are the two that had lost
   their owner, but that was 3.6 s before the start and over in one tick; without it bots also stand for about 1 s in other rounds. Tried: a bot that stands
   for 1.5 s with its opponent more than 14 m away has to decide again (see the second run).

Not a problem: "Start match" did nothing for a Battle Royale with a friend and bots. The room refuses that until it is built (Leonardo: leave it).

## Second run, 14:23 to 14:27

The same room, three rounds, 1-2 for the host. Logs `nightclash-i1-cf1e083d` (host), `nightclash-i2-96fc825c`. **PASS**: the same bots, deaths, score and K/D
in both logs, HP equal or lower in the sample 1 s later, no bot without an owner, no crash.

- Black screen at the end of a round: **not shown**. Whoever fell had a bot alive to watch for 10 s or more, so the changed code did not run.
- Bots that stand at the start: no freeze. Every bot had left its spawn 2.8 s after the start or earlier, also the two that had lost their owner in the
  first run. Bots need 1 to 2 s to start walking, so 1.5 s is too short a limit: the "decides again" order went to all 4 in rounds 1 and 3 and to 2 in
  round 2, 1.1 s after the fight began. Nothing shows that it helped: taken out again (Leonardo).
- Found: a player who watched is back 4.0 s after the watching ends when they stand up, but 7.5 to 8 s when the game respawns them. The second happened to the
  guest in both rounds they fell in, and in 9 of the 15 cases of all logs on this PC, matches without bots too. Both players wait for it. Cause **UNKNOWN**.
  What the logs show: by the role logged for the match, guests who watched were respawned in 7 of 9 cases, hosts in 2 of 6. For every player who watched, where
  the log has the line, the down is over about 4.8 s after the fall (`down over`), when their body is hidden for the watching, and not at the stand-up.
  `[HYPOTHESIS]` hiding the body ends the down for the game, and when it is shown again at 0 HP the game goes on with a death. The mod now logs each change
  (`[ROUND] beaten player:`), to see it in the next run.

## Third run (14:39 to 14:44): why the game respawns a beaten player

Arena 3 against 3, two games on one PC, 2 bots each side. Logs `nightclash-i1-c005acbd` (host) and `nightclash-i2-e0391c39` (guest).

- PASS (log): three rounds, 2-1 for the guest's team; score, kills and deaths the same on both.
- FOUND: the cause of the long black screen. Three times a beaten player watched. Each time the down ended when the body was hidden, and a new one began when it
  was shown again behind the score, still at 0 HP. Twice the player could stand up (about 4 s). Once, the host in round 3, that down was over after 0.1 s and the
  game respawned them (8.3 s after the score came up). MEMORY_MAP §6.
- CHANGED after it: the player stands up on the bench, where nobody sees it, before being hidden, and watches with 1 HP. Bots leave out who is out of the round,
  and the revive guard stays off until the player is up. Unit tests pass (686); run in the game in the fourth run.
- To check next: `the local player stood up` before `watching player`, no `respawn brought the local player back`, and no bot walking to the bench.

## Fourth run (14:54 to 14:58): standing up on the bench

Same setup. Logs `nightclash-i1-4312437b` (host) and `nightclash-i2-62eef0d4` (guest). The guest watched in round 1, the host in rounds 2 and 3.

- PASS (log): 3 of 3 stood up on the bench before being hidden, none came back by the respawn. The next round's countdown started 5.8 s after the score came
  up, both times (third run: 6.3 s with a stand-up behind the score, 11 s with the respawn).
- PASS (log): score 2-1, kills and deaths the same on both. No bot left the arena in any round (positions logged every 5 s).
- COST: the player starts watching about 7.8 s after the fall, 5.4 s before the change: the get-up takes 3.6 s on the black screen.
- NOT COVERED: a round that ends before the player has anybody to watch.
