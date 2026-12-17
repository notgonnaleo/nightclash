# Host-controlled player bots for Nightclash

**Target** — A host opens a custom room, turns on **Fill with bots**, and plays Arena or Battle Royale with any mix of one to six humans and zero to five bots. Each bot occupies a player slot, uses ordinary player actions and resources, and is visible and damageable on every machine. Only humans run game instances. All decisions for a bot run on the match host.

**First milestone** — Two humans and one bot in Arena. The host makes the bot walk, turn, dodge and attack using a scripted sequence. Both humans can hit it. Both see the same knockout and the bot returns for round two. Nobody has to launch a third copy. This proves more than five AI characters fighting on the host alone.

## Current implementation

Room protocol `room11` checks native layout and game-thread support before admission. Use the same build on every client. The single fill toggle requests one independently initialized player per empty seat. Human arrivals take priority. The host publishes the airborne formation in island coordinates when the opening crossing starts. Each bot requests its own tree hawk through its action script. The host steers towards terrain targets and sends dismounts using bot input version 2. Arena positions follow team and place. If any client reports a failed allocation or a lost player, the match ends.

**Experimental.** A successful layout check only verifies selected call sites. Live creation, retention by Seamless Co-op, input timing, damage agreement and round resets remain unverified. The previous NPC builds are retired. Native calls may crash the game.

Use `slots` during an ordinary custom match to inspect native membership. Compare the two logs by room and start number, then by network ID. The local player's debug session can be unbound. The shared data and session flags indicate aliases among the currently loaded players. Distinct data alone does not prove independent control. The logs sample at 200 ms intervals and can miss shorter transitions.

## Local player construction findings

On 1.3.3.0 the remote join descriptor builder at `0x3E4830` takes **PlayerGameData** as its second argument. Earlier notes called it a session. The player constructor at `0x666837` stores descriptor field `+0x28` as player data. The network key is an independent field at `+0x30`. The controller selector at `0x672410` dispatches on field `+0x24`. Type 3 constructs a NetworkManipulator. At `0x666B4E`, a zero key with type 1 or 3 takes the local session path. The holder at `+0x5B8` then owns a PlayerDebugSession and receives a local serial. This explains why binding previously required an impossible extra Steam member. The serial is machine-local and must never go on the wire as a participant ID.

The descriptor builder at `0x3E4A00` allocates a fresh PlayerGameData. Its observed callers include replay creation. That does not establish character/loadout initialization, transfer of ownership, or destruction for a normal player. Verify those and the lifetime of the resulting player before calling the builder in a live game. A successful local constructor alone would not address Seamless removing non-members from its list.

The C# binding accepts a matching created serial, distinct player data and session, and an independently owned local pad manipulator. The host and guest tests use different serials. The internal GameApi LocalMatchPlayer.Create routine returns a serial from the newly constructed player. MatchPlayerGroup creates one actor per game frame and checks for retention before binding the group. This runs only once a bot match is admitted. The local pad variant still needs a live match.

TemporaryPlayerData follows the character initialization path at 0x3E524F. GameDataMan allocates a separate 0x8A0-byte PlayerGameData from a 40-entry pool and assigns ID 10000 plus pool index. The two initialization calls consume a CharaInit row. Release at 0x200980 removes the matching data by pointer. PlayerIns destruction calls it at 0x6674B1, so a successful constructor takes ownership immediately. No replay object or human save is needed for this allocation. Validate the resulting stats, inventory, model loading, lifetime and controller in game before treating this path as proven.

## Input integration

The game thread validates the owned controller and action module, consumes a buffered command, sets action requests, and runs the action update. The action IDs come from the installed common_define.hks. The input buffer preserves button edges and releases stale controls after 250 ms. Below 40% HP bots with a confirmed positive flask stack retreat and request the dedicated flask input (action 7 plus the player flask marker). Character skills use ACTION_ARM_SKILL and weapon arts use L2. Guardian and Raider close directly, Wylder and Duchess flank, and bow users open distance and reposition between shots. The hit dispatcher treats retained bot actors as local on both axes of its attacker/victim table. The game resolves charges, cooldowns, hit reactions and damage. Check the HP and last-attacker logs alongside pad requests.

The initial network controller left players hovering and overwrote input. The new variant selects type 1 during construction to request local player physics. MatchDirections supplies movement and action requests at the two pad polling sites, after the native reset. Only pad objects belonging to retained bot actors receive commands. Other players take the original calls. The game computes button transitions with its own frame argument.

Check the five-second `[BOTS] pad polls` entries. Move and actions count polls, travel and attack count requests, ground and pos report physical state. These counters do not prove that animations played or hits registered. Verify independent movement, landing, hit reactions, attacking and the host's controls in a live match.

## Readiness and verdicts

BotMatchSync waits for each human to confirm the entire roster before admitting the fight. It uses the original room lobby, which remains open across expeditions. The host writes the winning team or draw for each Arena round and the final Battle Royale result. Each result includes the room start and a separate sequence so a replayed draw cannot advance the score twice. Room ownership changes and incomplete deployment end the bot session. The in-memory lobby tests cover message ordering and failures. They do not exercise Steam delivery, actor retention or damage synchronization.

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
