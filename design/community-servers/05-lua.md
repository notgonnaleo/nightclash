# Lua game-mode SDK

Run scripts in a bounded server-side Lua environment. The server exposes validated game commands, immutable event data and package-scoped state. Clients render server decisions using known content IDs.

## L01 — Implement a bounded script runner

**Requires** C01 and S01.

Pin a Lua runtime and record supported language/API versions. Load a mode entry point from its verified pack, provide only approved libraries, omit OS, network, filesystem, native module and debug access. Enforce memory and instruction budgets per callback plus bounded event queues. Use injected clocks and seeded randomness in tests.

**Acceptance.** Run valid hello-mode, syntax error, runaway callback, excessive allocation and forbidden capability fixtures. Errors identify mode/version/callback and disable the faulty instance without hanging the host.

## L02 — Bind the match API

**Requires** L01 and S03.

Expose player join/leave, match start, defeat, timer, region enter and round end. Commands cover teams, map spawn groups, score, timers, allowed loadouts and end-round. Validate commands before applying a callback's batch. Deliver committed effects in stable order. Cancel timers at epoch changes.

**Acceptance.** Replay a fixed event trace twice and compare output decisions. Unknown IDs, duplicate defeat, old timers and a failing callback leave match state consistent. A late join receives the resulting server snapshot.

## L03 — Author Arena and a second independent mode

**Requires** L02, M06 and C04.

Implement first-to-two Arena in Lua and compare results with existing rounds. Then author a capture-zone mode using a named map region, contest state, score timer and configurable winning score. Ship original sample packs, API reference, event ordering and a local replay command.

**Acceptance.** An author using only the documented SDK creates a variant. Two clients with different characters complete both modes on the imported map. Players entering/leaving the zone change scoring correctly; script failure returns the server to a recoverable state.
