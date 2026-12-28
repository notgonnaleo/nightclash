# 2026-12-28: Battle Royale with friends and bots, two games on one PC (BOTS-6)

Game 1.03.3, C# mod, branch `bots-v2` with uncommitted changes. BR Solo, 2 players and 4 bots, 15:14 to 15:22. Logs `nightclash-i1-fbe7c13f` (host) and
`nightclash-i2-457353f6` (guest). Leonardo moved the clock with the console three times (15:18:11, 15:18:23, 15:18:58), so the short days are not a fault.

**FAIL**: bots stood in different places in the two games, and the match had no end.

- PASS (log): each bot was played by one game (Bots 1 and 3 by the host's, 2 and 4 by the guest's). Level, HP and deaths the same on both, the same kill
  messages. A bot far from a player had no character in that player's game and still counted.
- FAIL, places: the copy of a bot was up to 420 m away from the bot. In all samples of all births the difference was (place where the copy was made) - (place where
  the bot was made), to a few metres. Cause: MEMORY_MAP §42, "The position that is sent". The Arena does not show it, because there every game makes a bot in the same place.
- FAIL, no end: Bot 3 (123 HP) and Bot 4 (274 HP) were alive with both players out and the circle closed. Two causes:
  - Bot 4 stood 500 m outside the circle from 15:19:05 on. `EscapeTide` puts a bot beside an enemy inside the circle; the guest's game had none loaded there, so
    the bot was told to walk, and stopped after 60 m.
  - The tide does no damage to a bot: Bot 4 kept 274 HP for over 3 minutes outside a circle of 40 to 0 m, Bot 3 kept 123 HP at radius 0.
- FAIL, not the bots: the host's player died at 15:19:21.7, 3.7 s before the deathmatch, and was dead when it began. The mod counted that as the defeat
  (15:19:26.2), but the game's comeback was already on its way, so the hold came too late. The player came back, fought on while "defeated" and killed Bot 1 (15:21:10).
- Seen, no effect found: a bot loses its owner every 3 s and is taken back, 54 lines. Mostly in its first 15 s or more than 200 m from its player.
- NOT COVERED: teams (it was Solo), a player who leaves during the match.

CHANGED after it (691 unit tests pass, not run in the game):
- A copy gets the birthplace the bot has in the game that plays it, at its creation and again once its body is loaded.
- In the deathmatch a bot outside the circle loses 34 HP a second, what the tide took from players (2026-12-10-br-units-1-2.md).
- A player who is dead as the deathmatch begins is not defeated by that death. Without a message from their own game another player now counts as out after 12 s
  dead, before 3 s: the game's comeback takes about 7 s.

## Second run, 15:37 to 15:42

BR Solo again, 2 players and 4 bots, the clock moved with the console. Logs `nightclash-i1-6854abba` (host) and `nightclash-i2-bf9c8731` (guest). **PASS**.

- PASS (log, and Leonardo on both screens): the bots stand in the same place. 131 samples: median 0 m apart, at most 8 m (the samples are up to 0.6 s apart).
  HP the same but for the hits in between. Also after hunts, and for copies made long after the bot.
- PASS (log): the match was decided, the same winner, K/D and kill messages on both. The four bots died in the tide, 20 to 55 s after the deathmatch began.
- Seen: Bots 2 and 3 stood still 228 m and 139 m outside the last circle until the tide killed them. They had an order to walk in. The clock jumped to the night, so they had
  under a minute for the way. To look at in a match with the normal clock.
- NOT COVERED: Duo with a bot teammate, players far apart for long, a player who leaves, a player dead as the deathmatch begins.
