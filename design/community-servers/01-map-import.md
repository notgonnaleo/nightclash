# CS 1.6 map import

Target the pinned Nightreign build and ordinary GoldSrc BSP v30. Use [Valve’s structures](https://github.com/ValveSoftware/halflife/blob/master/utils/common/bsplib.h) as the format reference. Use [Smithbox](https://github.com/vawser/Smithbox) to inspect a known-good Nightreign map piece, layout, materials and collision. Record exact writer/tool versions when verified. Keep source assets, intermediate scene and cooked game package distinct.

## M01 — Make an original fixture and inspect it

**Requires** no prerequisites.

Under tools, introduce a reproducible fixture with an asymmetric room, labeled wall, doorway, stairs, crate, invisible clip brush, trigger volume and two oppositely facing team starts. Specify source and compiler or generate the fixture deterministically. Add an inspect command reading a BSP and reporting version, lump bounds, model bounds, entity classes, spawn origins and texture references.

**Acceptance.** Run it on the fixture from a clean checkout. Compare counts and bounds to checked-in expectations. Truncated data, invalid indices and unsupported versions produce actionable errors.

## M02 — Prove native rendering and collision

**Requires** M01.

Manually cook one fixture floor and wall first. Inspect a donor Arena piece, material, FLVER mesh, MSB placement, texture binder and collision binders. Record inputs, IDs, packaging layout, display groups and transforms. Mount in a disposable me3 profile. Place floor over a gap and warp to it. Save a reproducible recipe with tool versions and source-to-output paths.

**Acceptance.** Capture the visible wall, standing over the gap, wall blocking movement and return to Roundtable. Repeat without imported collision in the disposable profile and observe the difference. If cooking fails, identify the specific writer or load step before expanding the importer.

## M03 — Convert geometry and materials

**Requires** M01 and M02.

Implement an offline convert command. Recover oriented face loops from signed surfedges, triangulate, derive UVs from texture axes, resolve embedded miptex and external WAD3 by texture name. Normalize paths to designated source roots. Emit scene bounds, materials, model-local geometry and diagnostic counts. Separate sky, masked and missing materials. Use native lighting first.

**Acceptance.** Compare the labeled wall, winding, orientation and texture repeats in a preview and in game. An external-WAD fixture renders identically to its embedded equivalent. An unresolved texture is named in the report.

## M04 — Cook traversal, spawns and regions

**Requires** M03.

Use one recorded transform for scale, handedness, origin and facing. Cook walkable surfaces and solid brush entities, apply brush model offsets once, handle invisible clips separately, omit triggers from solid collision. Translate info_player_start and info_player_deathmatch into opposing spawn groups. Map bombsite brushes or markers into named regions. List ladders, water, movers and breakables with explicit handling or unsupported status.

**Acceptance.** Walk the fixture stairs and doorway, hit the wall and clip, cross the trigger and spawn facing the labeled wall. Repeat import and compare canonical output hashes. Fail a playable build when required spawns are missing.

## M05 — Calibrate on de_dust2

**Requires** M04.

Import the operator's local CS 1.6 BSP and required WADs. Walk both spawns, mid, tunnels, doors and bombsites. Compare at least two candidate scales at a tight doorway and stairs with camera, lock-on, roll and melee. Record the selected scale and a per-map policy for traversal-critical entities. Keep stock content in the local cache.

**Acceptance.** Deliver route checklist, captures, unsupported-feature list and exact source/build hashes. Rebuild on a second machine or clean cache and compare play-content digest. Fix inaccessible required routes or document the map as incomplete.

## M06 — Play the first imported duel

**Requires** M05 and C02.

Feed map spawn groups through Arena arrival, facing and round resets. Inspect arenacard.rs and arenarounds.rs. Select the imported map only in its community test profile. Extend scenarios/mi-arena-rounds.toml via a separate scenario using its existing assertions.

**Acceptance.** Two emulated instances then two real Steam players complete a best-of-three, reset on opposite valid spawns, agree on the result and return. The original Arena scenario still passes. Record map hashes on both clients.
