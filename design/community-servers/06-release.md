# Operator delivery and release gates

Ship the game-backed preview and standalone release under names that describe their verified runtime requirements. Use an original redistributable map and the local stock-map recipe in the release rehearsal.

## R01 — Package the operator kit

**Requires** S04, C03 and L02.

Provide a versioned server binary, config example, content lock, rotation, start/stop commands, log locations and an install/upgrade/rollback guide. Document account, game, network and hardware prerequisites per adapter. Supply local authenticated administration for map change, kick, ban/unban, drain and status. Store credentials outside public config and redact join tokens.

**Acceptance.** A second operator starts from the guide, finds their listing, changes map, enforces a ban across reconnect, rotates credentials, upgrades and rolls back without losing config or bans.

## R02 — Rehearse the community preview

**Requires** R01, B04, L03 and C05.

Test the built release with the game closed on clean launcher installs, two remote users, one original map, one local stock map, both Lua modes and a custom character. Capture timings for cold/warm join, tick duration, memory over rotation and failure recovery. Derive capacity and budgets from observations. Recheck base Play, Arena, Battle Royale and update behavior.

**Acceptance.** Record build IDs and pass/fail for discovery, content parity, admission, play, rotation, disconnect, restart, offline favorite, regular Play and rollback. Block public preview on unresolved data loss, reproducible crash, wrong-server join or mismatch admission.

## R03 — Release standalone dedicated hosting

**Requires** R02 and S06.

Repeat the operator rehearsal on a clean standalone host without a graphical game process. Include published capacity, supported platform, game asset requirements, compatibility policy, resource observations and known limitations in operator and creator docs.

**Acceptance.** An independent operator reproduces the deployment and two remote clients complete a rotation. Publish signed/versioned release artifacts using the project's established release process where available; document verified provenance and rollback.
