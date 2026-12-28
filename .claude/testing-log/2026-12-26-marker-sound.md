# 2026-12-26: a rival's marker is silent, a teammate's is vanilla (two instances, emulated Steam, game 1.3.3.0)

Leonardo, one Battle Royale match, 12:35 to 12:38, on uncommitted changes over `0d6bf4cd`. Logs: `nightclash-i1-93a97d77`, `nightclash-i2-a05267ad`.

| What | Evidence | Result |
|---|---|---|
| The five new marker hooks go in | "marker received sound", "marker toast", "marker sound", "marker answer toast", "own marker answer toast" hooked, both logs | PASS |
| A rival's marker makes no sound and no toast; a teammate's has both | Leonardo: it worked. He did not say which kinds of marker (location, item) he tried | PASS |
| `changeteam` makes a rival a teammate | "is now a teammate" at 12:37:29 (i1) and 12:37:43 (i2) | PASS |
| `changeteam` back to rival | not in the logs | not tested |
