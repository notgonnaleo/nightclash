# 2026-12-27: animations and a moving text on a screen of ours (one instance, game 1.3.3.0)

Leonardo, 13:52, at the Roundtable, on `58e24ae6` plus the uncommitted stage 1 of the UI editor (UI_EDITOR §8). Console: `animation_test`.
Log: `nightclash-811bb70c`.

| What | Evidence | Result |
|---|---|---|
| The screen opens with its new layout | `99_002_animation_test` on the screen 36 ms after the window | PASS |
| An animation the game plays by itself, over and over | Leonardo: works | PASS |
| An animation the mod plays with a button | 17 presses, 17 plays; Leonardo: works | PASS |
| Pressed again while it still plays | presses 0.15 s apart, the animation lasts 1.5 s; no error | PASS |
| A text the mod moves | 10 moves between x = 800 and x = 1500; Leonardo: works | PASS |
| Opened a second time | the log has one opening | not tested |

From the press to the mod's answer: 3 to 94 ms, the wait for the mod thread's next tick. No error in the log; the local server was off (`v1/presence failed`).
