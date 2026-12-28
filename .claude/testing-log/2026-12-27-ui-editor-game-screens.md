# 2026-12-27: a screen of the game changed in the UI editor (one instance, game 1.3.3.0)

Leonardo, 16:32, at the Roundtable, on `48ee9399` (stage 4 of the UI editor, UI_EDITOR §8). Log: `nightclash-bf322f98`.

| What | Evidence | Result |
|---|---|---|
| The pause menu opened in the editor, `TabList` dragged to the bottom and saved as `pause-test` | the file has only `{ "piece": "TabList", "x": 2, "y": 794 }` | PASS |
| F5 takes it to the game | `02_000_ingametop.gfx` built 16:31; Leonardo's picture: the chosen tab, F1 and F2 at the bottom, the other tabs and the band where they were | PASS |
| The summary line of the loadout menu, now from `loadout-summary.json` | menu published, no error in the log; Leonardo did not say if he looked at it | not confirmed |
| The match clock dragged over the HUD, seen in a match | needs a match | not tested |

No error of the mod in the log; the local server was off (`v1/presence failed`, `v1/loadouts failed`).
