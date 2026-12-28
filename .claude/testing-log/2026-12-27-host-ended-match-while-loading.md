# 2026-12-27: a match ended while a player was loading (real Steam, two PCs)

Mod 0.5.0-beta.6, game 1.3.3.0. Custom room, Arena 1v1, Samuel host. Logs `nightclash-af32d789` (Samuel) and `nightclash-c10127d0` (Leonardo, clock
about 49 s behind). Match `4cfafea0`. Times are Samuel's.

- DEFECT: Samuel ended up in the arena alone, Leonardo back at the Roundtable.

| Time | What the logs show |
|---|---|
| 21:22:48.0 | Samuel's expedition is loaded, he sees nobody |
| 21:22:53.2 | "this host lost every other player for 5 s": his mod asks for the way back |
| 21:22:54.5 | Leonardo shows in Samuel's game |
| 21:22:55.4 | Samuel's warp into the arena goes off, his session role turns to None |
| 21:23:02.5 | Samuel is on his spawn; Leonardo is seen at the Roundtable |
| 21:23:32.4 | "not ready after 30 s ... Going on anyway": a round against nobody, he quits to the main menu |

- Cause: the 5 s rule took a player who was loading for gone (TRAPS "Not seen is not gone").
- Second defect: `sessionLost` stayed on after he quit to the main menu, so the rule was off in the next match (`083439aa`). It worked only because of
  that: Leonardo took 8.2 s to show.
- Fix written the same day (MATCHMAKING §5), unit tests pass. NOT TESTED in the game yet: that the "I am here" messages arrive during a map load. In the
  next match between two PCs look for `nobody of the match here` and `the session is whole again after ... heard N ms ago` in the host's log: N under
  about 3500 means they do.
