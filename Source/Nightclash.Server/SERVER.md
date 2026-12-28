# Database (Postgres)

One file per table in `tables/`, for the `nightclash` database on the Lightsail box. Run them in this order (later tables point
at earlier ones) as the `nightclash` user. A new database needs only these files, not the changes below:

| File | Table |
|---|---|
| `tables/players.sql` | `players` |
| `tables/matches.sql` | `matches` |
| `tables/player_characters.sql` | `player_characters` |
| `tables/player_matches.sql` | `player_matches` |
| `tables/player_presence.sql` | `player_presence` |
| `tables/log_files.sql` | `log_files` |
| `tables/releases.sql` | `releases` |
| `tables/player_sessions.sql` | `player_sessions` |
| `tables/player_loadouts.sql` | `player_loadouts` |
| `tables/character_events.sql` | `character_events` |
| `tables/combat_events.sql` | `combat_events` |
| `tables/match_events.sql` | `match_events` |

## The local database

F5 uses a database of its own on the developer's PC, never the real one. Once per PC, with Postgres installed (it asks for the `postgres`
user's password):

```powershell
& "C:\Program Files\PostgreSQL\17\bin\psql.exe" -h localhost -U postgres -f Source\Nightclash.Server\Database\CreateLocalDatabase.sql
```

```powershell
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Database=nightclash_local;Username=nightclash_local;Password=nightclash_local" --id nightclash
```

- The password is in the repository on purpose: this database only has test data and never leaves the PC.
- F5 on **"Nightclash.Web + Server"** runs the site too, at `http://localhost:5290`. `launchSettings.json` sets `Web__Url` to it, over the
  user secret. To open the admin pages there, sign in once and set `is_admin` on your own row of the local database.
- A new table also goes into `CreateLocalDatabase.sql`, and a change below also has to run on the local database.

## Queries to read the tables

`Database/Queries/` has one query per table to paste into the database client. It only reads, and shows names instead of numbers: the
event's name, the player, the team. A new value in an enum of Nightclash.Shared also goes into its `CASE`; until then the number shows.

## Changes to apply on the server

Each file is the table's current shape. When a file changes, run the matching `ALTER` on the server (as the `nightclash` user):

| Date | Change | Run |
|---|---|---|
| 2026-12-16 | `players`: the heartbeat's mode and team size | `ALTER TABLE players ADD COLUMN mode smallint, ADD COLUMN team_size smallint;` |
| 2026-12-19 | `players`: `name` becomes `steam_personaname` | `ALTER TABLE players RENAME COLUMN name TO steam_personaname;` |
| 2026-12-19 | New tables `player_characters`, then `player_presence` | Run `tables/player_characters.sql`, then `tables/player_presence.sql` |
| 2026-12-19 | `player_characters`: new column `save_slot`, 0 for the characters made before it | `ALTER TABLE player_characters ADD COLUMN save_slot smallint NOT NULL DEFAULT 0; ALTER TABLE player_characters ALTER COLUMN save_slot DROP DEFAULT;` |
| 2026-12-21 | New table `log_files` (the log uploads; replaces `logs`); on the server the volume `nightclash-blobs` mounted at `/app/blobs` and the env var `Blobs__Directory=/app/blobs` | `DROP TABLE IF EXISTS logs;`, then run `tables/log_files.sql` |
| 2026-12-21 | `players`: who may play the beta | `ALTER TABLE players ADD COLUMN has_beta_access boolean NOT NULL DEFAULT false;` |
| 2026-12-21 | New table `releases`; on the server the env var `Release__PublishKey` | Run `tables/releases.sql` |
| 2026-12-21 | New table `player_sessions` (the Steam sign-in) | Run `tables/player_sessions.sql` |
| 2026-12-22 | The beta upload's Basic Auth: env vars `Admin__User` and `Admin__Password` | No SQL |
| 2026-12-23 | `players`: who may open the admin pages of the site; env var `Web__Url` (user secret `Web:Url` locally), the site's address with no slash at the end. **Both before the new server goes up**: without them it does not start, or nobody can sign in. The first admin is set by hand; since 2026-12-28 an admin sets the others on the player's page of the site | `ALTER TABLE players ADD COLUMN is_admin boolean NOT NULL DEFAULT false;` |
| 2026-12-23 | `player_matches`: the party the player searched with. **Before the new server goes up**: without the columns no match is saved | `ALTER TABLE player_matches ADD COLUMN party_leader_id bigint REFERENCES players (id), ADD COLUMN party_size smallint;` |
| 2026-12-23 | `releases`: what the release is of (`ProductType`: 0 = mod, 1 = launcher), and Seamless Co-op is empty for the launcher. **Right before the new server goes up**: the new server cannot read the releases without the column, and the old one cannot take a new release with it | `ALTER TABLE releases ADD COLUMN product_type smallint NOT NULL DEFAULT 0; ALTER TABLE releases ALTER COLUMN seamless_coop_version DROP NOT NULL; ALTER TABLE releases ALTER COLUMN seamless_coop_sha256 DROP NOT NULL; ALTER TABLE releases DROP CONSTRAINT releases_version_key; ALTER TABLE releases ADD UNIQUE (product_type, version);` |
| 2026-12-27 | `log_files`: the player who sent the log. The rows from before get theirs from the Steam ID in `file_path`. **Right before the new server goes up**: the new server cannot save a log without the column, and the old one cannot with it (the launcher sends what failed again later) | `BEGIN; ALTER TABLE log_files ADD COLUMN player_id bigint REFERENCES players (id); INSERT INTO players (steam_id) SELECT DISTINCT substring(file_path FROM '7656\d{13}')::bigint FROM log_files ON CONFLICT (steam_id) DO NOTHING; UPDATE log_files SET player_id = players.id FROM players WHERE players.steam_id = substring(log_files.file_path FROM '7656\d{13}')::bigint; ALTER TABLE log_files ALTER COLUMN player_id SET NOT NULL; COMMIT;` |
| 2026-12-28 | The names of the players whose mod does not send them (up to v0.4.8) come from Steam: env var `Steam__ApiKey` (user secret `Steam:ApiKey` locally), made on steamcommunity.com/dev/apikey. Without it the server runs and logs a warning, and those names stay empty. The server goes up before the site | No SQL |
| 2026-12-28 | `combat_events`: the bot who killed or downed the player (1 = "Bot 1"). **Before the new server goes up**: without the column no match with a kill, a down, a death or a revive is saved | `ALTER TABLE combat_events ADD COLUMN by_bot smallint;` |
