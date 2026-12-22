# To do

## Now: publish the first beta

- [ ] Launcher: PLAY starts the game with the mod (me3 and Seamless Co-op)
  - PLAY refuses to start when Seamless Co-op's `save_file_extension` is `sl2`, and tells the player to set it back to `co2`: with `sl2` the game would write over the Steam save
- [ ] Launcher: real versions in the dropdown, and SETUP installs the chosen one (today it always installs the stable, and the stable v0.4.7 is the old mod, which this launcher cannot install)
- [ ] Test the whole path on one PC with the local server: publish, sign in, install, PLAY
- [ ] Sign the zip: the private key stays on Leonardo's PC, the launcher checks with the public key
- [ ] Mod, only after the launcher is done: no developer console (F8) in the player build
- [ ] Dokploy for the beta: the API app that exists today (turned off on purpose) becomes the C# server, with the same address and the same database. The old mod and launcher (v0.4.7) stay live and do not need it
  - Never merge the C# branch into `main` before the switch: a push to `main` publishes a release of the old mod
  - App: branch `csharp-migration`, build path `/Source`, Dockerfile `Nightclash.Server/Dockerfile`, port 5295
  - New volume `nightclash-blobs`, mounted at `/app/blobs` (never Sintonia's `blobs`)
  - New env vars: `Blobs__Directory=/app/blobs` and `Releases__PublishKey` (a long random key)
  - Run the tables and changes the database does not have yet (Source/Nightclash.Server/SERVER.md)
  - The local server uses this same database today: give it its own before the testers come in
- [ ] Launcher and mod: a game folder of their own. Today both the old and the new mod use `Game\NightreignPvP`, so a tester who opens the old launcher again gets a mix of the two
- [ ] Build the launcher for the testers and decide how they get it
- [ ] Give the testers beta access (`players.has_beta_access`) and publish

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

- [x] Command that builds a release: Nightclash.zip (mod, game data, me3) and release.json, with the version and the API's address (.claude/RELEASE.md §0)
- [x] Launcher rework: setup, Steam sign-in, saves, settings, loadouts
- [x] Database: matches, player_matches, combat_events, match_events
- [x] Arena: real death, down held and stood up under a black screen, downed spectator
- [x] Arena: "YOU DIED" and "RIVAL FELLED" banners (Banner enum), "Near death" toast off
- [x] Arena: nobody revives a downed player (the Battle Royale revive guard)
- [x] Server: POST /v1/logs (zip checks, kept 30 days)
- [x] Arena: the loadout is a saved slot, picked in a list at Commence (or the starting weapons)
