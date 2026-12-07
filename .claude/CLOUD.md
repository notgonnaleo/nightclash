# Cloud: player logs, match data, accounts later

Owner doc for everything the mod and the launcher send to our own server. Decided with Leonardo on 2026-11-11 (DECISIONS). Cards:
TASKS "Cloud (CLOUD-n)".

## 1. What and why

| Piece | Why | When |
|---|---|---|
| **Registering** a player | Every player gets a row (Steam ID, name) the first time their launcher or game talks to us: how many players, when they came, which versions | First (CLOUD-1) |
| **Send logs** button in the launcher | Every friend session costs a round of "send me your log" (FS 2026-11-07). One click uploads the player's logs and returns a code (a GUID) the player copies to Discord | Server route first (CLOUD-1), button next (CLOUD-2) |
| **Player count** (heartbeat from the mod) | How many play right now; "N online, M searching" in the launcher tells players when to queue (§9) | After registering, matches and logs (CLOUD-5) |
| **Match summaries** sent by the mod | Balance questions with numbers: BR length, Arena rounds decided by the time limit, crash rate per version | Server route first (CLOUD-1), the mod sends next (CLOUD-3a, CLOUD-3) |
| **Accounts** (optional) | A profile with past matches, Discord roles, bans | Later (CLOUD-4); never needed to play |

Not planned: rankings. The modded game runs without EasyAntiCheat and the result comes from the clients, so a ranking could be faked.

## 2. Stack (Leonardo, 2026-11-11; database confirmed 2026-11-26, DECISIONS)

- **One API service**, not several: C# ASP.NET Core Minimal API (.NET LTS), Dapper + Npgsql (DECISIONS 2026-12-04), a `BackgroundService` for retention.
  Code in `cloud/` of this repository (one repo, one PR flow). Logs, matches and later accounts are route groups in the same service.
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
- **Log files:** gzip files in a Docker volume (`/var/lib/nrpvp/logs/<yyyy>/<mm>/<code>.gz`); a bucket (S3 API) if the disk fills.
  Never inside Postgres (MB-sized blobs bloat backups and vacuum; nobody queries inside a log). Not in the nightly backup either:
  they live 30 days (§3.5) and a lost log is not lost data.
- **Tests:** integration tests run against a real Postgres (Testcontainers where Docker runs, else a throwaway database on the dev
  box), never an in-memory fake or SQLite as a stand-in: they accept queries Postgres refuses.
- **Clients** (launcher, mod) stay Rust and only speak HTTPS + JSON / multipart. The API URL is a constant in the launcher with an
  override `NRPVP_API_URL` for tests. What they keep on the player's PC: §8.

## 3. Rules that keep it easy to maintain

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
   - nothing from a zip is executed, opened by a viewer on the server or served back over HTTP.
   The rate limit is generous: 30 uploads per IP per hour. Twelve Weeks first had a stricter one and it blocked a player in the
   middle of a session; the size cap per upload is the real protection.
4. **Players are stored by Steam ID** (Leonardo, 2026-12-04; replaces "no personal data by default"): `players` keeps the SteamID64,
   the Steam name and the launcher's random `instance_id`. The Steam ID is **what the client says**, not proven (§6): good for counts
   and stats, never for anything a player could gain from (bans, rewards, public profiles) until accounts (CLOUD-4) prove it. It is
   personal data: before players' games send anything, the launcher shows a short notice and the site has a privacy page (wording:
   Leonardo). Logs are stored as uploaded (they hold the Steam IDs of the players in the match), read only by us, deleted after 30 days.
