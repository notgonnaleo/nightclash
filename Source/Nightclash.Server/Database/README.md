# Database (Postgres)

One file per table in `tables/`, for the `nightclash` database on the Lightsail box. Run them in number order (later tables point
at earlier ones) as the `nightclash` user:

| File | Table |
|---|---|
| `tables/1_players.sql` | `players` |
| `tables/2_matches.sql` | `matches` |
| `tables/3_player_matches.sql` | `player_matches` |
| `tables/4_logs.sql` | `logs` |

## Changes to apply on the server

Each file is the table's current shape. When a file changes, run the matching `ALTER` on the server (as the `nightclash` user):

| Date | Change | Run |
|---|---|---|
| 2026-12-16 | `players`: the heartbeat's mode and team size | `ALTER TABLE players ADD COLUMN mode smallint, ADD COLUMN team_size smallint;` |
