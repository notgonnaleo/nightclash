# 2026-12-24: stamina is spent in the Arena, two lab instances

Uncommitted build of 15:02 on top of `fb5717f0`, game 1.3.3.0, played by Leonardo, 15:16 to 15:20. Logs `nightclash-i1-dec014d7`,
`nightclash-i2-e54829f1`. Arena Solo through the queue, three rounds, 2-1.

- PASS (seen by Leonardo): stamina is spent in the arena.
- PASS (log): both games turned the cost on when they arrived in the arena (15:17:46 and 15:17:47), before the first round, and it stayed
  on through the three rounds.
- PASS (log): both games put the game's own rule back at the Roundtable (15:20:23 and 15:20:24).
- NOT COVERED: Free-for-All and teams (same code), and whether the ultimate charges by itself over time (MEMORY_MAP §37). The log does not
  record the stamina itself.
