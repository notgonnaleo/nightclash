# 2026-12-27: the Free-for-All score between rounds (three instances, one PC)

Game 1.3.3.0, mod built from the tree of commit `8d4c8d31`. Logs `nightclash-i1-ed5a364b`, `nightclash-i2-f6af12e4`, `nightclash-i3-2f039e70`, custom room, 18:51 to 18:54.

- PASS (Leonardo): he saw the new screen and it worked.
- PASS (log): 4 rounds, first to 2. The three games wrote the same title and the same line each time:

| Round | Title | Players |
|---|---|---|
| 1 | LAB1 WINS THE ROUND | lab1 1 · lab2 0 · lab3 0 |
| 2 | LAB2 WINS THE ROUND | lab1 1 · lab2 1 · lab3 0 |
| 3 | LAB3 WINS THE ROUND | lab1 1 · lab2 1 · lab3 1 |
| 4 | LAB1 WINS THE ROUND | lab1 2 · lab2 1 · lab3 1 |

- PASS (log): lab1 won the match 2-1 on its own screen, the others lost it. The scoreboard at the Roundtable came up on all three, with the same numbers (kills 4, 2, 2; deaths 2, 3, 3).
- PASS (log): no error in the match. The two "no join link" errors are the lab's emulated Steam, before it.
- NOTE (log): the black screen was about 5 s longer after rounds 1 and 4. In both, one player who had fallen first and watched the rest came back by the game's respawn
  (7.7 s after the score came up) and not by standing up (about 4 s). In round 2 a player who also watched stood up. Why is UNKNOWN.
- NOT COVERED: two lines of players (5 or 6), a draw, a player who leaves, the overtime clock.
