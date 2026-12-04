# Cloud: player logs, match data, accounts later

Owner doc for everything the mod and the launcher send to our own server. Decided with Leonardo on 2026-11-11 (DECISIONS). Cards:
TASKS "Cloud (CLOUD-n)".

## 1. What and why

| Piece | Why | When |
|---|---|---|
| **Send logs** button in the launcher | Every friend session costs a round of "send me your log" (FS 2026-11-07). One click uploads the player's logs and returns a short code (`K7F2QX`) the player pastes on Discord | Before the open release (CLOUD-1, CLOUD-2) |
| **Match summaries** sent by the mod | Balance questions with numbers: BR length, Arena rounds decided by the time limit, crash rate per version | After the open release, once people play (CLOUD-3) |
| **Accounts** (optional) | A profile with past matches, Discord roles, bans | Later (CLOUD-4); never needed to play |

Not planned: rankings. The modded game runs without EasyAntiCheat and the result comes from the clients, so a ranking could be faked.

## 2. Stack (Leonardo, 2026-11-11; database confirmed 2026-11-26, DECISIONS)

- **One API service**, not several: C# ASP.NET Core Minimal API (.NET LTS), EF Core + Npgsql, a `BackgroundService` for retention.
  Code in `cloud/` of this repository (one repo, one PR flow). Logs, matches and later accounts are route groups in the same service.
- **Server:** Leonardo's own server; the API and Postgres run on the same box (which box is a deploy detail, not a blocker). HTTPS
  in front with Caddy (automatic certificates); the API listens on localhost only, Postgres is never reachable from outside.
- **Postgres** (not SQLite, DECISIONS 2026-11-26): the facts we query. Two roles: the API's (read/write on its tables) and a
  `SELECT`-only one for the website and admin tools later (§6).
- **Migrations:** EF Core migrations in the repo from the first table; the deploy applies them (`dotnet ef database update` or a
  migration bundle) before the new API starts. No table is changed by hand.
- **Backups:** a nightly `pg_dump -Fc` (systemd timer), copied off the server (another disk or a bucket), 14 kept. A backup counts
  only once a restore has been tried: restore one into a scratch database before the open release, and after any big migration.
  Twelve Weeks lost its database file to a power cut and only its backups saved it.
- **Log files:** gzip files on the server disk (`/var/lib/nrpvp/logs/<yyyy>/<mm>/<code>.gz`); a bucket (S3 API) if the disk fills.
  Never inside Postgres (MB-sized blobs bloat backups and vacuum; nobody queries inside a log). Not in the nightly backup either:
  they live 30 days (§3.5) and a lost log is not lost data.
- **Tests:** integration tests run against a real Postgres (Testcontainers where Docker runs, else a throwaway database on the dev
  box), never the EF in-memory provider or SQLite as a stand-in: they accept queries Postgres refuses.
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
4. **No personal data by default.** The launcher makes a random `install_id` (UUID) once and keeps it in
   `Game\NightreignPvP\install.id`; every upload carries it, never a Steam ID or a name. Logs do contain Steam IDs and character names
   today: the launcher replaces every SteamID64 (`7656119` + 10 digits) with a short salted hash before the upload (the same id gets
   the same hash inside one upload, so the log still reads). Names stay: the player sends the log by clicking.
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
9. **The code alphabet has no look-alikes**: `23456789ABCDEFGHJKLMNPQRSTUVWXYZ` (no `0 O 1 I`), 6 characters. Players type it on
   Discord from a screenshot.

## 4. API v1

| Route | Body | Answer |
|---|---|---|
| `POST /v1/logs` | multipart: `meta` (JSON: `schema`, `install_id`, `mod_version`, `commit`, `game_version`, `sc_version`, `launcher_version`, `note` ≤ 500 chars) + `file` (`.zip`) | `201 {"code": "K7F2QX"}` |
| `POST /v1/matches` | JSON: `schema`, `install_id`, `mod_version`, `match_key` (hash of the queue lobby id, the same in every game of the match), `mode` (`br` / `arena`), `team_size`, `players`, `duration_s`, `ended_by`, `reporter` (`host` / `client`), `players[]` (`pid` = hash, `team`, `kills`, `deaths`, `rounds_won`, `place`, `left`), `extra` (object) | `202` |
| `GET /v1/health` | | `200` |

Each game sends its own view of a match; the server keeps all of them under `match_key` (the views can be compared, nothing merges).

## 5. Tables

- `log_upload`: `id` uuid, `code` text unique, `received_at`, `install_id` uuid, `mod_version`, `commit`, `game_version`, `sc_version`,
  `launcher_version`, `note`, `size_bytes`, `sha256`, `path`.
- `match_report`: `id` uuid, `match_key`, `received_at`, `schema`, `install_id`, `mod_version`, `mode`, `team_size`, `players`,
  `duration_s`, `ended_by`, `reporter`, `extra` jsonb.
- `match_player`: `report_id`, `pid`, `team`, `kills`, `deaths`, `rounds_won`, `place`, `left`.
- `install` (CLOUD-1, §6 step 1): `install_id` uuid, `key_sha256`, `first_seen`.
- Later (CLOUD-4): `account` (`steam_id`, `discord_id`, created / deleted), `account_install` (`account_id`, `install_id`),
  `link_code` (§6).

## 6. Accounts later (CLOUD-4, not before people play)

No passwords of our own. **Sign in with Steam** (OpenID 2.0) on the website and in the launcher gives a verified SteamID; **Discord**
(OAuth2) is a second link, for roles on the Discord server. Signing in links the `install_id`, so matches played before show up on
the profile. The game itself cannot prove a Steam ID to our server: validating a Steam session ticket needs the publisher key of the
game's app, which is Bandai's `[HYPOTHESIS]`. Needs a privacy page and a "delete my account" button. Playing never needs an account.

**How an install gets linked** (Claude, 2026-11-24, proposed; Leonardo to confirm). The `install_id` is in every upload, so it is not
proof of anything: a website form that asks "your install id?" after a Steam sign-in would let anyone attach someone else's matches to
their own account. Twelve Weeks has this gap: its website login is verified by Steam, but the Steam ID that ties a player's matches to
it is whatever the player's own helper program reports, unchecked. So the link always starts in the launcher:
1. Next to `install.id` the launcher makes `install.key` once (32 random bytes, never in a log, an upload zip or the exe). Every request
   sends it in a header; the server stores its SHA-256 the first time it sees the `install_id` and refuses a later request for that
   `install_id` with another key. This does not need CLOUD-4: CLOUD-1 can do it from the first upload, so uploads cannot be sent in
   another install's name either.
2. **Link Steam** in the launcher: `POST /v1/link/start` (with the key) answers a one-time code, valid 10 minutes; the launcher opens
   `https://<site>/link?code=...` in the browser.
3. The site signs the player in with Steam and ties that code's install to the account. A code works once; a used or expired code
   links nothing.
4. Unlink and "delete my account" remove the `account_install` rows; the match rows stay, keyed by `install_id` only.

Tables for this: `install` (`install_id`, `key_sha256`, `first_seen`), `link_code` (`code`, `install_id`, `expires_at`, `used_at`).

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
  code, `install.id` / `install.key`, the log outbox. Files are right for that: a player or a tester can read and fix them, and no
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
