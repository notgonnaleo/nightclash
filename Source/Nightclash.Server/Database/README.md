# Database (Postgres)

One file per table in `tables/`, for the `nightclash` database on the Lightsail box. Run them in number order (later tables point
at earlier ones) as the `nightclash` user:

| File | Table |
|---|---|
| `tables/1_players.sql` | `players` |
| `tables/2_matches.sql` | `matches` |
| `tables/3_player_matches.sql` | `player_matches` |
| `tables/4_logs.sql` | `logs` |
