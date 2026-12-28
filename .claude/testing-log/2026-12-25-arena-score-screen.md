# 2026-12-25: score, match point and held downs in the Arena, two lab instances

Game 1.3.3.0, Arena 1x1 through the queue, played by Leonardo (logs `nightclash-i1-220da7bd`, `nightclash-i2-558648ac`). Three matches, 8 rounds.

- PASS (Leonardo): the big countdown, the score between the rounds (its black background was missing, see the last run), "MATCH POINT" and "FINAL ROUND".
- PASS (log): 12.4 to 12.6 s from the fall to the next "FIGHT!" (score at 3.8 s, the loser up at 7.5 to 7.8 s, on the spawn at 7.9 s).
- PASS (log): in 7 of the 8 rounds the loser stood up and was never finished.
- FAIL (Leonardo, log): match 3, round 1, a player who should have stood up died. The Revenant took one hit (840 to 681 HP) and, by the 898
  downed frames, went down right then with that HP. The round only looked at HP 0, so it went on for 15 s; 11 hits on the downed player were
  all ignored. When the bleed-out ended they stood up by themselves, the revive guard took it for a rival's revive and set their HP to 0.
  Why they fell with HP left: UNKNOWN, once in all the logs kept. The log now says more when it happens.
- That death cost no time: back after 7.2 s through the game's respawn, "FIGHT!" at 12.5 s.
- FAIL (Leonardo): "DAY 1" came over the first round's countdown.
- Changed after this run, not tested yet: a down ends the round whatever the HP, no HP is taken in the Arena, the loser stands up 0.3 s after the
  score comes, "DAY 1" is off in the Arena.

**04:28 to 04:32, with those changes** (logs `nightclash-i1-c30723a9`, `nightclash-i2-227ebffa`). Two matches, 5 rounds, 2-1 and 2-0.

- PASS (Leonardo, log): "DAY 1" no longer shows in the Arena; its banner is given back at the Roundtable.
- PASS (log): all 5 losers stood up, nobody died. 12.6 to 13.2 s from the fall to "FIGHT!".
- PASS (log): two falls with 196 of 840 HP left ended the round at once on both games. All three falls with HP left (this run and match 3 above)
  came on the 4th hit in a row, 159 to 163 HP each, of a rival with the Eclipse Shotel; with the starting weapons the loser fell at HP 0. Most likely
  Death Blight, a kill at any HP: HYPOTHESIS, not read from the weapon's data.
- FAIL (Leonardo): the loser is still seen starting to stand up. On the winner's game they had half their HP back (the get-up has begun) 0.2 s after
  that game asked for the score. The real reason: next run.

**04:42 to 04:43, the loser stands up 0.8 s after the score comes** (logs `nightclash-i1-30be5ac2`, `nightclash-i2-70b4b451`). Two rounds, 2-0.

- FAIL (Leonardo): the loser is still seen standing up, though now 0.9 to 1.0 s after the score was asked for (log).
- Cause: the score never had its black background, in any run. The rectangle was 5760 pixels wide and a shape's edge in a menu file has at most
  3276, so the shape written was broken. The check of the build read the shape's declared size, not its edges.
- Changed after this run: the rectangle has the stage's size and is placed 3 times as big, the build fails on an edge
  that is too long, the wait is 0.5 s. ffdec draws the background in black over the whole frame.

**With the black background** (Leonardo, two lab instances; logs not read)

- PASS (Leonardo): approved, he likes the score on the black screen.

**Sounds on the countdown and the score** (Leonardo; logs not read)

- PASS (Leonardo): approved as they are. Which sounds: `ArenaCountdown`, `ArenaScoreScreen`.