5. **Retention:** log files and their rows are deleted after 30 days; match rows are kept.
6. **Versioned routes** (`/v1/...`); a breaking change is `/v2`, the old route stays until no supported launcher uses it.
7. **An upload is never lost to a bad connection** (Claude, 2026-11-24). Friend sessions are when the network is at its worst. When
   `POST /v1/logs` fails, the launcher keeps the zip in `Game\NightreignPvP\outbox\` and sends it again at the next start, oldest
   first; the outbox holds at most 5 files / 40 MB / 7 days, the oldest goes first. The player still gets a code once it is sent
   (the launcher shows "queued, will send when the server answers" until then). Match summaries (CLOUD-3) do not need it:
   the local match history (§8) is their outbox.
8. **Crash dumps go with the logs when there is one** (Claude, 2026-11-24). The crash on quit (`0xC0000374`, STATUS "Known bugs")
   has no cause yet, and a dump is the evidence. Only a small minidump (`MiniDumpNormal`, no full memory, about 1 MB), only the
   newest one, only if it is younger than the newest log. Whether the mod or the game writes one today: `UNKNOWN`. A dump is
   process memory: it may hold a Steam ID in binary form that the launcher cannot hash (rule 4), so the Send logs dialog says
   "includes a crash report" with a checkbox, on by default.
9. **The log code is a GUID** (Leonardo, 2026-12-04; replaces the 6-character code): random, never guessable. Players copy it
   with the launcher's Copy button and paste it on Discord; nobody types it.

## 4. API v1

| Route | Body | Answer |
|---|---|---|
| `POST /v1/logs` | multipart: `meta` (JSON: `steam_id`, `match_key` if known) + `file` (`.zip`) | `201 {"code": "<guid>"}` |
| `POST /v1/matches` | JSON: `steam_id`, `match_key` (hash of the queue lobby id, the same in every game of the match), `mode` (`br` / `arena`), `team_size`, `started_at`, `ended_at`, and this player's `team`, `kills`, `deaths`, `place` (BR), `rounds_won` (Arena) | `200` |
| `POST /v1/presence` (built, CLOUD-5; CLOUD-6 2026-12-07) | JSON: `schema` (1 or 2), `steam_id`, `state` (`menu` / `searching` / `in_match` / `bots`), `mod_version`; schema 2 adds `mode` (`br` / `arena` / `ffa`) and `team_size` (1..3), both null in the menu (§9) | `200 {"next_s": 120}`; bad input → 400, body > 2 KB → 413 |
| `GET /v1/stats` (built, CLOUD-5; CLOUD-6 2026-12-07) | (public, no install key, cached 30 s) | `200 {"online", "menu", "searching", "in_match", "bots", "breakdown": [{"state", "mode", "team_size", "count"}], "at"}`; the totals are summed from `breakdown` (`peak_24h` later) |
| `POST /v1/players` | JSON: `steam_id`, `name`, `instance_id`, `mod_version` | `200 {"player_id"}` (first call registers the player, later calls update name, version and last seen) |
| `GET /v1/health` | | `200` (and the database answers) |

Each game sends only **its own player's** row; the server finds or makes the `matches` by `match_key` and the `players` by `steam_id`.
The same player and match again changes nothing (no second row).

## 5. Tables

**The SQL in [`database/tables/`](../database/README.md) (one file per table) is the truth for every column.**

| Table | What |
|---|---|
| `players` | One row per Steam ID: name, the launcher's `instance_id`, last mod version, first and last seen |
| `matches` | One row per match, found by `match_key` (the same in every game of the match): mode (a C# enum `MatchMode` stored as `smallint`, Leonardo 2026-12-04), team size, start, end |
| `player_matches` | One player's result in one match (primary key match + player): team, kills, deaths, place (BR), rounds won (Arena) |
| `logs` | An uploaded log: its short code, the player, the match if known, where the zip is on disk |

The heartbeat (CLOUD-5, §9) is two columns on `players` (`state`, `heartbeat_at`). Later, as new files: the install key and accounts (CLOUD-4, §6).

## 6. Accounts later (CLOUD-4, not before people play)

No passwords of our own. **Sign in with Steam** (OpenID 2.0) on the website and in the launcher gives a verified SteamID; **Discord**
(OAuth2) is a second link, for roles on the Discord server. Signing in links the `instance_id`, so matches played before show up on
the profile. The game itself cannot prove a Steam ID to our server: validating a Steam session ticket needs the publisher key of the
game's app, which is Bandai's `[HYPOTHESIS]`. Needs a privacy page and a "delete my account" button. Playing never needs an account.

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
  searched for: `tracing::info!(target: "evt", kind = "kill", match_key = %mk, ...)`, written as `EVT <kind> match=<match_key> k=v ...`.
  Kinds to start with: `match-start` (mode, team size, players, host), `round-end` (Arena: who won, by 1 HP or clock), `down`, `kill`
  (killer, victim, cause), `defeat`, `host-change`, `leave` (why: quit / crash / timeout), `match-end` (`ended_by`). Players are
  written as the same short hash as rule 4. `match_key` is the one of `POST /v1/matches`, so every player's log of one match carries it.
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

- **The mod** sends `POST /v1/presence` (§4) from a background thread, never the game thread: once a minute after the game starts,
  then every `next_s` seconds the server answers (120 today; the server can slow everyone down without a release). A failed send is
  dropped, not queued: a missed heartbeat is not lost data. It sends the player's `steam_id` like the other routes (§4).
- **Always on in the player build** (Leonardo, 2026-12-06, DECISIONS): no `telemetry` switch for the heartbeat; an opt-out only if we
  build one later. **The URL is baked in at build time** from the environment variable `NRPVP_API_URL` (the release workflow takes
  the repository variable of the same name), so the server's address is not in the public source; a DLL built without it sends
  nothing. `scripts\build.ps1` normally runs without it, so daily runs and `nro` puppets never count as players; set it in the same
  command as the build for a heartbeat test. **Set the repository variable only once the launcher notice and the privacy page
  exist** (§3 rule 4): the next release then sends. Code: `crates/nrpvp/src/features/api/presence.rs` (ureq, Windows TLS). Bot matches are sent as `state = bots` (a player at the PC, not in an online match).
- **The server (built, 2026-12-05):** `POST /v1/presence` is one upsert on `players` by `steam_id` (a new player gets a row):
  `state` (C# enum `PresenceState` as `smallint`: 1 menu, 2 searching, 3 in_match, 4 bots), `heartbeat_at`, `last_seen_at` and
  `mod_version`. No row per heartbeat. A player is online while `heartbeat_at` is under `Presence:OnlineSeconds` old, 2.5 heartbeat
  intervals so one lost heartbeat does not drop a player. `next_s` (`Presence:NextSeconds`) and the window are settings, not in
  `appsettings.json`: user secrets locally, env vars on the server (`Presence__NextSeconds=60`, `Presence__OnlineSeconds=150` since
  2026-12-06, Leonardo); unset, the code falls back to 120 / 300. Change both together. `GET /v1/stats` is output-cached 30 s.
  Code: `cloud/Nightclash.Api/Features/Presence`, `Features/Stats`.
- **Mode and team size (CLOUD-6, built 2026-12-07):** schema 2 sends `mode` (`br` / `arena` / `ffa`) and `team_size` (1 Solo and
  Free-for-All, 2 Duo, 3 Trio) **beside** `state`, so a new mode is a new value, not a new state. The worker publishes the queue being
  searched or matched (`mm::queue_kind`); against bots the Arena sends its size and the Battle Royale `team_size` null. Stored in
  `players.mode` (C# enum `GameMode`: 1 br, 2 arena, 3 ffa) and `players.team_size`, both null in the menu. Schema 1 bodies (mods
  before CLOUD-6) stay valid and count as unknown. `/v1/stats` `breakdown` gives every state × mode × team size; the Discord channels
  show only the per-mode totals.
- **`mod_version` (CLOUD-6):** the release workflow sets `NRPVP_VERSION` (= `VERSION.txt`) at build time, baked in as
  `crate::MOD_VERSION`; developer builds fall back to the crate's `CARGO_PKG_VERSION`. The startup log line and the console show the same.
- **Limits:** 60 requests per IP per minute on both routes (several players can share one IP; 429 past it), presence body ≤ 2 KB (413).
  The real IP comes from Traefik's `X-Forwarded-For`, trusted only from the network in `ForwardedHeaders:ProxyNetwork` (set on the
  server); unset, the header is ignored, because ASP.NET trusts every sender when its proxy list is empty.
- **Not built yet:** a per-minute count (`online_minute`) for `peak_24h` and charts; the launcher's display. The mod's sender is built (2026-12-06, testing-log `2026-12-06-heartbeat.md`).
- **What it gives:** online now by state and version, daily peak, how fast a release is picked up, daily and weekly active installs
  (distinct `instance_id` with a heartbeat that day). An install is not a person (a reinstall makes a new id); good enough for counts.
- **Who sees it:** `GET /v1/stats` is public (counts only, no ids): the Discord LIVE PLAYERS channels (§10), the launcher's "N online,
  M searching" (CLOUD-5), later the website. Charts for us: Grafana or `psql` through the `SELECT`-only role, later.

## 10. Discord LIVE PLAYERS channels: `cloud/Nightclash.Bot` (built and deployed 2026-12-06, PR #75)

A category of locked voice channels on the Nightclash Discord whose **names** carry the counts ("Menu: 12", "Searching: 3",
"In match: 6"); `@everyone` has Connect off, the bot only renames them. Same idea as Twelve Weeks' `tools/discord-bot/live_counts.py`.

- **What it is:** a .NET 10 Worker (no HTTP, no port) with NetCord (`NetCord`, `NetCord.Hosting`, `NetCord.Hosting.Services`, all
  `1.0.0-beta.32`; the hosting packages are there for slash commands later). Gateway intents: `Guilds` only, no privileged intent.
- **Where the numbers come from:** `GET /v1/stats` on the API, never the database (the bot has no connection string).
- **Loop (`Services/LivePlayersWorker.cs`):** reads the stats every 20 s; renames a channel only when its text changed and at least
  310 s after its last rename attempt, because Discord allows 2 renames per channel per 10 minutes; a rename gives up after 20 s
  (NetCord would otherwise sleep through a 429 and hold the loop). The API failing for over 2 minutes shows "<label>: offline"; a
  shorter blip keeps the last number. One log line per outage, not one per tick.
- **Latency, game to channel name:** heartbeat (≤ 60 s) + API cache (≤ 30 s) + bot tick (≤ 20 s) + the rename gap (0 s, or up to
  ~5 min when the channel was renamed in the last 310 s). A player who quits still counts for the online window (150 s) until the
  launcher-side "offline" exists (planned: the launcher stays hidden after Play and reports when `nightreign.exe` ends).
- **Stats → channels:** keys `Online`, `Menu`, `Searching`, `InMatch`, `Bots`, and since CLOUD-6 `BrInMatch`, `ArenaInMatch`,
  `FfaInMatch` ("Battle Royale: 6 in match", every team size; labels in the worker's `Stats` table). A key not in
  the table is logged and ignored. Today Menu, Searching and InMatch are set.
- **Config (user secrets locally, env vars in Dokploy; nothing in `appsettings.json`):** `Discord__Token` (the **Bot** tab's token,
  ~70 characters in three dotted parts; the OAuth2 Client Secret is 32 characters and NetCord refuses it), `Discord__GuildId`,
  `Discord__Channels__<Key>` (one per channel), `NightclashApi__BaseUrl` (the API's public base URL with a trailing `/`). A channel id
  changes with an env var and a restart, no commit.
- **Discord side:** the bot is invited with View Channels + Manage Channels; each channel denies Connect to `@everyone`.
- **Dokploy:** its own application, Build Type Dockerfile, **Docker File `Nightclash.Bot/Dockerfile`, Docker Context Path `cloud`**
  (TRAPS 2026-12-06), no domain, no port. Image `mcr.microsoft.com/dotnet/runtime:10.0`, `DOTNET_gcServer=0` (the box is shared).
- **Test locally without touching real channels:** `Discord__Channels__<Key>=1` in the shell for every key set in the secrets (a
  channel id that does not exist: 404, logged, nothing renamed). Any key left on a real id is renamed for real.

