# Bots: AI Nightfarers that play the match (owner doc)

Leonardo, 2026-11-06: a match where bots take the place of missing players. They farm, level up, fight each other and fight
players, as close to a player as possible. Two uses: **test subjects** for mocking whole matches on one PC, and **a real mode**
for players who want to play against bots. **Friends and bots in the same match** (two friends + 4 bots) is a requirement.
This reverses "bots are not a game feature" (DECISIONS 2026-10-24); the decision line is in DECISIONS 2026-11-06.

Engine facts stay where they are: `re/MEMORY_MAP.md` §15 (bot manager), §18 (puppets), TECHNICAL_NOTES §4d, research memo
`archive/research/OFF-3-bots.md`. Cards: TASKS "Bots". This doc owns the design, the plan and the open questions.

## 1. What we already know `[VERIFIED]` unless tagged

| Fact | Proof |
|---|---|
| The game ships its own AI Nightfarers: `CSNpcBotMan` + `NPCBotTableParam` (vanilla design: solo player + 2 AI teammates, never used by a shipped event). The battle AI `029999_battle` (`Common_NPC_AI`) plays a Nightfarer: skills, ultimate, items, guard, dodge, revives. | OFF-3 static, OFF-4 run |
| Event `2003[97](table)` arms the manager, `2003[98]` removes its bots. Our `common.emevd` events run them on our flags. | OFF-4 run 2026-10-22 |
| The manager holds 2 bots, but **writing −1 into a slot makes it forget that bot**: the bot stays with its AI, the next table spawns 2 more. 5 bots kept that way. | OFF-5 runs 1-2 |
| Bots are `CS::PlayerIns` in character set 14 (`WorldChrMan+0x9AF0`), handles `0x…10E0000n`, NpcParam 600040000. **Team 29 written on them → they fought Leonardo, each other and the monsters.** No reverts. | OFF-5 run 2 |
| The game spawns an armed table only once the host is on the ground (held through the hawk ride, spawned at the landing). | OFF-5 run 2 `[timing]` |
| Logic `030000_logic` follows the host player and fights what it sees. Logic `031000_logic` (small-base invaders) guards its camp within 80 m. Neither roams the map. | OFF-3 strings |
| `2003[97]` refuses when `[[exe+0x3C13258]+0xDC8]+0x14` > 1. What it counts: UNKNOWN (party size `[HYPOTHESIS]`). | static |
| A second system exists: **hostile Nightfarer invaders at small bases** (`SmallbaseInvationNpcParam`, NpcParam `6000300x0`, team 6), placed by the map pattern; count override `DebugOverrideInvationNpcNum`. Whether they are synced in multiplayer: UNKNOWN (likely, as map enemies `[HYPOTHESIS]`). | OFF-3 strings |
| Puppets: the same creator can put a PlayerIns into the **player list**, but that needs 3 hardware breakpoints and a guard against Seamless Co-op's sweep. The player build has only **2 free hardware slots** in an expedition (TRAPS). | ORCH-2, TRAPS |

## 2. Design (C# mod, approved by Leonardo 2026-12-27; DECISIONS)

**What the player gets.** "Fill with bots" in a custom room. The room may then start with one player; bots named "Bot 1" to "Bot 5" take the
free places, as rivals or as teammates.

| Mode | Bots |
|---|---|
| Battle Royale Solo / Duo / Trio | Start spread over the island, fight enemies, level up with time, run from the tide, hunt at the end. They come back after a death until the deathmatch, and are out for good after it |
| Arena up to 3v3, Free-for-All | Level 15 like the player, new ones every round |

Friends + bots: every mode since 2026-12-28 (what is not run yet: TASKS BOTS-5 and BOTS-6). Not in the first version: the public queue, the hawk, bots that pick up
or drop loot, server stats. The difficulty is set with Leonardo after he plays it.

**How it works** (engine facts: MEMORY_MAP §42, §15, §18)

- **Create:** the game's own function, without its bot manager, so more than two at once and each where we want. They live in the game's own
  bot list, which Seamless Co-op does not clean, and are read as `Player`s with `IsBot` (`BotRepository`).
- **Steer:** an order "walk to this place", by the game's own paths, during which the bot fights nobody; or no order and an **opponent**
  (enemy, player or bot): the bot comes close to it from any distance and fights.
