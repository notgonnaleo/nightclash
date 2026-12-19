# 2026-12-19: heartbeat writes players, player_characters and player_presence (CLOUD.md §9)

Build: branch `api`, uncommitted. Server run locally (`dotnet run`, profile http) against the real database; mod built with
`NightclashApiUrl` = `http://localhost:5126`. One game, Seamless Co-op, played by Leonardo through the game's UI; results read with SQL.

## Run 1 — PASS

- Character "leo" (slot 0): new `player_characters` row 88, presence state 1 (menu) pointing at it, `steam_personaname` filled.
- Character "leo2" (slot 2): new row 89, presence moved to it.
- Back to "leo": presence back on row 88, `last_seen_at` refreshed, no new row.
- Not checked: the title screen (presence with no character), the searching / in-room / in-match states, `GET /v1/stats`.
