# 2026-12-27: the Duchess's clock takes HP from a rival (two instances, one PC)

Game 1.3.3.0, mod built from the tree that became commit `30fb83d8`, game data built at 20:05: `PlayerCommonParam` is vanilla (3 s remembered). Arena 1x1, 20:07 to 20:09.
Logs `nightclash-i1-fc1be05e` (lab1, the Duchess) and `nightclash-i2-df7717bf` (lab2, the rival, 820 HP).

- PASS (Leonardo): the clock works perfectly, as it does in the normal game.
- PASS (log): 6 repeated hits on the rival, and its HP was the same on both games after each one:

| Time | Hits before | Repeated by the clock |
|---|---|---|
| 20:07:51 | 115, 117 | 69, 70 |
| 20:08:05 | 115 first | HP 45 to 0, the rival fell and the round was won |
| 20:08:26 | 178 | 106 |
| 20:08:39 | 92, 92 | 55, then HP 44 to 0, the rival fell and the match was won |

- The share is 0.6 and not the 0.5 of the base skill: it fits the relic effect 7290000 (MEMORY_MAP §40). Which relics she had on is not in the logs.
- Before the fix, the same day at 19:49: the hits were shown again and the HP did not change on either game.
- NOT COVERED: two real PCs, Battle Royale, a teammate near the clock, the Revenant's family and the Executor's beast.
