# Dedicated host and game authority

Read [.claude/NETWORKING.md](../../.claude/NETWORKING.md) before modifying session code. Steam transport carries messages. Playable remote actors, synchronized combat and host independence require separate proofs. The long-term target is a standalone dedicated server. Keep the early game-backed host available as an explicitly identified backend if it passes its own gates.

## S01 — Define the operator process

**Requires** no prerequisites.

Build a foreground server process with a local config for stable server ID, display name, region, adapter, slots, rotation and content selection. Define validate-config, start, status, drain and shutdown operations. Drive idle, preparing, accepting, in-match, draining and failed states against a fake adapter. Persist config separately from ephemeral session identity.

**Acceptance.** Start twice with the same identity and observe a clear conflict. Exercise empty rotation, invalid capacity, drain, graceful stop and restart. Status reports backend and readiness.

## S02 — Prove a player-independent game-backed session

**Requires** S01.

Use the pinned Windows game, existing launcher profile and session code. Supervise a host-owned runtime with zero human participants. Measure account, display, game installation and host-slot requirements. Join two remote players, disconnect both and join a new pair. Determine whether host avatar influences spawn selection, win checks or capacity.

**Acceptance.** Record real Steam session lifecycle, process tree, human slot count and observed dependencies. If a human host is required, record a failed dedicated gate. Keep the peer-hosted map work usable and route backend feasibility to S05.

## S03 — Establish authoritative match state

**Requires** S02 or a working S05 adapter.

Use a server-owned match epoch, slot table, teams, phase clock, score and monotonically numbered decisions. Bind connections to verified player identities. Accept sequenced intentions, validate phase and ownership, and send a snapshot plus subsequent deltas. Inventory who simulates transform, hits, HP, death, inventory and respawn. Keep unsupported authority claims explicit.

**Acceptance.** Duplicate or stale inputs never score twice. Reconnect mid-round restores the current epoch and score. Disconnecting any player leaves the server running. Record per-field owner and correction behavior on two clients.

## S04 — Run rotations and recover unattended

**Requires** S03 and C02.

Reserve slots with expiry; enforce advertised human capacity. Drain a completed map, prepare content, increment epoch and admit clients into the new session. Support clean runtime restart when profile changes require it. Bound restart retries, retaining diagnostic logs and a recoverable operator state.

**Acceptance.** Cycle A to B to A with zero players and with two players. Exercise full server, late join, runtime crash, bad map and operator shutdown. No old session accepts a new reservation.

## S05 — Decide and prototype standalone simulation

**Requires** S01; consume S02 observations when available.

Map the session dependencies described in the networking owner doc against a server process with no graphical game client. Prototype one actor pair in a controlled arena: input, movement/collision, attack, damage, defeat, correction and rejoin. Measure which authoritative pieces can be reused and what independent simulation would cost. Capture platform and account requirements.

**Acceptance.** Demonstrate a remote duel with no participating host or graphical game client, including conflicting client claims resolved by the server. If partial, publish the missing primitive, evidence and next experiment. Keep standalone release blocked until this passes.

## S06 — Qualify the standalone backend

**Requires** S03, S04 and successful S05.

Run the same match, map, character and Lua contracts on the standalone adapter. If S03/S04 originally used the game-backed adapter, rerun all their acceptance cases. Measure tick budget, bandwidth, slot ceiling and behavior on latency and loss. Freeze an operator support matrix from measurements.

**Acceptance.** On documented hardware, run repeated matches at advertised capacity with join/leave churn. Verify movement and hit reconciliation, restart and idle resource use. Standalone distribution depends on this result.
