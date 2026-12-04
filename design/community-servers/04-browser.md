# Community directory and launcher browser

The launcher owns discovery, content resolution and launch. The server owns admission. Use crates/nrpvp-app/ui, crates/nrpvp-app/src and crates/nrpvp-launcher as integration points. The directory can be built against fixture servers before the runtime passes its gate.

## B01 — List live servers

**Requires** C01 and S01.

Implement registration, authenticated heartbeat/update, unlist and paginated list/detail using CONTRACTS.md. Store stable operator identity and expire stale sessions. Normalize bounded display fields; support name, mode, map, region and available-slot filters. Publish only public fields.

**Acceptance.** With a fake clock, online servers appear, expired ones disappear and a restarted server supersedes its previous epoch. An unrelated credential cannot update its listing.

## B02 — Build the separate browser view

**Requires** B01.

Add Community Servers alongside Play. Show server name, map, mode, players/slots, region and measured ping or unknown. Support refresh, search, sorting, favorites stored by stable ID, details and join. Probe only a selected or bounded visible set through the supported transport. Preserve filter and scroll position.

**Acceptance.** Use empty, slow, stale, full, incompatible and offline fixtures. Keyboard navigation reaches details and Join. Favorites survive restart and retain an offline entry. Normal Play still uses the expedition flow.

## B03 — Join the chosen server

**Requires** B02, C03 and S03.

Resolve server details and content, then ask the server for a short-lived reservation. Atomically hand a one-use launch intent to the shared launcher. The mod redeems against the chosen server and session epoch, bypassing normal queue enrollment for this launch. Recheck readiness after downloads.

**Acceptance.** Two simultaneous joins for one remaining slot produce one admission. Expired reservation, map rotation during install, canceled install and game launch failure each allow retry. A later normal Play ignores stale intents.

## B04 — Verify public internet discovery

**Requires** B03 and S04.

Test with a separately hosted directory, one operator and two remote clients. Record route type, identity verification, NAT/relay behavior, and ping source. Add direct connect by stable listing ID or supported invite locator using the same join flow.

**Acceptance.** A cold client finds the intended server, resolves content, joins, favorites it and reconnects after rotation. Directory outage shows cached favorites with unknown live state and gives a clear retry path.