- **Brain (Mod):** picks a goal per bot: out of the tide, a rival it sees, its own team, an enemy to farm. The order to walk is only for the
  tide and for standing still before a round; everything else is an opponent, because the older build saw bots walk to one from 231 m (§4).
  A bot teammate has no opponent in a Battle Royale: it follows the local player, as the game made it to.
- **Teams:** a rival bot alone is Indiscriminate, like a rival player. The bots of a team of two or more get team type 80 or 21, which are
  enemies of everybody else and friends of themselves (MEMORY_MAP §4).
- **Friends + bots** (Arena, Free-for-All): bots have the free places of the room, and a player who enters takes one from them. The match host's
  game plays every bot (`BotsModule.PlaysBots`): goals, HP, overtime drain, who killed it. Each second it tells the others which character
  each bot has (`BotAnnouncement`, message topic 10: bot, number of the character, round, Nightfarer, the host's player number). They create the
  same one in the same place of the game's list, give it the same level and only show it; the game itself sends its position and HP (MEMORY_MAP
  §42). The place is one of the host's companion places, 9 for Bot 1 down to 5 for Bot 5, so that a raised copy of a Revenant host finds the first
  ones free. The host's player number has to be 1 to 3, or the HP would not be sent: the log says so and the match goes on without bots.
  A game says "ready" for a round only once it has every bot of it. A bot's death goes over the kill feed, so everybody counts the same.
- **Friends + bots in a Battle Royale:** a game moves a bot well only near its own player (MEMORY_MAP §42), and friends are far apart on the island. So
  each game plays some of the bots, around its own player: start place, hunts, tide, level, death. `BotDealer` says which, the same in every game:
  a bot teammate goes to its (first) player, the teams of bots alone go to the players in turn. The bot's place is one of *that* player's companions,
  because the game sends HP by the place. A player whose number in the game is above 3 plays none.
  - Another game only makes its copy while the bot is within 300 m of its own player (it needs the ground there). The bot's game says where it is once a
    second (topic 11, in the frame of the island, which every game shares) and which level it has (topic 10). It also says where it created the bot (topic
    12): the copy gets that birthplace, or it would stand somewhere else (MEMORY_MAP §42).
  - In the deathmatch the mod takes 34 HP a second from a bot outside the circle, as the tide does from a player. The game's tide does nothing to bots, and
    without it a bot that never reaches the circle keeps the match open.
  - Who is still in the match does not depend on seeing the bot: its game says that it stands (topic 10) and when it is out for good (topic 8, as for a player).
  - A player who leaves: after 10 s of silence their bots go to other games, which give them a new character.
- **Teams with players and bots:** on a game that plays bots a rival player with a bot in their team gets the bots' team type too (80 or 21), or the
  bot would fight its own teammate. The other games only need to know who is a rival: Indiscriminate.
- **Loadout:** CharaInitParam rows 90000 to 90006, the Nightfarers at level 1 with their own weapons, then `UpdateLevel`.
- **Level:** the function the Arena uses on the player (`PlayerRepository.UpdateLevel`).
- **If creating them this way fails in the game:** create through the bot manager (§1), move bots out of sight, levels from the CharaInitParam rows (at most 13).

## 3. Plan

| Step | What | State |
|---|---|---|
| 1 | Arena and Free-for-All with bots, from the custom room ("Fill with bots") | Built 2026-12-28. First run: two failed runs, then a whole Arena 3v3 **PASS** (testing-log/2026-12-28-arena-bots.md); Free-for-All not run |
| 2 | Battle Royale with bots | Built 2026-12-28. Second run: a whole match, decided; the tide and the deathmatch need one more run (testing-log) |
| 3 | Difficulty (damage, HP, level per minute), with Leonardo | After he plays 1 and 2 |
| Phase 2 | Friends + bots. First a technical test, one bot on two games, then Arena, then Battle Royale | Technical test **PASS** 2026-12-28 (testing-log/2026-12-28-shared-bot.md). Arena **PASS** 2026-12-28, four runs (testing-log/2026-12-28-arena-friends-bots.md; what is open: TASKS BOTS-5); Free-for-All not run; Battle Royale built 2026-12-28, second run **PASS** in Solo (testing-log/2026-12-28-br-friends-bots.md; what is open: TASKS BOTS-6) |

