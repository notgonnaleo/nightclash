# Shared contracts for the first implementation

These are proposed interfaces. Pin a schema version and checked-in examples in C01. Backend and wire choices require the experiments in the host brief. Names below specify semantics for implementers.

## Content identity and building

A manifest contains schema version, type, namespaced ID, author version, supported game/mod/API versions, exact dependencies and an ordered file inventory with normalized relative path, byte length and SHA-256. Keep distribution metadata (mirrors, recipe input hints, author and description) separate from play identity. Compute play digest from canonical UTF-8 JSON of required runtime fields, sorted dependency IDs with hashes and file inventory sorted by normalized path. Exclude the digest itself. Pin canonical serialization with golden bytes. Reject absolute paths, traversal, symlinks, case-insensitive aliases and ambiguous mount precedence on Windows. Server selections pin map, mode, allowed characters, settings, runtime protocol and the complete dependency closure.

| Package | Mandatory payload contract |
|---|---|
| Map | Native mounted files, coordinate convention, spawn group names with transforms, region names and shapes, required native slot and supported mode capabilities. |
| Character | Base rig and stable definition ID, appearance references, permitted equipment/actions and optional native asset inventory. |
| Mode | Lua API major, server entry point, configuration schema, required map capabilities and character restrictions. Distribute presentation assets separately when clients need them. |
| Local recipe | Exact BSP/WAD input fingerprints, cooker/tool versions, transform, entity policy and expected output digest. Report differing inputs and outputs separately. |

The offline importer first emits geometry, UV/material references, collision categories, spawn transforms, region geometry and source diagnostics. The Nightreign cooker consumes this intermediate scene. Allow a per-map conversion policy to select scale, fixed door poses, collision overrides or explicitly unsupported entities. Keep these choices in the reproducible recipe.

## Discovery and admission

| Operation | Required semantics |
|---|---|
| Register / heartbeat | Operator-authenticated stable server ID plus fresh session epoch, heartbeat sequence, display name, map/mode labels, human count/capacity, region, compatibility, selection digest, supported join locator and readiness. Directory stamps expiry from receipt time. Ignore stale epochs or sequences. |
| List / detail | Return bounded, filterable, paginated public records and expiry. Details include dependency metadata and required downloads/local recipes. Ping is measured from the client when available. |
| Reserve | Send authenticated player identity, observed epoch, protocol and resolved selection digest. Server rechecks bans, capacity and compatibility. Return short-lived single-use ticket bound to player, server, epoch and digest. A passworded server may additionally require its configured join secret. |
| Redeem / cancel | Atomically consume a valid reservation or release it on cancellation/expiry. Distinguish full, offline, banned, incompatible, content-changed, stale epoch and expired ticket. Never log the ticket. |

Launcher states progress through browse, resolve, install, reserve and launch. The mod then redeems and waits for the authoritative snapshot. The launcher stores a private one-use intent containing locator, epoch, ticket, digest and expiry. Consume atomically and clear on cancellation or expiry. Bind gameplay identity using the selected adapter's verified authentication mechanism. The directory cannot award a gameplay slot.

## Match and mode boundary

The host publishes a snapshot at join with epoch, sequence, players, character selections, teams, map, mode, phase, remaining time and scores. Subsequent ordered decisions include epoch and sequence. Detect gaps and request a fresh snapshot. Give each player intention a client sequence scoped to a connection. Separate transient movement samples from reliable match decisions. Capacity includes reserved and occupied human slots. Advertise only slots the chosen backend can supply.

Scripts observe immutable events and submit a batch of commands to the host after each callback. Entity IDs are stable for the match epoch. Expose match-relative time, bounded timers, seeded random values and namespaced state. Script reloads take effect at a map boundary by default. In-game adapter responsibilities include remote player representation, animation, geometry/collision access, hit resolution and state correction. S03 records actual authority per field. A Lua score decision alone cannot establish authoritative combat.

## Operation across versions

Advertise protocol major, pinned game build, compatible mod versions, Lua API major and selection digest. Reject unknown required capabilities before launching. During rotation stop reservations, drain current players, mount or restart, and publish a fresh epoch after readiness. Clients needing a new mount return to the launcher with the stable server ID so the browser can resume the join. On directory loss keep established matches running. On host loss end the match, expire the listing and reconnect by stable ID once a new epoch is ready.
