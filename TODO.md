# To do

## Before the beta

- Do not merge into `main` yet: it starts the old mod's release
- Separate database for the local server
- Decide how testers get the launcher (Github Releases?)
- Give testers beta access
- Launcher: crash reports
- Figure out if how we can tell the players "Hey send the guid of the match you played so I can check the bug that happened" and then I check on the logs for the guid he shared.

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

- Players on the Rust launcher move to the new one (how: `.claude/RELEASE.md` §0)
- Sign the zip, so the launcher only installs what came from my PC
