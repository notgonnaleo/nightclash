# 2026-12-27: an animation changed in the editor's timeline (one instance, game 1.3.3.0)

Leonardo, 17:00 to 17:01, at the Roundtable, on `a89ca7db` plus the uncommitted stage 5 of the UI editor (UI_EDITOR §8). Log: `nightclash-fa6a02a1`.

| What | Evidence | Result |
|---|---|---|
| `animation-test` changed in the timeline: the text BY ITSELF turns (180, 360, 720 degrees) and has a color mark (`#00CCFF`) | the marks are in `animation-test.json`; `99_002_animation_test.gfx` built 17:00 | PASS |
| It plays like that in the game | `"ANIMATION TEST" is on the screen`; Leonardo: works | PASS |
| The animation the mod plays still works | "Play the animation" pressed twice, `played 2 times` | PASS |
| A color that changes over time | only one color mark was made | not tested |
| The 3, 2, 1 changed in the editor, the match clock, the score between rounds | no Arena match in the log, `countdown.json` unchanged | not tested |

No error of the mod in the log; the local server did not answer (`v1/presence failed`).
