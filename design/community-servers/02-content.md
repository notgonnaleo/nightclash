# Packages, distribution and custom characters

Use the manifest and resolution rules in CONTRACTS.md. Keep the package author, server operator and player workflows independently testable.

## C01 — Specify and validate manifests

**Requires** no prerequisites.

Implement schemas and positive/negative fixtures for map, mode, character and immutable server selection. Validate dependency closure, game pins, path ownership and content digests. Include authoring examples with original assets.

**Acceptance.** A nested dependency resolves once. Cycles, unknown required versions, path collisions, altered files and duplicate IDs with conflicting digests fail deterministically.

## C02 — Mount a reproducible local profile

**Requires** C01 and M02.

Resolve one selection into a hash-keyed cache and compose a launch profile with the project's existing launch path. Stage and validate the complete mount before selecting it. Coordinate concurrent installs. Keep community files outside the base gamedata package.

**Acceptance.** Two simultaneous requests yield one valid install. Interrupt during staging and retry. Switch between community and normal Play and confirm the correct files are mounted each time.

## C03 — Resolve remote and local-build content

**Requires** C02 and M05.

Support downloadable creator-authorized packs and local recipes for stock assets. Show input requirements and sizes before first install. Validate archive limits, extraction paths, allowed types and expected hashes before mounting. Preserve earlier ready content on failure.

**Acceptance.** Install original content on a clean client, build the stock-map recipe locally, reuse warm cache, and exercise offline, missing WAD, corrupt download and insufficient-space paths. Each failure identifies the affected package.

## C04 — Ship a data-defined playable character

**Requires** C02 and S03.

Define character identity, base Nightfarer, permitted loadout, appearance, ability references and compatibility constraints. Use tools/loadouts and existing Arena loadout code as anchors. Server validates selection against the rotation and replicates stable character ID on spawn and reconnect.

**Acceptance.** Two players select distinct definitions, see matching equipment and abilities, respawn consistently and reject an unavailable definition. Normal character selection still works outside community play.

## C05 — Prove custom models and animations

**Requires** C04.

Author an original replacement mesh for one supported skeleton, cook materials and bind animations. Document rig, attachment points, camera, hit volumes and gameplay authority. Test one original animation as a separate capability. Expose only rig/animation combinations that pass; list broader skeleton support as an extension.

**Acceptance.** Both clients see the same mesh, equipment and action timing through idle, run, attack, hit, death and respawn. Report visual clipping and timing differences. Publish a creator recipe and a supported-feature matrix.
