# Host-controlled player bots for Nightclash

**Target** — A host opens a custom room, turns on **Fill with bots**, and plays Arena or Battle Royale with any mix of one to six humans and zero to five bots. Each bot occupies a player slot, uses ordinary player actions and resources, and is visible and damageable on every machine. Only humans run game instances. All decisions for a bot run on the match host.

**First milestone** — Two humans and one bot in Arena. The host makes the bot walk, turn, dodge and attack using a scripted sequence. Both humans can hit it. Both see the same knockout and the bot returns for round two. Nobody has to launch a third copy. This proves more than five AI characters fighting on the host alone.

## Where the branch starts

Checkpoint `840060f` preserves the previous experiments. The branch is experimental.

| Evidence | Consequence |
| --- | --- |
| The custom room can reserve places, assign teams, and replace a reservation when a human joins. | Keep the toggle and seating logic. A reservation is only a request. |
| Arena created five Tourney opponents. The Battle Royale map experiment stayed in Loading for all five slots in the December 15 session at 14:58. | Neither proves player membership. Retire both NPC paths as the player implementation takes over. |
| The native expedition bot manager produced characters on one machine. Earlier two-machine work found that the other machine did not receive them. | Do not use it as the multiplayer backend or as a silent solo fallback. |
| Earlier experiments created player-list characters. Seamless Co-op removed unrecognized members. Merely creating a player object did not establish a working session. | Solve membership, control and replication before building tactical AI. |
| The C# build exposes `slots`, automatic `[SLOTS]` logs, `players`, and `tp`. | Correlate actual player slots, game data, session membership and room assignments. Teleport remains a developer tool. |

The existing [bot research](../.claude/BOTS.md), [player creation notes](../.claude/archive/research/ORCH-R2-net-player-creation.md), and [networking analysis](../.claude/NETWORKING.md) are historical evidence. Recheck version-sensitive findings against the installed game. For the control model, see Valve's [Source SDK player bot implementation](https://github.com/ValveSoftware/source-sdk-2013/blob/master/src/game/server/NextBot/Player/NextBotPlayer.h#L617-L688). Its useful idea is to turn decisions into the same commands a human player can issue.

## Implementation order

### 1. Establish a stable player session

- Record the lifecycle of a human guest from Roundtable join through character selection, map load, round reset, return and disconnect. Compare host and guest timelines using [PlayerSlots](Nightclash.Mod/Modules/PlayerSlots.cs) and [SessionRepository](Nightclash.GameApi/Repositories/SessionRepository.cs). Correlate by match and participant. Native slot indices and handles can differ on each machine.
- Identify who owns member creation, player data, the controller, the network update and destruction. Compare the human path with the engine's local, null and network sessions. Find the point where a host-owned controller can attach and detach without replacing a human's session.
- In C# GameApi, prototype allocating one free slot with independent character data, inventory, attributes and controller. Run engine operations on the game thread. Bind its lifetime to the loaded world. Verify the slot survives normal session updates, releases on exit, and can be reused after a rematch.
- **Decision point.** Prefer a supported local member that Seamless and the game can retain. If that cannot work, evaluate a Nightclash-owned session adapter on every peer that creates genuine player instances and owns their lifecycle alongside human sessions. If the six-slot container cannot support both, scope replacing the relevant session layer before proceeding. Never impersonate a Steam account, reuse a human's player data, or count an unbound actor as connected.

**Pass when** one independent, addressable player survives a world load and clean teardown without affecting human players. A slot in a roster alone fails this milestone.

### 2. Give the host independent control

- Trace how ordinary movement axes, camera direction, lock-on and button presses become actions for a player. Determine which commands are processed locally and which are replicated. Avoid global keyboard or controller emulation.
- Represent each bot's input as a tick, movement axes, aim, target and pressed, held and released actions. Keep command generation in Mod and application in GameApi. On loss of control or a stale command, release held inputs.
- Start with a deterministic script. Walk a short path, stop, look at a target, attack, recover, dodge and use a flask. Check the actual animation, stamina, hit reactions and item consumption. Repeat while the host moves independently.

**Pass when** both characters act at the same time through ordinary gameplay rules. Direct movement writes, synthetic damage and forced animation playback do not qualify.

### 3. Replicate one playable opponent

