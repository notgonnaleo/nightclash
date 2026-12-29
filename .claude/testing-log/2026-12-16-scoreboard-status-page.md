# 2026-12-16 — K/D scoreboard in the Status page (C#), two instances, Arena 1v1

Build: branch `csharp-migration`, uncommitted scoreboard work (SCOREBOARD §10), `nclab` with two instances (emulated Steam, one PC).
Logs `nightclash-i1-93e14b87`, `nightclash-i2-3828d619` in the mod's publish folder. Played by Leonardo through the game's UI only.

## Run 1 (17:29): hook on PlayerStatusViewItem's slot `exe+0x2C49B18` — FAIL

Hooks installed and the scoreboard switched on in both games, the `02_070_status.gfx` override loaded (me3 log), but the page showed the
game's rows unchanged ("Lv. 15", no numbers): this page does not draw rows through that slot.

## Run 2 (18:01): hook on the row fill call `exe+0xA99E9F` — PASS

- Both games: `Status page rows hooked at exe+0xA99E9F`, the scoreboard on with two players (own handle and one rival), then
  `the game fills a Status row: handle …, scored` for both rows; the rows are filled again about every 0.5 s while the page is open.
- Leonardo's screenshot after rounds: own row "0 kills, 2 deaths, You", rival row "2 kills, 0 deaths", the level hidden; "it updates in
  real time".
- Not checked: that a rival's row shows the local player's equipment and right panel; Battle Royale; real Steam.
