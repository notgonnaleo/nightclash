# To do

## Before the beta

- Do not merge into `main` yet: it starts the old mod's release
- Separate database for the local server
- Decide how testers get the launcher (Github Releases?)
- Give testers beta access
- Launcher: "Send logs" button
- Launcher: crash reports

## Bugs

- Loadout sometimes not loaded when the match starts (not a bug if it was equipped after the match started)
- Empty slot is an invisible weapon, use the "Unarmed" item instead
- Some weapons do the wrong ash of war when one-handed (e.g. Undertaker's default mace)
- Some ultimates do not work right or deal no damage to rivals (e.g. Duchess, Revenant, Undertaker)
- Arena: infinite stamina
- Arena: empty-hand punches deal no damage
- Arena: spells cast at round end land in the next round (test again, may be fixed)
- Arena: warp failed with 3 instances (my PC was overloaded, maybe add a guardrail)
- Battle Royale: when the tide kills the last two players, the games disagree on who won

## Launcher

- Rust launcher updates itself to the new one (`release.json` needs `schema`, `tag`, `game` and `launcher`)
- New launcher updates itself (needs a folder on the VM)
- Unit and integration tests

## Bots

- Take over from Sam. Must be really good: most matches will have bots

## Improvements

- General logs table (?)
- Web app: see matches, players, sessions and who is online
- End-of-match summary page
- Duchess ultimate: really invisible and untargetable to rivals
- Custom matches: tell the player on screen when something is not allowed (talk to Sam first)

## Before the public release

- Sign the zip, so the launcher only installs what came from my PC
