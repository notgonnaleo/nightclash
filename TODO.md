# To do

## Now: publish the first beta

- [ ] Test the whole path on one PC with the local server: publish, sign in, install, PLAY
- [ ] Sign the zip: the private key stays on Leonardo's PC, the launcher checks with the public key
- [ ] Dokploy for the beta: the API app that exists today (turned off on purpose) becomes the C# server, with the same address and the same database. The old mod and launcher (v0.4.7) stay live and do not need it
  - Never merge the C# branch into `main` before the switch: a push to `main` publishes a release of the old mod
  - App: branch `csharp-migration`, build path `/Source`, Dockerfile `Nightclash.Server/Dockerfile`, port 5295
  - New volume `nightclash-blobs`, mounted at `/app/blobs` (never Sintonia's `blobs`)
  - New env vars: `Blobs__Directory=/app/blobs` and `Release__PublishKey` (a long random key)
  - Run the tables and changes the database does not have yet (Source/Nightclash.Server/SERVER.md)
  - The local server uses this same database today: give it its own before the testers come in
- [ ] Build the launcher for the testers and decide how they get it
- [ ] Give the testers beta access (`players.has_beta_access`) and publish

## Site and admin panel

- [ ] Put the site online: a Dockerfile with nginx, and the API's address set when it is built
- [ ] At the 0.5.0 stable: the download button gives the new launcher, new texts, and the GitHub page points to the site

## Also open

- [ ] Database: character_events
- [ ] Database: player_loadouts
- [ ] Test: the "Arena loadout" row in an Arena room

## Next

- [ ] Launcher, after the rework: "Send logs" button (POST /v1/logs), shows the code for Discord, deletes the log once the server confirms, keeps only the last 10 unsent
- [ ] Launcher, after the rework: crash reports. Windows saves the .dmp (WER LocalDumps key, admin once at install), the launcher reads the game's exit code and sends the .dmp with the log, with the player's OK given once
  - The dump must be smaller: today 62 MB, 15 MB zipped, the server takes 8 MB
  - The known crash on quit (0xC0000374) is sent without a warning to the player
  - Keep the mod's native .pdb of every release
- [ ] Key log data to the database
- [ ] Bots
- [ ] Unit tests

## Later

- [ ] Launcher: make our own fully unlocked save and give it to the player directly, instead of the download from Nexus Mods
- [ ] Arena: hide the "LEVEL LOST" banner (the first try, BannerRepository, did not work)

## Done

- [x] Site (Nightclash.Web): landing page with the players online, Steam sign-in and the admin's list of players
- [x] Mod: the console stays in the player build, but sv_cheats is 0 there and locks the commands that change a match
- [x] Launcher: the version list only for players with beta access, SETUP installs the chosen version, and UPDATE for everybody when a newer stable comes out
- [x] Launcher and mod: a game folder of their own, `Game\Nightclash`, and the loadouts in `%LOCALAPPDATA%\Nightclash`. Updating from v0.4.x moves the loadouts and deletes the old mod. A 0.5.0-beta.1 zip still has the old folder name and the launcher refuses it: the next beta needs a new build
- [x] Launcher: the version list shows the real stable, and SETUP and PLAY work with v0.4.7
- [x] Launcher: PLAY starts the game with the mod (me3 and Seamless Co-op), and refuses when Seamless Co-op is set to the Steam save (`sl2`). Tested with a fake game folder, not in the real game yet
- [x] Command that builds a release: Nightclash.zip (mod, game data, me3) and release.json, with the version and the API's address (.claude/RELEASE.md §0)
- [x] Launcher rework: setup, Steam sign-in, saves, settings, loadouts
- [x] Database: matches, player_matches, combat_events, match_events
- [x] Arena: real death, down held and stood up under a black screen, downed spectator
- [x] Arena: "YOU DIED" and "RIVAL FELLED" banners (Banner enum), "Near death" toast off
- [x] Arena: nobody revives a downed player (the Battle Royale revive guard)
- [x] Server: POST /v1/logs (zip checks, kept 30 days)
- [x] Arena: the loadout is a saved slot, picked in a list at Commence (or the starting weapons)
