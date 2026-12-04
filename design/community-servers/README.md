# Nightclash community servers

Build toward a CS-style community ecosystem where an operator can start a persistent server, choose maps, characters and Lua modes, and players can discover and join it from a separate launcher browser. Start by playing one imported CS 1.6 map with the existing Arena flow. This directory is a proposed implementation backlog. No gate has passed yet.

## Start here

1. Give a worker [the handoff prompt](HANDOFF.md) and ticket M01 in [Map import](01-map-import.md). M01 needs no game installation. M02 is the first in-game feasibility test.
2. Follow dependencies on the individual tickets. Treat tickets that require a playtest, a second machine or operator credentials as evidence collection jobs. All other ready tickets can proceed independently.
3. Keep the results in [the ledger](HANDOFF.md#work-ledger). Promote a ticket into the repository's active task list when starting it. Keep verified changes in the existing status, decision and testing records.
4. Use the proposed [shared contracts](CONTRACTS.md) wherever two components meet. Amend them with a decision record when an experiment contradicts the design.

| Delivery | Owner brief | Exit |
|---|---|---|
| Playable imported map | [GoldSrc importer and Arena](01-map-import.md) | A real Steam duel completes on the imported map. |
| Installable content | [Packages and character SDK](02-content.md) | Two clean clients resolve identical content. A custom character is visible and playable across clients. |
| Dedicated hosting | [Runtime and authority](03-server.md) | A persistent operator-owned instance runs without a participating player and survives client turnover. An authority report identifies which competitive claims it can enforce. |
| Discovery and join | [Directory and launcher](04-browser.md) | A player finds a live server, resolves its content and joins the exact advertised session. |
| Scripted game modes | [Lua SDK](05-lua.md) | An operator installs a mode built using the public API and rotates into it. |
| Public release | [Operations and acceptance](06-release.md) | An independent operator and two remote clients complete the end-to-end rehearsal. |

## Product decisions for the first release

Use Windows and the project's pinned game build for the first game-backed host experiment. Keep the browser in the desktop launcher, separate from the expedition queue. Put maps and characters in declarative packages. Run community Lua on the host. Use a small HTTP directory for discovery and the tested session adapter for play. Map rotation may restart the game between maps until live switching is demonstrated. Display the measured slot limit and the actual host requirements. A standalone server without the game client remains an explicit feasibility milestone.

## Repository context

- [Status](../../.claude/STATUS.md) and [networking design](../../.claude/NETWORKING.md) describe different layers. Steam lobby discovery, the mod data channel, and remote player simulation each need their own integration evidence.
- [Arena rounds](../../crates/nrpvp/src/game/arenarounds.rs) and the [two-instance scenario](../../scenarios/mi-arena-rounds.toml) supply the first gameplay baseline.
- [Game-data build](../../scripts/build-gamedata.ps1) patches an existing map layout. [Release packaging](../../scripts/package-release.ps1) allows a specific map override in the base release. Build community content into a separate profile.
- [Launcher app](../../crates/nrpvp-app/src/main.rs) calls shared launch code in [nrpvp-launcher](../../crates/nrpvp-launcher/src/lib.rs). The app exits after launching. Pass a durable one-use join intent across that boundary.
- [Test conventions](../../.claude/TESTING.md) distinguish emulated Steam from real-network verification. Record which environment supplied each result.
