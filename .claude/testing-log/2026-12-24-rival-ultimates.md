# 2026-12-24: ultimates against a rival in the Arena, two lab instances

Game 1.3.3.0, Arena 1x1 through the queue, played by Leonardo. How it works: MEMORY_MAP §38 (team table) and §39 (beast and family).

**15:55 to 16:11, rivals set as only enemies** (three matches; Revenant x Executor: logs `nightclash-i1-0d29f5f9`, `nightclash-i2-fdeba924`)

- PASS (Leonardo): the Undertaker's bonus ultimate no longer comes from a rival's ultimate, and Duchess's invisibility no longer reaches the rival.
- PASS (log): a rival dies 8 to 10 s after the Revenant's ultimate, which lasts 15 s: they no longer get her immortality.
- FAIL (log): the Executor's beast took no HP from the rival.

**16:30 to 16:32, beast and family marked as rivals** (Revenant x Executor: logs `nightclash-i1-9b88c5d6`, `nightclash-i2-ad82eca2`)

- PASS (log, Leonardo): the beast hurts the rival, 840 to 6 HP in round 1 and 840 to 7 in round 3, the same numbers on both games.
- NOT COVERED: the rival hitting the beast (the beast's HP stayed at 2000).
- FAIL (Leonardo, log): the Revenant's family. The mod marked one character per player, the beast: it did not look at the places where the
  family is kept. Changed after this run.

**17:21 to 17:26, the places of the family included** (Revenant x Executor: logs `nightclash-i1-5f303636`, `nightclash-i2-47d6c6fd`)

- PASS (Leonardo, log): the Revenant's family works against the rival. 4 characters marked per rival on both games (the family of 3 and
  the beast). In round 2 the Executor went from 1000 to 852 HP in small hits after her ultimate. The log does not say who made each hit.
- PASS (log): the beast still works, 840 to 181 HP in round 1. HP is the same on both games.
- NOT COVERED: the rival hitting the beast (its HP stayed at 2000 again), and Battle Royale.