There is no separate technical test any more (DECISIONS 2026-12-28): the first match with bots is also the first run of the game calls in
MEMORY_MAP §42. The log lines start with `[BOTS]`.

**Code:** `BotsModule` (characters, levels, deaths, comebacks, adds the bots to the snapshot's players), `BotBrain` (whom they go after),
`BotDealer` (whose game plays which), `BotIds` (their numbers in the room and the match), `BotRepository` and `EnemyRepository` (GameApi), `MatchTeams.GetRivalTeamType`.

**Numbers to tune:** level 1 to 12, one every 75 s (`BotBrain.GetBattleRoyaleLevel`); goes after the local player within 130 m (until 160 m), another
rival within 35 m; runs up to an opponent from 14 m until 9 m; comes back 14 s after a death;
starts 150 to 380 m from the player and 80 m from the others; the match's first
rival starts 38 to 77 m from the player instead. When no rival bot fights the player (30 m) or gets nearer (10 m in 10 s, within 130 m), the farthest one is brought, with its team, beside an enemy about 80 m (56 to 112) away: 10 s after the last one, 25 s after a fight; a second team joins after 45 s, never a third. A bot dies at 0 HP when nobody can revive it; with a teammate standing it is downed, and each rival hit takes 3 s off its bleed-out, as for a player; more than 450 m away it gets a new place near the player.

**Limits of this version:** no Revenant and no Executor among the bots (their family and beast count as friends of every player); weapons stay at
+0; a downed local player is not promised a revive by a bot teammate.

## 4. Findings log (newest last; one line each, details in testing-log/)

- 2026-11-06: design written (this doc). Old OFF-5 code to restore: git `72f7689` (`features/bot_match.rs`, bot views in `game/views.rs`).
- 2026-11-06: **BOT-1 done**: `bots-fill` PASS, 5 hostile bots kept from the bot set at `WorldChrMan+0x9AF0`, fighting (HP falls). The HUD labels them `?NpcName?` (name text missing: BOT-2 killfeed / names). Their max-HP field reads 1/3 of HP (MEMORY_MAP §18).
- 2026-11-06: **BOT-0 answered** (`mi-bots-sync`): the solo gate counts the session's players; held at 1 the host spawns bots in a session, but
  **the client never gets them**. The small-base **invaders are on both games with the same handles**. So friends + bots = row 2 of §2f:
  build on the invaders (their team written on every game like a rival's, our brain on top). Solo bots keep the bot manager (engine A).
- 2026-11-06: **BOT-2 done for Solo** (`bots-match` PASS): bots count in the elimination (each its own team), a bot's hit on LOCAL is a
  rival hit (so a bot kill is a defeat), a bot killed by LOCAL / another bot / the tide is out, a bot killed by a mob is replaced 14 s later
  by a new one (killer from the bot's `+0x1A0`). **Spread:** each new bot is moved once to a living enemy ~200 m from LOCAL, each in its own
  direction (`game/botspread.rs`). Seen: bots fight their camp, and over time **walk towards LOCAL** (logic 30000 follows the host: 231 → 43 m
  in about a minute for one bot); none warped back. Not done: killfeed names (`?NpcName?`), levels (BOT-4), a real roaming brain (BOT-3).
- 2026-11-07: **BOT-5 done** (`mi-bots-menu` PASS): Bots On in Matchmaking Settings, the Battle Royale card, Commence Solo -> 5 bots
  at 200-300 m, at least ~89 m apart, none near LOCAL at the landing (screenshot `landed`). The extra bot of a round is sent away too.
  The added card row 17 does not show (`bots-card-lab`). Regression `mi-br-card` PASS.
- 2026-11-07: **Leonardo's first match** (player zip, log `nrpvp_2026-11-07_12-44-18.log`): the bots stayed alive at their far camps for
  the whole match and never came; his tide death was judged a mob death (stale last-attacker field, TRAPS) so the game respawned him and
  the match never ended. Fixed: tide by the rain SpEffect (`tide-defeat` PASS), a defeated LOCAL with only bots left loses at once, the
  hunt (`bots-match`), the Bots row dev-only, the row's breakpoint only in the Roundtable (it was arming in the expedition menus).
- 2026-11-07: **Leonardo's second match** (dev build, `dist\logs\nrpvp_2026-11-07_14-18-40.log`, "much better"): 9 hunts, each bringing a
  bot from 170-433 m to 93-124 m; he killed 4, mobs killed 3 (replaced). The WIN came early: the last bot died to a mob as LOCAL died, and
  the replacement could not spawn while LOCAL respawned. Fixed: a bot owed a replacement keeps the match open (`World::bots_pending`), a
  replacement missing after 150 s is given up. `bots-match` PASS.
- 2026-11-07: **BOT-KF**: bots are on the killfeed. Each bot has a stand-in id (`world::bot_session_id`, `0xB000 | n`) and the name
  "Bot N" (spawn order); a bot killed by LOCAL or another bot gives "X killed Bot N", by the tide "Bot N was consumed by the tide", by a mob
  nothing (it is replaced); a bot's kill on LOCAL now names the bot (it read "A player" before). `bots-match` PASS: five "leo killed Bot N"
  lines handed to the game's toast.
- 2026-12-27: how to steer a bot, read in the exe and the bot's script: MEMORY_MAP §42. The lines above are from the older build; its rules and
  traps still count, its code and its "Bots: On" setting do not (its design is in git before this date).
- 2026-12-28, Arena 3v3 alone with 5 bots: room, teams, spawns and rounds work; the bots were created but Leonardo saw nobody. Our code changed them before their body was loaded and never asked for the animation they appear with.
- 2026-12-28, second run: waiting for the body showed that it never loads. A custom room is a session, and there the game loads no body for a character nobody owns (MEMORY_MAP §42). `CreateBot` now registers this game as the owner.
- 2026-12-28, third run: PASS. All 5 loaded in under half a second and fought two rounds, 2-0. Leonardo got all 6 kills; the ally Bot 2 stayed out of round 1 (720/720 HP, 15 to 20 m from its opponent).
- 2026-12-28, fourth and fifth matches: two Arena 3v3 won 2-0, the black screen at the end is gone, first kill by a bot (Bot 4). A downed bot got up again and fought on although it was out of the round: other bots' hits fill its revive bar. Now a downed bot dies after 0.8 s when nobody can revive it (always in the Arena; in a Battle Royale when no teammate stands). Not run.
- 2026-12-28, first Battle Royale: FAIL. All 5 bots loaded; after 3 s the game took the bodies of the 4 far ones away (its own distance limit), the mod forgot those characters without removing them, and the game soon made no more. The one left stood 30 m under an enemy on a roof it could not reach. Now a bot stays loaded up to 1000 m away, a lost character is removed first, and only enemies on walkable ground count. Not run.
- Open, for the difficulty review: a bot has the same HP at every level (600 to 840), 3 times what a player has at level 1.
- 2026-12-28, Leonardo: bots must be aggressive against the player, and far ones brought near as in the older build. Written: both numbers above, and closing in (the game's script only steps sideways from 15 to 22 m in a fight, MEMORY_MAP §42, which is why a bot stayed out of a whole Arena round). Not run.
- 2026-12-28, second Battle Royale: a whole match (882 s), Leonardo 4 kills, Bot 4 won. The hunts work: 11 of them, then the bot walks up, closes in and fights. Bots stay loaded at any distance, come back after a death, and the game took every level given. **Far from the player they hardly move** (beyond about 200 m only 2 to 4 of 10 moved in 5 s), so they neither farm there nor leave the tide: all 5 were outside when the deathmatch began. Now a bot nobody sees is put into the circle beside an enemy, and a hunt prefers a place at the player's height (Bot 4 spent 2 minutes on a ledge). Not run.
- Same match, for the difficulty review: a hit of a bot took 11 to 94 HP, mostly 20 to 45; HP did not grow with the level (Wylder 720 at level 1 and 10).
- 2026-12-28, Leonardo on that match: life and damage felt right (leave them); a beaten bot did not die however often it was hit; the first bot came too late (4 min 40 s after the landing: hunted bots were outrun, or stood on a ledge without a way down). **Cause of the first:** SpEffect 102130 was taken off again after 2 s, but the player script only looks at it after the fall, about 3 s after the down, so the body stayed downed (hits pause its bleed-out) until the replacement 14 s later. Now the bot has 102130 all the time while nobody can revive it. Both changes not run.
