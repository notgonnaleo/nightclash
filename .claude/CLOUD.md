# Cloud: player logs, match data, accounts later

Owner doc for everything the mod and the launcher send to our own server. Decided with Leonardo on 2026-11-11 (DECISIONS). Cards:
TASKS "Cloud (CLOUD-n)".

## 1. What and why

| Piece | Why | When |
|---|---|---|
| **Registering** a player | Every player gets a row (Steam ID, name) the first time their launcher or game talks to us: how many players, when they came, which versions | First (CLOUD-1) |
| **Logs** sent by the launcher | Every friend session costs a round of "send me your log" (FS 2026-11-07). The launcher sends them by itself, in beta and stable, and the player cannot turn it off (Leonardo, 2026-12-23; replaces the "Send logs" button) | Built 2026-12-23 |
| **Player count** (heartbeat from the mod) | How many play right now; "N online, M searching" in the launcher tells players when to queue (§9) | After registering, matches and logs (CLOUD-5) |
| **Match summaries** sent by the mod | Balance questions with numbers: BR length, Arena rounds decided by the time limit, crash rate per version | Server route first (CLOUD-1), the mod sends next (CLOUD-3a, CLOUD-3) |
| **Accounts** (optional) | A profile with past matches, Discord roles, bans | Later (CLOUD-4); never needed to play |

Not planned: rankings. The modded game runs without EasyAntiCheat and the result comes from the clients, so a ranking could be faked.

## 2. Stack (Leonardo, 2026-11-11; database confirmed 2026-11-26, DECISIONS)

- **One API service**, not several: C# ASP.NET Core Minimal API (.NET LTS), Dapper + Npgsql (DECISIONS 2026-12-04), a `BackgroundService` for retention.
  Code in `Source/Nightclash.Server/` of this repository (one repo, one PR flow). Logs, matches and later accounts are route groups in the same service.
- **Code layout** (Leonardo, 2026-12-04, DECISIONS): vertical slices. `Program.cs` only wires things up; `Features/<Name>/` holds
  one feature's routes and SQL (handlers call Dapper directly); `Models/` the request, response and row records; `Enums/` the enums
  stored as `smallint`. A repository and a service layer are the go-to once a feature needs them (logic shared by several features,
  or too big for its handler); a feature then moves to them as a whole, never half handler SQL, half repository.
- **Server** (DECISIONS 2026-12-03): Leonardo's AWS Lightsail box with **Dokploy**, shared with another project (2 GB RAM, about 230 MB
  free on 2026-12-03). The API is one Docker image (`cloud/Dockerfile`) deployed by Dokploy from this repository; Dokploy's Traefik
  gives HTTPS on a subdomain (`api.<domain>`, domain `UNKNOWN`, Leonardo to pick). Postgres is never reachable from outside.
