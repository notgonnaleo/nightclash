# To do

## Now

- [ ] Database: character_events
- [ ] Database: player_loadouts
- [ ] Rework the launcher (with the option that sends the logs to POST /v1/logs)
- [ ] Test: the "Arena loadout" row in an Arena room

## Next

- [ ] Key log data to the database
- [ ] Bots
- [ ] Closed releases
- [ ] Unit tests

## Later

- [ ] Arena: hide the "LEVEL LOST" banner (the first try, BannerRepository, did not work)

## Done

- [x] Database: matches, player_matches, combat_events, match_events
- [x] Arena: real death, down held and stood up under a black screen, downed spectator
- [x] Arena: "YOU DIED" and "RIVAL FELLED" banners (Banner enum), "Near death" toast off
- [x] Arena: nobody revives a downed player (the Battle Royale revive guard)
- [x] Server: POST /v1/logs (zip checks, kept 30 days)
- [x] Arena: the loadout is a saved slot, picked in a list at Commence (or the starting weapons)
