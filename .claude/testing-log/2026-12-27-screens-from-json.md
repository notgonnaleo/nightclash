# 2026-12-27: our screens made from JSON (one instance, game 1.3.3.0)

Leonardo, 14:19 to 14:20, at the Roundtable, on `1638678c` plus the uncommitted stage 2 of the UI editor (UI_EDITOR §8). Log: `nightclash-8943510d`.

| What | Evidence | Result |
|---|---|---|
| Scoreboard, `scoreboard_test duo` and `arena`: rows moved and hidden whole | both opened with `99_001_scoreboard`; Leonardo: works | PASS |
| `animation_test`: the three boxes | 6 plays, 10 moves; Leonardo: works | PASS |
| Custom room, alone in it | `99_000_room` on the screen 0.4 s after the room was made; Leonardo: works | PASS |
| Match clock, 3-2-1, score between rounds, Status page in a match, scoreboard after a real match | no match was played | not tested |
| Save icon under the clock | needs a match with the clock | not tested |

No error of the mod in the log; the local server was off (`v1/presence failed`).
