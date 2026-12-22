# To do

## Now

- [ ] Database: character_events
- [ ] Database: player_loadouts
- [ ] Rework the launcher
- [ ] Test: the "Arena loadout" row in an Arena room

## Next

- [ ] Launcher, after the rework: "Send logs" button (POST /v1/logs), shows the code for Discord, deletes the log once the server confirms, keeps only the last 10 unsent
- [ ] Launcher, after the rework: crash reports. Windows saves the .dmp (WER LocalDumps key, admin once at install), the launcher reads the game's exit code and sends the .dmp with the log, with the player's OK given once
  - The dump must be smaller: today 62 MB, 15 MB zipped, the server takes 8 MB
  - The known crash on quit (0xC0000374) is sent without a warning to the player
  - Keep the mod's native .pdb of every release
- [ ] Key log data to the database
- [ ] Bots
- [ ] Closed releases
- [ ] Unit tests

## Later

- [ ] Arena: hide the "LEVEL LOST" banner (the first try, BannerRepository, did not work)
- [ ] Dokploy setup for the API, one of the last things (nothing of ours exists there yet, only Sintonia's volume)
  - Create the volume `nightclash-blobs`, mounted at `/app/blobs` (never Sintonia's `blobs`)
  - Env vars: `Blobs__Directory=/app/blobs` and `Releases__PublishKey` (a long random key)
  - Run the pending database changes (Source/Nightclash.Server/Database/README.md)
  - Set the API's address in the launcher's release build (`NRPVP_API_URL`)

## Done

- [x] Database: matches, player_matches, combat_events, match_events
- [x] Arena: real death, down held and stood up under a black screen, downed spectator
- [x] Arena: "YOU DIED" and "RIVAL FELLED" banners (Banner enum), "Near death" toast off
- [x] Arena: nobody revives a downed player (the Battle Royale revive guard)
- [x] Server: POST /v1/logs (zip checks, kept 30 days)
- [x] Arena: the loadout is a saved slot, picked in a list at Commence (or the starting weapons)
