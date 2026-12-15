# C# only

Implement Nightclash features and fixes in the C# projects under `Source/`. Implement in-game functionality in `Source/Nightclash.Mod` (the rules: modules) on top of `Source/Nightclash.GameApi` (the game: players, session, items, hooks). Only `Nightclash.GameApi` may touch game memory; nothing public in it exposes an address.

Treat the Rust tree as legacy reference material. Do not modify or build the Rust implementation for new work, or load, package, or depend on `nrpvp.dll` when building or running the C# projects.

## Keep launch setup in the default flow

Integrate required setup into the existing build and launch process so the usual commands, tasks, and profiles pick it up automatically. Avoid adding separate commands, tasks, or profiles for setup steps.