- Replace reserved numeric Steam IDs inside match logic with a typed participant identity. A human has a Steam ID. A bot has a match-scoped ID and generation. Each peer maps that identity to its own loaded player. Only humans are transport recipients.
- Have the host publish a versioned roster with match ID, round, generation, team, hero and loadout. Each peer acknowledges after the corresponding player has loaded data and can receive actions. Show a specific failure and unwind allocations when a peer cannot bind. Do not start a match with missing opponents.
- Measure what the engine already synchronizes before adding packets. Use one authority per outcome. Keep native combat replication when it works. If gaps remain, use reliable messages for lifecycle and results, and sequenced, replaceable updates for continuous control. The current [MessageBus](Nightclash.Mod/Network/MessageBus.cs) and reliable [transport](Nightclash.Mod/Network/IMatchTransport.cs) need a separate capacity and latency review before carrying movement.
- Accept bot decisions only from the current host. Reject stale generations and duplicate outcomes. Verify that one attack produces exactly one damage event, including when a guest lands the hit. Use the island's shared coordinate frame for cross-machine positions.
- Record bind acknowledgements, action IDs, HP transitions and verdicts on both peers. If the host leaves, end the custom match cleanly until explicit authority transfer exists.

**Pass when** the two-human, one-bot Arena milestone above works in both directions. Prove it with a guest landing the decisive hit and then with the bot landing it.

### 4. Integrate normal match rules

- Feed bound bots through the same player and team queries used for humans. Remove separate NPC lists from victory, combat, kill feed, HUD, spectating and loot. Preserve the human-only Steam invite, ready and party paths.
- Arena must support the normal kit and level, team spawns, friendly-fire rules, down and out states, overtime, round reset and first to two wins. Start with 1v1 and a host plus guest against one bot, then cover uneven teams and 3v3.
- Battle Royale must support the hawk drop, movement and traversal, inventory, pickups, upgrades, healing, revives, death and respawn, tide, final eliminations and victory. Keep matches running when the host dies but other participants remain.
- Reconcile seats before locking the roster. Human joins displace reservations, resizing and mode changes rebalance remaining places, and humans alone can start a match when the toggle is off. Do not add mid-match backfill without a separate design.

### 5. Replace the script with player decisions

1. **Perception.** Build a short-lived view from visible or audible opponents, allies, damage cues, usable items and circle information. Track last known positions and uncertainty. No targeting through walls using hidden state.
2. **Navigation.** Use the existing island grid for broad routing. Add connected walkable surfaces and local collision checks for stacked floors, cliffs, doors and terrain changes. Steer through movement commands. Recover from stalls by replanning.
3. **Combat.** Pick a reachable target, choose spacing based on equipment, respect stamina and recovery, recognize attack cues, dodge, punish, heal or disengage. Start with one hero and one kit, then add per-hero skills and weapon profiles.
4. **Teamwork.** Coordinate focus, spacing, pressure, revives and retreats. Prevent all teammates from going for the same pickup or revive.
5. **Battle Royale strategy.** Compare travel time with the closing circle, farm and upgrade when safe, choose fights, rotate early and prioritize survival in the final circle. Avoid scripted teleports and idle campers.
6. **Difficulty.** Keep native character health, damage and equipment rules. Keep the single fill toggle. Only consider behavior tuning later through reaction time, aim error and decision quality.

### 6. Scale and retire the prototypes

- Run perception and decisions on a bounded host budget. Stagger path searches and expensive queries. Measure frame time, network traffic, command latency and corrections with one, three and five bots.
- Exercise one human plus five bots, two plus four, five plus one and six humans. Cover both modes, every BR split, rematches, lost connections, stale messages, load failure and returning to the Roundtable. Verify bot-free matches and vanilla expeditions have no bot side effects.
- Remove the bot-only map edits, event flags, invader scanning, NPC placement and snapshot shortcuts. Retain unrelated Arena, hawk-route and console functionality. Verify the normal C# build and launch profiles generate everything required.
- Keep all implementation under `Source/`. Only `Nightclash.GameApi` accesses game memory. Public interfaces expose no addresses. Rules and AI live in `Nightclash.Mod`. Keep Rust as reference only.

## Release criteria

Ship only when the host and guest agree on identities, teams, movement, combat outcomes and winners across a complete match and rematch. Every filled place must correspond to a controllable player that can participate and be eliminated. No extra game instance, manual setup, NPC fallback or developer command may be needed.
