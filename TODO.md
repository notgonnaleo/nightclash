# To do

## Now: publish the first beta

- [ ] Mod: no developer console (F8) in the player build
- [ ] Command that builds the beta: Nightclash.zip (mod, game data, me3) and release.json. It sets the version and the API's address, never localhost
- [ ] Launcher: PLAY starts the game with the mod (me3 and Seamless Co-op)
- [ ] Launcher: real versions in the dropdown, and SETUP installs the chosen one (today it always installs the stable, and the stable v0.4.7 is the old mod, which this launcher cannot install)
- [ ] Test the whole path on one PC with the local server: publish, sign in, install, PLAY
- [ ] Sign the zip: the private key stays on Leonardo's PC, the launcher checks with the public key
- [ ] Dokploy setup for the API (nothing of ours exists there yet, only Sintonia's volume). The beta zip is downloaded from our server, so the beta needs it
  - Create the volume `nightclash-blobs`, mounted at `/app/blobs` (never Sintonia's `blobs`)
  - Env vars: `Blobs__Directory=/app/blobs` and `Releases__PublishKey` (a long random key)
  - Run the pending database changes (Source/Nightclash.Server/Database/README.md)
  - Set the API's address in the launcher's release build (`NRPVP_API_URL`)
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

- [ ] Arena: hide the "LEVEL LOST" banner (the first try, BannerRepository, did not work)

## Done

- [x] Launcher rework: setup, Steam sign-in, saves, settings, loadouts
- [x] Database: matches, player_matches, combat_events, match_events
- [x] Arena: real death, down held and stood up under a black screen, downed spectator
- [x] Arena: "YOU DIED" and "RIVAL FELLED" banners (Banner enum), "Near death" toast off
- [x] Arena: nobody revives a downed player (the Battle Royale revive guard)
- [x] Server: POST /v1/logs (zip checks, kept 30 days)
- [x] Arena: the loadout is a saved slot, picked in a list at Commence (or the starting weapons)
