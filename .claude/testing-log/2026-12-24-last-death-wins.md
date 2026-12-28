# 2026-12-24: the last death wins a Battle Royale, two lab instances

Uncommitted build of 13:02 (DECISIONS 2026-12-24), game 1.3.3.0, played by Leonardo, 13:02 to 13:08. Logs `nightclash-i1-8083c0ae`,
`nightclash-i2-7065dc5c`. Battle Royale Solo through the queue, `deathmatch` typed on lab2 only.

- PASS (log): both players died, lab1 2.7 s before lab2. lab2 found nobody standing, compared the two deaths and won as the last to die.
- PASS (log): the winner was already dead, and the win ending ran: the expedition closed 10.8 s after the result.
- NOT COVERED: both games naming the same winner, and the death time sent between them. `deathmatch` works in one game only, so lab1 was
  not in the deathmatch: it respawned, and showed "Connection lost" when lab2 left. lab2 used the death it saw itself.

Leonardo closed the item with this (hard to test by hand); the comparison and the message are covered by unit tests. To see it with both
games: type `deathmatch` in both consoles before the deaths.