- **Kept light, so the other project on the box is never starved:** the API container has a 128 MB memory limit (`DOTNET_GCHeapHardLimit` below it,
  workstation GC); no Postgres container of our own if the box already runs one: a `nightclash` database and a `nightclash` user that
  owns only it (never Dokploy's internal Postgres). Whether a Postgres already runs on this box: `UNKNOWN`; if not, one Postgres
  container capped at 128 MB (`shared_buffers = 32MB`, `max_connections = 20`). A 1–2 GB swap file on the box as a safety net. When the
  project grows: its own box or a bigger one; a move is restore + DNS.
- **Postgres** (not SQLite, DECISIONS 2026-11-26): the facts we query. Two roles: the API's (read/write on its tables) and a
  `SELECT`-only one for the website and admin tools later (§6).
- **Migrations** (Leonardo, 2026-12-03; replaces "EF Core migrations applied at start"): plain SQL files in
  [`database/`](../database/README.md), one per table, applied by Leonardo in number order as the `nightclash` user. Each file is
  the table's current shape; a change edits the file and Leonardo runs the matching `ALTER` on the server; git history tracks the
  changes (Leonardo, 2026-12-04). The API reads and writes the tables with Dapper (hand-written SQL, `ON CONFLICT` upserts). Tables
  stay small: few columns, `bigserial` ids (Leonardo, 2026-12-04).
- **Backups:** a nightly `pg_dump -Fc` of the `nightclash` database (Dokploy's scheduled backup or a cron on the box), copied off the
  box to a free S3-compatible bucket, 14 kept. A backup counts only once a restore has been tried: restore one into a scratch database
  before players' games send anything, and after any big migration. Twelve Weeks lost its database file to a power cut and only its
  backups saved it.
- **Uptime:** a free outside check calls `GET /v1/health` every few minutes and mails Leonardo when it fails.
- **Log files:** zip files on disk, the upload packed again with only the files that passed the checks (2026-12-21, built); a bucket
  (S3 API) if the disk fills. Same model as Leonardo's other API on the box: a Docker named volume of our own (`nightclash-blobs`,
  never the other project's `blobs`) mounted at `/app/blobs`, one folder per sort of file (`logs/<steam_id>/<yyyy-MM-dd_HH-mm>_<code>.zip`, when the log was written, in UTC, with `crash_` before the code for a crash of the launcher; `logs/<yyyy>/<mm>/` up to 2026-12-23), and the
  database keeps only that relative path. The folder is the setting `Blobs:Directory` (env var `Blobs__Directory=/app/blobs` in
  Dokploy, user secrets locally).
  Never inside Postgres (MB-sized blobs bloat backups and vacuum; nobody queries inside a log). Not in the nightly backup either:
  they live 30 days (§3.5) and a lost log is not lost data.
- **Releases** (2026-12-21): a stable zip stays on GitHub and the `releases` row only points at it; a beta zip is ours, in
  `releases/mod/<version>.zip` of the same volume, and a launcher beta in `releases/launcher/<version>.exe` (2026-12-23; a zip uploaded
  before that stays in `releases/`). The server makes the folders: never by hand, it does not run as root and could not write there. The launcher asks our API first and reads GitHub's `release.json` when the API does not
  answer.
- **Tests:** integration tests run against a real Postgres (Testcontainers where Docker runs, else a throwaway database on the dev
  box), never an in-memory fake or SQLite as a stand-in: they accept queries Postgres refuses.
- **Clients** (launcher, mod; C# since 2026-12-07) only speak HTTPS + JSON / multipart. The bodies are one set of records in
  `Source/Nightclash.Shared/Models/` (`Presence/`, `Stats/`, ...), used by the server and the clients alike; the enums
  (`PresenceState`, `MatchMode`) carry their wire text and their stored number. The mod reads and writes them through a
  source-generated JSON context (`Services/Api/ApiJson.cs`, snake_case: one line per model) because it is NativeAOT. The API URL is baked in at build time (§9). What they keep on the player's
  PC: §8.

## 3. Rules that keep it easy to maintain

0. **The API is an extra, never a need** (Leonardo, 2026-12-16, DECISIONS). If the server is down, the bill is not paid or the
   project is dropped, everyone still plays exactly the same. So:
   - the API is only written to: no rule, screen or matchmaking step reads anything from it (the heartbeat's `next_s` only paces
     the heartbeat); match ids come from the host, never from the server;
   - everything goes through `ApiClient.Post` (`Source/Nightclash.Mod/Services/Api/ApiClient.cs`): it sends in the background with a
     5 s timeout, never waits and never throws;
   - after a failure it sends nothing for 1 minute, doubling, at most 30 minutes: a server that is gone costs one failed request per
     half hour;
   - a build without an API address sends nothing; removing `Services/Api/`, `PresenceModule` and its line in `ModThread` must still
     compile and play;
   - what the player would miss stays on their PC first (§8: the match history), the server only gets a copy;
   - the launcher never waits for it to update or start the game; what it shows from the API (players online) just hides.
   Acceptance of every cloud change: a build pointed at a dead address plays like a build without one.

1. **The text log is never parsed into the database.** It is stored as uploaded and read by people. Anything that must become a
   number is sent as its own JSON with a `schema` version.
2. **Typed columns only for what we filter on**, the rest in a `jsonb` column: a new field needs no migration until we filter by it.
3. **No secret in the clients** (anyone can read it out of the exe). The server protects itself: size limits (log upload ≤ 8 MB
   gzip), a rate limit per IP, schema validation, unknown fields ignored. (A random key one install makes for itself, §6, is not
   such a secret: it is never in the exe and only proves "same install as before".) What the log route checks before it keeps a
   zip (Claude, 2026-11-24; the same guards Twelve Weeks' launcher-report server needed):
   - at most 30 entries and 64 MB unpacked in total, counted while unpacking (a zip bomb stops at the limit, not after);
   - entry names reduced to one flat safe file name (`[A-Za-z0-9._-]`), never a path, so `../` cannot leave the upload's folder;
   - only the expected kinds of file: `.log` / `.txt` / `.toml` / `.json` as text, `.dmp` (§3.8), screenshots only when their first
     bytes are really PNG / JPEG (the extension decides nothing);
   - nothing from a zip is executed or opened by a viewer on the server. Only an admin of the site can download it again, always as a
     file (Leonardo, 2026-12-28; before that it was never served back over HTTP).
   The rate limit is generous: 30 uploads per IP per hour. Twelve Weeks first had a stricter one and it blocked a player in the
   middle of a session; the size cap per upload is the real protection.
4. **Players are stored by Steam ID** (Leonardo, 2026-12-04; replaces "no personal data by default"): `players` keeps the SteamID64,
   the Steam name and the launcher's random `instance_id`. The Steam ID is **what the client says**, not proven (§6): good for counts
   and stats, never for anything a player could gain from (bans, rewards, public profiles) until accounts (CLOUD-4) prove it. It is
   personal data: before players' games send anything, the launcher shows a short notice and the site has a privacy page (wording:
   Leonardo). Logs are stored as uploaded (they hold the Steam IDs of the players in the match), read only by the site's admins, deleted after 30 days.
5. **Retention:** log files and their rows are deleted after 30 days; match rows are kept.
6. **Versioned routes** (`/v1/...`); a breaking change is `/v2`, the old route stays until no supported launcher uses it.
7. **An upload is never lost to a bad connection.** What did not arrive is sent again the next time the launcher opens, for up to 7 days.
   How it works: `Source/Nightclash.Launcher/LAUNCHER.md`, "Logs". Match summaries (CLOUD-3) do not need it: the local match history
   (§8) is their outbox.
8. **Crash dumps go with the logs when there is one** (Claude, 2026-11-24). The crash on quit (`0xC0000374`, STATUS "Known bugs")
   has no cause yet, and a dump is the evidence. Only a small minidump (`MiniDumpNormal`, no full memory, about 1 MB), only the
   newest one, only if it is younger than the newest log. Whether the mod or the game writes one today: `UNKNOWN`. A dump is
   process memory: it may hold a Steam ID in binary form that the launcher cannot hash (rule 4), so the launcher's notice has to say it too.
9. **The log code is a GUID** (Leonardo, 2026-12-04): random, never guessable. The player never sees it: the file is found by Steam ID.

## 4. API v1

| Route | Body | Answer |
|---|---|---|
| `POST /v1/logs` (built 2026-12-21; the launcher sends since 2026-12-23) | multipart: `meta` (JSON: `steam_id`, `created_at`: when the log was last written on the PC; `is_launcher_crash`, optional) + `file` (`.zip`, ≤ 8 MB) | `201 {"code": "<guid>"}`; `400 {"error": ...}` says why a zip was refused |
| `GET /v1/logs?page=1` (built 2026-12-28) | the sign-in of an admin; optional `steamId`, `search` (a part of the name, or a whole Steam ID), `onlyCrashes` | `200` one page of the logs, the newest first; `401`; `403` |
| `GET /v1/logs/{id}/file` (built 2026-12-28) | the sign-in of an admin | the zip, as a download; `404` when the log or its file is gone |
| `POST /v1/matches` | JSON: `steam_id`, `match_guid` (generated by the host at match start and sent to every game, the same in every game of the match), `mode` (`br` / `arena`), `team_size`, `started_at`, `ended_at`, and this player's `team`, `party_leader_steam_id` and `party_size` (null in a custom room's match), `kills`, `deaths`, `place` (BR), `rounds_won` (Arena) | `200` |
| `GET /v1/matches?page=1` (built 2026-12-28) | the sign-in of an admin; optional `mode` (`BattleRoyale`, `Arena`, `FreeForAll`), `search` (a part of the name of a player in the match, or a whole Steam ID) | `200` one page of the matches with their winners, the newest first; `401`; `403` |
| `GET /v1/matches/{id}` (built 2026-12-28) | the sign-in of an admin | `200` the match, the players whose game sent it, what happened to them (`combat_events`) and in the match (`match_events`), and their names; `401`; `403`; `404` |
| `POST /v1/presence` (built, CLOUD-5) | JSON: `steam_id`, `state` (`menu` / `searching` / `in_room` / `in_match` / `bots`), `mod_version`, `game_name` (Steam persona name), `save_slot` (0–9, null with no character loaded), `character_name`, `mode` (`battle_royale` / `arena` / `free_for_all`), `team_size` (1–5) (§9) | `200 {"next_s": 120}`; bad input → 400, body > 2 KB → 413 |
| `POST /v1/auth/steam` (built 2026-12-21) | JSON: `answer` (every `openid.` value Steam gave the launcher) | `200 {"token", "player": {"steam_id", "name", "has_beta_access"}}`; `401` when Steam does not confirm it; `502` when Steam does not answer |
| `GET /v1/auth/me`, `DELETE /v1/auth/me` (built 2026-12-21) | `Authorization: Bearer <token>` | the signed-in player (`401`: sign in again); sign out |
| `PATCH /v1/auth/me` (built 2026-12-22) | `Authorization: Bearer <token>`; JSON: `mod_version` | `204`. The launcher sends the installed version, saved in `players.mod_version`. A `0.4.0` from the mod never replaces a stored version: every release up to v0.4.7 reports 0.4.0 |
| `GET /v1/releases` (built 2026-12-21) | `Authorization: Bearer <token>`, optional | `200` list of releases in the shape of `release.json` plus `channel` and `zip.url`: the newest stable, and the newest beta when `players.has_beta_access` |
| `GET /v1/releases/{version}/file` (built 2026-12-21) | `Authorization: Bearer <token>` | the zip of a beta; `404` without access |
| `GET /v1/launcher/releases` (built 2026-12-23) | the same as `GET /v1/releases` | `200` list of the launcher's releases in the shape of its `release.json`: the newest stable, and the newest beta when `players.has_beta_access`. The launcher updates itself from it |
| `GET /v1/launcher/releases/{version}/file` (built 2026-12-23) | `Authorization: Bearer <token>` | the exe of a beta; `404` without access |
| `GET /v1/releases/newest` (built 2026-12-22) | Basic Auth, the same as the beta upload | `200` the newest stable and the newest beta, in the shape of `GET /v1/releases`; `401`. Nightclash.Tools numbers the next release from it; 10 requests per IP per 15 minutes |
| `GET /v1/launcher/releases/newest` (built 2026-12-23) | the same as `GET /v1/releases/newest` | `200` the launcher's newest stable and newest beta, in the shape of its `release.json`; `401`. Nightclash.Tools numbers the next launcher from it |
| `POST /v1/releases/beta` (built 2026-12-22) | Basic Auth (settings `Admin:User`, `Admin:Password`; provisional, until we have our own accounts); multipart: `meta` (the release.json) + `file` (the zip, ≤ 100 MB) | `201` the release; `401`; `409` version already published; 10 requests per IP per 15 minutes. Only the 3 newest betas keep their zip, older ones stay in the table without one |
| `POST /v1/launcher/releases/beta` (built 2026-12-23) | the same as `POST /v1/releases/beta`: `meta` (the launcher's release.json) + `file` (the exe, ≤ 100 MB) | the same; the 3 newest betas of the launcher keep their exe, counted apart from the mod's |
| `POST /v1/launcher/releases` (built 2026-12-24) | Basic Auth, the same as the beta upload; multipart: `meta` (the launcher's release.json), stable only. The server builds the link to our own GitHub release itself | `201` the release; `401`; `409` version already published; 10 requests per IP per 15 minutes |
| `POST /v1/releases` (built 2026-12-21; stable only since 2026-12-22) | header `X-Publish-Key` (setting `Release:PublishKey`); multipart: `meta` (the release.json). The server builds the link to our own GitHub release itself | `201` the release; `409` version already published |
| `GET /v1/stats` (built, CLOUD-5) | (public, no install key, cached 30 s) | `200 {"online", "menu", "searching", "in_room", "in_match", "bots", "breakdown": [{"state", "mode", "team_size", "count"}], "at"}` (`peak_24h` later) |
| `GET /v1/players/online` (built 2026-12-28) | the sign-in of an admin | `200` everyone online: `steam_id`, `name`, `character_name`, `state`, `mode`, `team_size`, `mod_version`, `last_seen_at`; `401`; `403`. `mode` and `team_size` are null for a mod up to v0.4.8, and `team_size` in a custom room's match |
| `GET /v1/players?page=1` (built 2026-12-23), `GET /v1/players/{steam_id}` (built 2026-12-28) | the sign-in of an admin | `200` one page of the players, or one player; `401`; `403` not an admin; `404` |
| `PATCH /v1/players/{steam_id}` (built 2026-12-28) | the sign-in of an admin; JSON: `has_beta_access`, `is_admin` | `204`; `400` an admin removing their own admin access; `401`; `403`; `404` |
| `POST /v1/players` | JSON: `steam_id`, `name`, `instance_id`, `mod_version` | `200 {"player_id"}` (first call registers the player, later calls update name, version and last seen) |
| `GET /v1/health` | | `200` (and the database answers) |

Each game sends only **its own player's** row; the server finds or makes the `matches` by `match_guid` and the `players` by `steam_id`.
The same player and match again changes nothing (no second row).
A bot has no player row: where a Steam ID says who killed, won or left, a bot sends its own number (`BotSteamId`, 900000001 = "Bot 1").

## 5. Tables

**The SQL in [`database/tables/`](../database/README.md) (one file per table) is the truth for every column.**

| Table | What |
|---|---|
| `players` | One row per Steam ID: name, the launcher's `instance_id`, last mod version, first and last seen |
| `matches` | One row per match, found by `match_guid` (the same in every game of the match): mode (a C# enum `MatchMode` stored as `smallint`, Leonardo 2026-12-04), team size, start, end |
| `player_matches` | One player's result in one match (primary key match + player): team, party (its leader and size), kills, deaths, place (BR), rounds won (Arena) |
| `log_files` | An uploaded log zip (Leonardo, 2026-12-21; replaces `logs`): `player_id` (who sent it, by the unproven Steam ID of the upload; since 2026-12-27), `file_name` (`<yyyy-MM-dd_HH-mm>_<code>.zip`), `file_path`, `size_bytes`, `created_at` (made on the PC), `uploaded_at` (arrived; the 30 days count from here). No match id: one log covers a whole game session, not a match |

The heartbeat (CLOUD-5, §9) is one row per player in `player_presence`, which points at the character in `player_characters` (save slot + name). Later, as new files: the install key and accounts (CLOUD-4, §6).

## 6. Accounts later (CLOUD-4, not before people play)

No passwords of our own. **Sign in with Steam** (OpenID 2.0) on the website and in the launcher gives a verified SteamID; **Discord**
(OAuth2) is a second link, for roles on the Discord server. Signing in links the `instance_id`, so matches played before show up on
the profile. The game itself cannot prove a Steam ID to our server: validating a Steam session ticket needs the publisher key of the
game's app, which is Bandai's `[HYPOTHESIS]`. Needs a privacy page and a "delete my account" button. Playing never needs an account.

**Sign-in in the launcher (built 2026-12-21).** The launcher listens on `http://localhost:<free port>/nightclash-sign-in`, opens Steam's
page in the browser, and sends Steam's answer to `POST /v1/auth/steam`. The server applies the "must" list below (with `return_to` = that
localhost address), refuses an answer older than 5 minutes and gives a token, good for 90 days, of which it stores only the SHA-256
(`player_sessions`). The answer comes back to the same PC on purpose: a sign-in link sent to someone else gives the sender nothing.
The launcher keeps the token encrypted by Windows in `%LOCALAPPDATA%\Nightclash\session.dat`. Playing and the stable never need it.

**Sign-in on the site (built 2026-12-23).** The same route: Steam sends the player back to `<Web:Url>/sign-in` and the page posts the
answer. The token goes in a cookie that scripts cannot read and that only our site can send (HttpOnly, Secure, SameSite=Strict), good for
7 days. The `/v1/players` routes are only for a player with `players.is_admin`.

**How an install gets linked** (Claude, 2026-11-24, proposed; Leonardo to confirm). The `instance_id` is in every upload, so it is not
proof of anything: a website form that asks "your install id?" after a Steam sign-in would let anyone attach someone else's matches to
their own account. Twelve Weeks has this gap: its website login is verified by Steam, but the Steam ID that ties a player's matches to
it is whatever the player's own helper program reports, unchecked. So the link always starts in the launcher:
1. Next to `instance.id` the launcher makes `instance.key` once (32 random bytes, never in a log, an upload zip or the exe). Every request
   sends it in a header; the server stores its SHA-256 the first time it sees the `instance_id` and refuses a later request for that
   `instance_id` with another key. Not in CLOUD-1 (Leonardo kept the first tables simple, 2026-12-04): added with CLOUD-4, as a
   `002_...` migration.
2. **Link Steam** in the launcher: `POST /v1/link/start` (with the key) answers a one-time code, valid 10 minutes; the launcher opens
   `https://<site>/link?code=...` in the browser.
3. The site signs the player in with Steam and ties that code's install to the account. A code works once; a used or expired code
   links nothing.
4. Unlink and "delete my account" remove the `account_instance` rows; the match rows stay, keyed by `instance_id` only.

Tables for this: `instance` (`instance_id`, `key_sha256`, `first_seen`), `link_code` (`code`, `instance_id`, `expires_at`, `used_at`).

**Steam sign-in on the website:** use the `AspNet.Security.OpenId.Steam` package (aspnet-contrib), not our own OpenID code. Whatever
does it must: send Steam's answer back to Steam (`check_authentication`) and accept only `is_valid:true`; take the SteamID64 only from a
`claimed_id` that matches `^https://steamcommunity\.com/openid/id/7656\d{13}$`; check `return_to` is our own URL; and only redirect
afterwards to a path on our own site. The routes the public website reads go through a Postgres role with `SELECT` only.

## 7. The mod's log: event lines (Claude, 2026-11-24)

The uploads only help if the logs from one match can be put side by side. Today `nrpvp.log` mixes everything at `INFO`; the per-session
file has no size limit, so a hook stuck in a loop can write until the disk is full, and it pushes the part a tester remembers out of
reach.

- **Event lines.** One line per thing that happened in a match (Twelve Weeks calls them `EVT` lines), in one fixed shape that can be
  searched for: `tracing::info!(target: "evt", kind = "kill", match_guid = %mu, ...)`, written as `EVT <kind> match=<match_guid> k=v ...`.
  Kinds to start with: `match-start` (mode, team size, players, host), `round-end` (Arena: who won, by 1 HP or clock), `down`, `kill`
  (killer, victim, cause), `defeat`, `host-change`, `leave` (why: quit / crash / timeout), `match-end` (`ended_by`). Players are
  written as the same short hash as rule 4. `match_guid` is the one of `POST /v1/matches`, so every player's log of one match carries it.
- **What it gives:** searching four uploaded logs for `match=<key>` gives one timeline of the match, before the server or CLOUD-3 exist.
  It does not break rule 1: event lines are for people and tools that read logs, the database still only gets the JSON summary.
- **A cap per kind of line.** Every log target may write a burst of 200 lines, then 40 a second; the rest is counted and written as
  one `LOG-SUPPRESSED <target> <n> lines` line every 5 s. `evt` lines and errors are never capped. Twelve Weeks added this after spam
  lines pushed the match a tester was reporting out of its log.
- **A size cap per session file:** 32 MB; past it, only `WARN` and above and `evt` lines are written, with one line saying so.

Card: none yet. The event lines are a small PR on their own and help the next friend session; the cap can go with it.

## 8. On the player's PC (Claude, 2026-11-26; DECISIONS 2026-11-26)

- **No database in the DLL or the launcher.** What they keep is small: settings, saved loadouts, the installed manifest, the room
  code, `instance.id` / `instance.key`, the log outbox. Files are right for that: a player or a tester can read and fix them, and no
  native library runs inside the game process (the crash on quit, STATUS "Known bugs", is still open). How every such file is
  written: ARCHITECTURE §4 "Files the mod or launcher write".
- **Local match history:** `Game\NightreignPvP\history\matches.jsonl`, one JSON line per finished match, appended at the expedition
  end. The line is the body of `POST /v1/matches` (§4, same `schema`) plus `ended_at` (UTC) and `bots` (true for matches against
  bots). At 1 MB the file is renamed `matches.1.jsonl` (one old file kept, the one before it deleted). It is written with
  `telemetry = false` too: it never leaves the PC on its own. Card CLOUD-3a.
- **It is CLOUD-3's outbox.** The mod sends the lines not yet sent from a background thread right after the append, and catches up
  at its next start; how far it got is a byte offset in `history\sent.json` (written atomically). With `telemetry = false`, and for
  bot matches, nothing is sent. A line the server refuses with `400` is skipped, not retried.
- **The server is the truth only for what players share** (accounts, uploads, everyone's view of a match). A number one game
  reports about itself is kept as that game's view (§4), never ranked (§1).

## 9. Player count: the heartbeat (DECISIONS 2026-12-03)

The launcher closes after Play, so only the mod knows someone is playing. Twelve Weeks counts its players the same way (its server
counts clients whose keepalive it heard recently), but it gets that for free from its own matchmaker; we use Steam lobbies, so the mod
has to tell us.

- **The mod** (C#, `Source/Nightclash.Mod/Modules/PresenceModule.cs`) sends `POST /v1/presence` (§4) through `ApiClient` (§3
  rule 0), never waiting. Every tick it reads what the game is doing and sends it **as soon as it changes** (at most every 5 s), and
  otherwise every `next_s` seconds the server answers (120 today; the server can slow everyone down without a release). So the
  queue counts follow a search that lasts 30 s. A failed send is dropped, not queued: the next one replaces it. It sends the
  player's `steam_id` and Steam name.
- **What a heartbeat says** (first match wins): searching or matched in the queue → `searching` / `in_match` with the queue's mode
  and team size (a room's match: its biggest team); an expedition on one of our cards that no queue or room started → `in_match`,
  team size unknown; in a custom room → `in_room` with the room's mode and team size (its `TeamPlaces`, else size ÷ teams);
  anything else (main menu, Roundtable, a normal expedition) → `menu`. FFA is always team size 1. Bots: `bots`, once the C# mod has
  them. Console `api` prints on / off, the counters, the next try and the last heartbeat.
- **Always on in the player build** (Leonardo, 2026-12-06, DECISIONS): no `telemetry` switch for the heartbeat; an opt-out only if we
  build one later. **The URL is baked in at build time** from the environment variable `NRPVP_API_URL` (the release workflow takes
  the repository variable of the same name), so the server's address is not in the public source; a DLL built without it sends
  nothing. C#: `Nightclash.Mod.csproj` writes it (or `-p:NightclashApiUrl=...`) with the version (`-p:Version=x.y.z`, default
  `0.0.0-dev`) into a generated `ApiBuild` class. A normal F5 runs without it, so daily runs and `nclab` instances never count as
  players; set it for a heartbeat test (`$env:NRPVP_API_URL = "http://localhost:<port>"` in the shell that builds). **Set the
  repository variable only once the launcher notice and the privacy page exist** (§3 rule 4): the next release then sends.
- **The server (built, 2026-12-05):** `POST /v1/presence` (one transaction): upsert on `players` by `steam_id` (`steam_personaname`, `mod_version`);
  with a save slot and a character name, the `player_characters` row with that player, slot and name (a new name in a slot is a
  new character: the old one was deleted), `last_seen_at` refreshed; then one upsert on `player_presence` by player:
  `character_id` (null with no character loaded), `state` (C# enum `PresenceState` as `smallint`: 1 menu, 2 searching, 3 in_match, 4 bots, 5 in_room), `mode` (enum `MatchMode`:
  1 battle_royale, 2 arena, 3 free_for_all; null in the menu), `team_size`, `heartbeat_at`. No row per
  heartbeat. A player is online while `heartbeat_at` is under 5 minutes old (2.5 intervals: one lost heartbeat does not drop a
  player). `next_s` (`Presence:NextSeconds`, 120) and the window (`Presence:OnlineSeconds`, 300) are settings: raise the window
  with `next_s`. `GET /v1/stats` is one query on `player_presence` grouped by state, mode and team size; the totals are sums of the groups. Code:
  `Source/Nightclash.Server/Features/Presence`, `Features/Stats`.
- **Limits:** 60 requests per IP per minute on both routes (several players can share one IP; 429 past it), presence body ≤ 2 KB (413).
  The real IP comes from Traefik's `X-Forwarded-For`, trusted only from the network in `ForwardedHeaders:ProxyNetwork` (set on the
  server); unset, the header is ignored, because ASP.NET trusts every sender when its proxy list is empty.
- **Not built yet:** a per-minute count (`online_minute`) for `peak_24h` and charts; the launcher's display; the Discord bot's
  per-mode channels (its own `StatsResponse` copy still reads the totals only). The C# sender is built (2026-12-16), not yet run
  against a server.
- **What it gives:** online now by state and version, daily peak, how fast a release is picked up, daily and weekly active installs
  (distinct `instance_id` with a heartbeat that day). An install is not a person (a reinstall makes a new id); good enough for counts.
- **Who sees it:** `GET /v1/stats` is public (counts only, no ids): the launcher's "N online, M searching" (CLOUD-5), later the website
  and a Discord channel name. Names and who plays what: only the site's admins (`GET /v1/players/online`). Charts for us: Grafana or `psql` through the `SELECT`-only role, later.

