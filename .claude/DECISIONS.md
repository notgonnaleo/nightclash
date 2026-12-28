# Decisions made (so they are not re-argued)

One line per decision with date and who decided. Product intent: `re/PROJECT_SCOPE.md`; engineering decision records with evidence (ADRs): `TECHNICAL_NOTES.md`.

- Stack: Rust DLL loaded through me3 next to Seamless Co-op; nothing in Seamless Co-op is modified.
- **The table offers only Solo / Duo / Trio Battle Royale** (Leonardo, 2026-10-19): no normal expedition while the mod is installed. The
  choice opens the stock boss menu; pressing start begins our matchmaking; the game's own "Cancel matchmaking" stops it (no Leave entry). UI-1.
- **ImGui is allowed for players when it is the right tool** (Leonardo, 2026-12-01; **replaces** "No ImGui for players", 2026-10-19):
  native game UI comes first (GFx menus, MENU-0 route A); where that cannot do something we need, an ImGui screen styled like the game
  is fine. "No useless rules for something that works." The 2026-10-20 removal of the old Insert debug panel from the player build stands.
- **Every match has 6 players** (Seamless Co-op's limit; Leonardo, 2026-10-19): Solo 6 × 1, Duo 3 × 2, Squad 2 × 3. Pre-release zips use 2 for testing.
- PvP is always on for rivals; players cannot switch it off. Launching with `nrpvp_launcher.exe` is the mode, until a menu entry exists.
- Hostility: each game keeps itself and teammates on the normal value and marks only rivals (value 29).
- Downed players: teammates fill the purple bar; rivals shorten the bleed-out and never move the bar. Instant death on 0 health was
  rejected on 2026-10-12 (auto-revive items would defeat it); superseded for Solo nights on 2026-10-23, reversed again 2026-10-24 (see \"Downed always\" below); the wish for a Solo die-at-once rule is open again (2026-11-01 entry).
- Investigation first, then building: confirm memory locations with the scanner before adding mod code.
- Matchmaking joins through the game's own lobby (Invite Members path), never a lobby our mod creates; never EAC, never Bandai servers.
- Leonardo only does smoke tests; Claude decides design and order, and does not build tools that are not needed for the goal.
- **Developer control is a text console** (2026-10-20): commands over a named pipe with `nrcon`, so agents can drive a running game;
  the ImGui panel and F-keys were deleted (R5, 2026-10-20). `CONSOLE.md`.
- **Code structure** (2026-10-20): ports and adapters, typed memory views, feature modules, dev code behind a cargo feature; refactor
  before the next big features. `ARCHITECTURE.md`.
- **The crossing line** (Leonardo, 2026-10-22): one line for every start route, diagonal "B" of the route atlas (the longer and higher;
  the "bottom to top" rule is dropped). TASKS HAWK-1b.
- **Superseded (2026-10-24, \"Downed always\"). Solo: a kill is a real death** (Leonardo, 2026-10-23; PROJECT_SCOPE §2): at night 0 HP without a revive item = dead at once;
  the dead spectate; Day 2 respawns everyone at random places. Research first (TASKS M5-8), then M5-9. Kill feed: Leonardo's own
  later system (bottom-right notifications), not now.
- **Superseded for players killed by players (2026-10-24, RW rules). Eliminated = held down, not dead** (Claude, 2026-10-23; implements M5-D; stays for Duo/Trio and as the fallback): the game's death and ~7 s comeback are engine code in
  an obfuscated region, so an eliminated player is kept in the downed state (clock held) until the morning and then stood up with
  the game's own get-up. Spectating someone else is a separate camera card (M5-7). **Solo uses the real death instead** (M5-9,
  from M5-8: SpEffect 102130 + the held comeback). Esc while dead: not now; M5-7 must at least allow quitting (Leonardo, 2026-10-23).
- **Match start = hawk crossing** (Leonardo, 2026-10-21): the start hawk flies one straight line across the whole map and each player
  jumps off where they want (Fortnite style). Replaces separate team spawns. `PROJECT_PLAN.md` §13.
- **Matchmaking direction** (Leonardo, 2026-10-21): stay on Seamless Co-op as long as it carries us, with three must-haves: no
  Steam window or invite ever on a player's screen, everyone arrives ready and the match starts by itself, and the "host" stops being a
  player-facing role. Asking SC's author is out of scope. Studying how SC works (read-only, for interop; never patched, copied or
  redistributed, hard rule 3) is approved, to prepare our own matchmaking/session layer if SC becomes the roadblock.
- **Superseded 2026-10-24 by \"After the first real match\". Nights are elimination rounds** (Leonardo, 2026-10-22; `re/PROJECT_SCOPE.md` §2): no boss, no minions; no respawn at night,
  the dead spectate; a night ends only when one player (team) is left, no timer; only that winner is healed; the others respawn
  spread out at the morning; night 2's winner wins the match, the rest lose; no Day 3 / Nightlord; the 40 m final circle stays.
  At night 0 HP = knocked for the normal 15 s (Solo too; rival hits −3 s, teammates revive); bleed-out over = eliminated until
  the morning, spectating (M5-D, 2026-10-22).
  Research and tests come before code: Leonardo runs Nucleus multi-instance checks for it before the first UAT with his friend.
- **Host leaving mid-match** (Leonardo, 2026-10-21): for now accept that the match ends, and end it cleanly; the real goal is **host
  migration** (Destiny / old CoD style), worked on as far as it goes. The host is picked by the matchmaker (best connection), never by
  luck, and has no player-facing role. **A server host (a PC running the game with no player) is rejected** for now.
- **One owner doc per topic** (2026-10-20); the map is in `CLAUDE.md`. Finished task cards and runbooks leave the docs (git keeps them).
- **Bots are not a game feature; Nucleus is a secondary tool; the orchestrator is in this repo** (Leonardo, 2026-10-24): the automatic offline bots (OFF-5) are gone; the game's bot manager stays as the engine of the orchestrator's puppet players. `scripts\deploy-nucleus.ps1` stays for quick two-window checks of plain rules (no event files, no `-Me3`); anything that needs our event files runs through `nro` (offline, puppets) or a friend session. `nro`, its scenarios and tools live in `crates/nro*`, `scenarios/`, `tools/`, `pins/`.
- **Docs are small files with one owner each** (Leonardo + Claude, 2026-10-24): STATUS holds only "now" (≤ 8 KB), results go to `testing-log/`, traps to `TRAPS.md`, decisions to `DECISIONS.md`, tools to `TOOLS.md`; a card's acceptance is a scenario where it can be.

- **`nrscan` deleted** (Leonardo, 2026-10-24): the external scanner/poker of Nucleus games was replaced by the in-DLL console and the orchestrator; it stays in git history (`git show cbbffa2:crates/nrscan`). `nrcon` stays (console client; reaches several games with `--all` / `-i N`).
- **No winner's choice; the final fight is the whole of night 2; everyone sees the report** (Leonardo, 2026-10-24): winning ends the match with nothing offered (PROJECT_PLAN F13 dropped); the final arena is the fight between all players on night 2; winner and losers both get the game's report / Result screen and return to the Roundtable. Contraction and sudden death stay as designed in PROJECT_SCOPE §4 until Leonardo changes them. Verified on one PC 2026-10-24: after the ending, win and loss both go Result → Reward → Roundtable (testing-log).
- **After the first real match: the rule set changes** (Leonardo, 2026-10-24; cards RW-*, TASKS): (1) a player killed by another player/team or by the night-tide is **defeated for good** and becomes a spectator, who may keep watching or quit to the Roundtable and search again; (2) a defeated player drops their items (red phantom) on the ground for others to loot; **runes are discarded, not dropped** (Leonardo, 2026-11-01); (3) death by a mob or boss is the vanilla death: respawn with items, fetch the runes; (4) ~~Dormant Powers and weapons from bosses drop only for the team/player that landed the last hit~~ (superseded: RW-5 parked, orbs stay vanilla, 2026-10-31); (5) Day 1 and Night 1 run their normal length with **no night-tide**; the tide's vanilla behaviour starts on Day 2; (6) the match ends the moment one team/player is left alive, even in the first minutes; (7) a private match joined by password, outside matchmaking. Fixes: respawn far from all players; runes shared only inside the own team; no other player's map/compass position and nametag/lifebar only for the player you target; enemy count and strength use the vanilla Solo/Duo/Trio values. **Supersedes** "nights are elimination rounds / losers get up at the morning" (2026-10-22) and the M5-9 hold-until-morning for players killed by players; night 1 is no longer a round of its own.
- **Downed always, in Solo too** (Leonardo, 2026-10-24, after talking to a player; reverses "Solo: a kill is a real death" of 2026-10-23): no insta-death. A player at 0 HP is downed for the normal bleed-out (rival hits shorten it, rivals cannot revive); when it runs out the death is judged: a rival or the tide = defeated for good, anything else = the game's own respawn. Solo, Duo and Trio behave the same. Die-at-once (SpEffect 102130, flag 10007420) stays only as a one-PC test aid (offline solo has a revive effect).
- **Spectating = the mod's moved body, on by default** (Leonardo, 2026-10-25, Nucleus 3-player test): with `spectate 0` the game does nothing for a defeated player (no native spectator in our rivals-only match), so the held, invisible body follows a living player and the game's follow camera shows them. Works ("exactly like I wanted"), camera movement still to be smoothed (find the follow camera's target: `ChrExFollowCam` +0xA0 holds the followed position history; TASKS).
- **Map and compass show only your own team** (Leonardo, 2026-10-26; card RW-9): rival players and teams must never see each other's position on the world map or the compass bar, so the UI does not hand out where the enemies are and hunting stays a player's work. **Solo** = no other player on the map or compass. **Duo / Trio** (same rule) = a player sees only their own team's members there. Built 2026-10-27 for every team size (`game/hudfilter.rs`, PRs #21 / #22: a rival is on no map pin, compass mark, party bar or name tag, incl. the edge arrow; teammates stay); `game/maphide.rs` is the Solo fallback. Duo / Trio teammate runs are still untested. Teams otherwise behave as in vanilla (teammates keep their map / compass marks, name and bars). **Life bars stay vanilla** (Leonardo, 2026-10-26, withdrawing his stricter wording): the enemy bar a player gets by lock-on (R3), by hitting a player, or when that player's HP drops is kept as the game does it; nothing to hook. Name tag and party bar were hidden for rivals with the same hook (levers in MEMORY_MAP §20); open: the pin toast (TASKS RW-9).
- **Seamless Co-op will be replaced by our own networking** (Leonardo, 2026-10-30, while designing RW-5): do not build new cross-game features on SC's lobby, chat or flags. Features that need the other game's knowledge (RW-5: who landed the last hit) go behind the data channel (`net::bus` facts, NETWORKING §4); the game's own knowledge is the source on each side. Fail-open (vanilla behaviour) while a verdict is unknown.
- **RW-5 = first to loot, no last-hitter logic** (Leonardo, 2026-10-31): only the first team to OPEN a boss's Dormant Power screen may choose from it; the claim is made at open time and sent on the data channel (`ORB_CLAIM`); other teams' games lose the orb's interaction by nulling its `MapItemMan` slot. Supersedes the old "blank boss rows + verdict" plan (`rw5-boss-drops`). Skeleton merged (PR #26), off by default (next entry).
- **Boss orbs stay vanilla for now** (Leonardo, 2026-10-31, after the RW-5 skeleton): everyone can loot every Dormant Power orb, no claim, no last-hit rule. Reasons: the blank-the-pointer switch also stops a client claimer from picking (the client needs the host's copy), a second kill overwrites an unpicked orb's slot, and the real fix (interaction call-site hook) is an RE spike with crash risk. Rune lock for the killing team (RW-8) is the only boss-reward rule for now. The skeleton stays in the code, off (`orb_auto 1`), for a later discussion.

- **Match deaths: only a mob death respawns** (Leonardo, 2026-11-01): in a Battle Royale match a death by a mob, a boss or a fall is the game's own respawn; a death by a rival or by the night tide / zone is final (defeated for good, then spectate or the Roundtable). Nobody respawns after a rival kill. Falls count as mob deaths.
- **Runes of a defeated player are discarded** (Leonardo, 2026-11-01; RW-3): items drop where the victim fell, runes do not.
- **Solo night revive item: follow vanilla, test first** (Leonardo, 2026-11-01): `re/PROJECT_SCOPE.md` §1 wants a Solo kill at night to be a real death at once unless the player carries a revive item (Wending Grace, goods `0x400002BC`) that then works as in vanilla. Not decided as a rule and not built; it may already behave so. First step is a test card (TASKS "Solo night death"); the entry "Downed always, in Solo too" (2026-10-24) stands until then.
- **Next priorities and what waits** (Leonardo, 2026-11-01): firm next steps are Sites of Grace blocked during PvP combat and a first Duo / Trio test. A match time limit and the Solo die-at-once rule are open ideas, no schedule. Arena (MODE-02) comes after the first release; the code must be decoupled so a new mode is an assembly of existing modules.
- **Language** (Leonardo, 2026-11-01): code, comments and docs are English only.
- **Seamless Co-op's author is not contacted** (Leonardo, 2026-11-01): we never modify or redistribute SC, so there is nothing to ask. Docs no longer plan an "ask before release" step.
- **Red Phantom scrapped; scope synced with the game** (Leonardo, 2026-11-01): items just lie on the ground, no figure (simplicity first). What the build drops (weapons, talismans, consumables) is enough. The "sudden death" stage of the old scope is dropped as a term: respawns are already off, so the only open piece is a stall-breaker at the closed final circle (the vanilla tide damage today). Time limit: use the game's own limit if one exists, else define one (open, not built). `re/PROJECT_SCOPE.md` now ends with a "Scope vs game today" table that the agent keeps in sync.
- **The current build is the release candidate; core gameplay is frozen** (Leonardo, 2026-11-01, after a two-player Solo test with a friend): the Battle Royale core is exactly what we want to ship. Only three checks remain before Battle Royale is finished: (1) Sites of Grace blocked during PvP combat (TASKS GRACE-1), (2) Duo / Trio tested (DUOTRIO-1), (3) the vanilla revive item (Wending Grace) when a player is downed (SOLO-REVIVE, a test first). Everything else waits. Focus now: refactor and tooling (decoupled modules, better scenarios), then those three.
- **Refactor plan adopted** (Claude on Leonardo's brief, 2026-11-01; Opus 5.5 planned it, `REFACTOR_PLAN.md`): Battle Royale becomes one assembled list of modules (a `Ruleset`), `night_match` splits into ordered match rules, hook modules become thin adapters in the Feature list, each console command lives with its module. Two deliberate deviations from ARCHITECTURE: (1) `TeamCtl` and `CombatCtl` stay core services in the loop (every mode needs them); (2) config stays **one flat `nrpvp.toml`** with typed slices in code, instead of toml sections, because `nro`'s `[config]` keys, its forced config and preflight P7 depend on the flat keys. Behaviour of Battle Royale must not change; each PR proves it (unit/golden tests, named scenarios).
- **Two blockers come first: the match survives the host leaving, and more players** (Leonardo, 2026-11-02): top priority of the project, whatever the effort; supersedes "UI first" and the order in STATUS §3 until they are settled. **Host migration without any pause is the goal; a Call of Duty style pause (everyone reloads and comes back where they were) is the last resort.** Supersedes "accept that the match ends" (2026-10-21) and S10's no-go, which rested on static reading only. **Target: up to 12 players per match** (supersedes "every match has 6 players", 2026-10-19, once it works). Independence from Seamless Co-op stays the long-term wish; plan in HOST_MIGRATION.md.
- **Host migration first; player count later and only on good results** (Leonardo, 2026-11-02, same day, narrowing the entry above): 12 players is no longer a committed goal. Code lives in `nrpvp` on a branch, in a module behind a cargo feature outside the player build, not in a separate project (Claude's recommendation; HOST_MIGRATION §4).
- **NET-7 (sign-in without Bandai's server) released with guards for the lab stage** (Leonardo, 2026-11-02; resolves the hold of NETWORKING §7a): emulated Steam ids only, `Menu.IsEnableOnlineMode` false, instance exes blocked from the internet by a firewall rule Leonardo adds himself, nro's TCP watch must show no public endpoint. **Real Steam is a separate go/no-go** before any Friend Session on this path.
- **Use the game's own host migration** (Claude, 2026-11-03; HOST_MIGRATION.md): the exe promotes the new Steam lobby owner by itself, so no hook and no own migration unless FS-HM1 shows one is needed. Supersedes S10's no-go.
- **Priorities** (Leonardo, 2026-11-03): (1) GRACE-1, (2) finish the match start: MM-3g, MM-7, no Steam invite on the overlay, (3) killfeed. The sessions with friends are ongoing; he reports when he has the logs, so agents do not chase them.
- **Priorities changed the same day** (Leonardo, 2026-11-03): GRACE-1 done; the green beam of a rival's pin first, everything else frozen until it is gone (done, `mi-pin-beam`); then the killfeed, discussed with him before any build; the match start (MM-3g, MM-7) after that.
- **Killfeed design** (Claude, 2026-11-03; Leonardo handed the choice over: "something that reminds of Warzone / Fortnite", he may change it): game toasts at the bottom right, `downed` and `killed` lines, character names (not Steam names), own team blue, rivals red, the last rival who hit gets the kill, no shared kills, no count of who is left (Leonardo took it out). Why toasts and not blinking messages: they stack and fade like a feed and do not cover the fight (`re/TOAST_KILLFEED.md`).
- **Suite mode (N9) shelved** (Leonardo, 2026-11-02): one launch for many scenarios was built (branch `claude/nro-suite`, commit 0b5f9f4: console `reset` / `state` / `cfg`, `nro suite`, `scripts/suite.ps1`) but never run on the game and the estimated gain is small (about 20 to 12-15 min per full run, each scenario still loads its own expedition) against the risk of state leaking between scenarios. The headless rule twins (N6, `cargo test -p nrpvp sim_`) and `-Tag smoke` cover the speed need. Pick the branch up only if full runs become a bottleneck again.
- **GRACE-1 values** (Claude, 2026-11-03, Leonardo may change them): 15 s after the last hit (`grace_combat_secs`), a rival's HP falling within 30 m counts as my hit, and the lock ends early with no living rival within 100 m. Leveling up is blocked with the heal: the game's switch covers both. No message to the player for now.
- **Zero clicks after Commence, with fallbacks** (Claude, 2026-11-05; Leonardo's priority of 2026-11-03): the mod calls the game's own lobby job and ready mark (MM-3g, MM-7; `game/matchstart.rs`), no menu opened by the mod. A missing player no longer holds the match: after 60 s everyone in the lobby goes ahead if at least `mm_min_players` are here. If the game makes no lobby in 20 s the host gets the old Invite Members prompt. The joiner's way in is the link; the host's Steam invite (which shows a notification on the joiner's screen) is only a fallback after 25 s (`mm_join_auto = "link+invite"` in the player build). `mm_auto_start` stays off by default in the developer build so older scenarios keep their steps.
- **Launcher app (LAUNCH-1)** (Claude, 2026-11-06; Leonardo asked for a Riot / FFXIV-style launcher with an install wizard and left the stack open): **Tauri 2** (`crates/nrpvp-app`, `NightreignPvP.exe`): Rust for downloads, zip and Play, the UI as plain HTML/CSS/JS so the web draft's look carries over; no Node build step; one exe that needs WebView2 (built into Windows 10/11). Play reuses `nrpvp_launcher.exe`'s code (now the `nrpvp_launch` lib) and closes the app. Rejected: egui (styling it like a game launcher is slow work), Electron (size and RAM).
- **Release hosting: a public, binaries-only GitHub repository** (Claude, 2026-11-06; Leonardo agreed the same day and creates the repository himself. **Nothing is published there until the final test session with more than 3 players**; the launcher is a draft until then): the source repository is private, so its releases cannot be downloaded by players. `notgonnaleo/nightreign-pvp-releases` gets one release per version with `NightreignPvP.zip`, `NightreignPvP-Launcher.exe` and `release.json` (version, SHA-256 of each asset, pinned game exe and `nrsc.dll` hashes, patch notes). The launcher reads `releases/latest/download/release.json` (no API call, no rate limit). `scripts/publish-release.ps1`, RELEASE.md §5b.
- **Seamless Co-op is never in our release** (CLAUDE.md hard rule 3) and has **no GitHub release for Nightreign** (checked 2026-11-06: `yuiamoroll/NightreignSeamlessCoopRelease` holds only data files and `VERSION`; the mod is on Nexus, mods/3). The launcher installs from a GitHub release of that repository if one ever appears; until then it opens the Nexus page and installs the zip the player downloaded (found in Downloads by its content, or picked). An existing `nrsc_settings.ini` is kept.
- **No name tag on a locked-on rival** (Leonardo, 2026-11-06, from an in-game screenshot): a rival under lock-on showed its name twice, once over the game's own enemy life bar and once in the overhead name tag (class icon + name) that RW-9 let through for the lock-on target. Leonardo keeps the name over the bar, so the name tag site now hides every rival, the lock-on target included (`game/hudfilter.rs`). Supersedes "name tags only on the target" in RW-9.
- **Bots are a game feature again** (Leonardo, 2026-11-06; reverses 2026-10-24): AI bots fill a match to 6, for one-PC test matches and for players who want to play against bots; friends and bots in one match is required. Design by Claude in [BOTS.md](BOTS.md): the game's own bot manager (set 14, no player-list puppets in the player build), a host-side brain on top of the game's AI, solo first, friends + bots after the BOT-0 sync spike; entry recommended as a second card "Battle Royale (Bots)" (fallback: an "Allow bots" backfill setting in `nrpvp.toml` / launcher).
- **Bots: the entry is a Bots switch in Matchmaking Settings; no separate build** (Leonardo, 2026-11-06): the stock "No. of Password
  Players" row becomes Bots Off / On; Bots On + the Battle Royale card + Solo starts a match against 5 bots at once, in the normal build and
  zip. Bots start in separate places, never next to the player. A second expedition card was not possible (the game ignores new row ids).
  The `play-bots.ps1` / `dist-bots` path was removed. BOTS.md §2e.
- **Bots are a developer option for now; more aggressive** (Leonardo, 2026-11-07, after his first match): the Bots row shows only in
  the dev build (`menuflow::BOTS_MENU`); the player zip leaves the row as the game's own until bots are further along. Bots should come
  for the player: every minute the farthest living bot beyond 150 m is brought to a living enemy ~100 m from the player (BOTS.md §2b).
  A defeated player with only bots left loses at once. The Night's Tide fix (rain SpEffect) was his priority.
- **Bots for players again, as an offline training mode (beta)** (Leonardo, 2026-11-07, after his second bots match, which he liked;
  supersedes "a developer option for now" of the same day): the Bots row is on in the player build; its help says it is an offline
  training mode, Solo against 5 AI bots with no other players. Bots Off stays the online Battle Royale queue.
- **K/D scoreboard in the match** (Leonardo, 2026-11-07): own numbers only, shown as the game's blinking centre message when the pause
  menu opens (Esc / pad Start); mob and fall deaths count as deaths. Not a separate key (no free pad button), not the key-guide text
  swap (tried, reverted). The professional version is a GFx edit of the game's menus with JPEXS, later (SCOREBOARD §8b).
- **No match timer: the Night's Tide closes as far as possible** (Leonardo, 2026-11-07, after looking at how Fortnite, Apex and
  Warzone end a match: none uses a fixed timer, the zone closes almost to nothing and that forces the end). The final circle of
  Night 2 closes to a point (TIDE-MAX, `gamedata/playarea-rows.json`); the tide's damage stays vanilla (he finds it balanced).
  "Most kills wins, then most HP" is only a tiebreak for edge cases (simultaneous deaths, a stalemate cap) and is not built.
  Replaces PROJECT_SCOPE §1 "the final circle keeps the game's size (40 m)".
- **Matchmaking is finished** (Leonardo, 2026-11-07, after the 3-player friend session): the zero-click flow (Commence, nothing else,
  no Steam window, no Steam notification) is how it was wanted from the start; no more changes planned. MM-8 (host by best connection)
  and the 3-team Duo match stay ideas, not work.
- **F10 while defeated also leaves the session** (Leonardo, 2026-11-07): today a host who presses F10 goes to the Roundtable but stays
  in the session (and stays host) while the others play; leaving should take the player out of the session at once (TASKS FS7-8).
- **A downed rival's near-death gauge stays hidden** (Leonardo on Claude's advice, 2026-11-07). Report (friend session 2026-11-07):
  in Solo a downed rival showed no gauge. RCA: the RW-9 HUD filter (`game/hudfilter.rs`, since 2026-10-27) hides every rival's party bar
  and name tag so their position does not show through walls; the gauge over a downed character is drawn by that same name-tag element
  `[HYPOTHESIS: not yet seen with the filter off; check: two instances, a downed rival, `rivalhud 0` → the gauge shows]`. The removal of
  the locked-on target's name tag (2026-11-06, it clashed with the HP bar and buffs) only affects the one target, so it is not the cause
  for the others. Why keep it: as in Apex / Warzone the downed pose is the signal; the bleed-out time is a teammate's tool (revive or
  not), and a tag through walls would mark the downed player's spot. **A teammate's gauge must still show** (teammates are not
  filtered; checked in DUOTRIO-1).
- **Launcher release path: the public releases-only repository; publishing frozen** (Leonardo, 2026-11-08): a private repository with a token in the launcher was weighed and dropped (the token can be pulled out of the exe, and the installed DLL can be copied anyway). Later, when Leonardo's server and R2 bucket exist, `release.json` and the zip can move there (the launcher only reads one address). Nothing is published until Leonardo says so; PR #68 waits, the next friend session gets the zip by hand. Server sizing: a 2 GB Lightsail is enough if no file passes through the server (downloads and logs straight to the bucket by short-lived links; `release.json` public on the bucket; log upload switchable; a stateless API).
- **Duo / Trio fill short parties with random players** (Leonardo, 2026-11-08; reverses "complete parties only" of 2026-10-19 in MM-6): a player alone, or a pair in Trio, is queued and gets random teammates, as players expect from a battle royale. Needed before the first release. Card MM-FILL (TASKS); it also closes the MM-6 gap that the match does not take its teams from the queue roster.
- **Arena (MODE-02) development starts now** (Leonardo, 2026-11-08): before the Battle Royale release (which waits only for a match
  with more than 3 players) and before the launcher. Reverses "Arena comes after the first release" (2026-11-01). Rules decided the
  same day (PROJECT_SCOPE §Arena 1): a card right below Battle Royale, Solo / Duo / Trio = 1v1 / 2v2 / 3v3, an offline bot at least
  in 1v1, always the Nightlord's arena, spawns facing each other at medium / long range, loadout taken from the Sparring Grounds'
  Sparring Equipment (none = the Nightfarer's default weapon at legendary tier), every weapon at max upgrade, everyone level 15,
  **best of 3** (replaces "win three rounds" of the first draft).
- **Arena details** (Leonardo, 2026-11-08, PROJECT_SCOPE §Arena 1): **Heolstor's** arena, no boss; between rounds everything resets
  **except the ultimate gauge**, which keeps charging across rounds; **3-minute rounds** (tuned in testing); **relics ON** (trying relic
  + weapon + talisman builds is the point; the agent had proposed off); **maximum flask count** for everyone; the loadout is the
  **whole inventory** from the Sparring Grounds (a first slice may bring only the equipped items); loser sees defeat, winner VICTORY,
  then both return to the Roundtable out of the session.
  **Ultimate only in the last round** (Leonardo, 2026-11-08, after ARENA-2's fights, where the gauge never charged in the arena):
  rounds 1 and 2 have no ultimate (the gauge held empty), round 3 starts with it full. Replaces "the gauge keeps charging across
  rounds" above. Agent's note: simpler than charging it, and it makes the deciding round special; a 2-0 match never sees an ultimate.
  **Superseded 2026-11-17, "One ultimate per round" below.**
  **Session after an Arena match** (Leonardo, 2026-11-08): random players leave the session when they return to the Roundtable;
  players who are Steam friends or came in through a direct invite stay together. Today nobody leaves: the game's SC lobby outlives
  the match (MATCHMAKING "Old SC lobby still around"), not an emulation artifact. Built with spike 6 / ARENA-2.
  Checked after the fact (agent, 2026-11-08): Heolstor's `m18` is also the simplest Nightlord arena to use: `m19` is shared by the
  other Nightlords (3× the event script), `m16*` are DLC arenas, `m12` is the Shelter. Open risk is its size (~300 m across, large
  for a 1v1): answer with our own boundary if a real fight shows kiting, not another map (the warp target is one line of data).

## 2026-11-10 — The Arena bot stays at level 13 with the hero's stock weapon (Leonardo)
After his first match against the bot (ARENA-4) Leonardo first asked for a level-15 bot with a legendary weapon, then kept it as it is:
"ta bom assim". The bot uses the game's highest bot table (`NPCBotTableParam` 30000, soul level 13, the hero's `CharaInitParam` kit).
If it is reopened: a table of our own in `regulation.bin` (copies of `CharaInitParam` 30000..30900 at level 15, max-upgrade weapon).

## 2026-11-10 — A won Arena match may count as an Everdark win: accepted (Leonardo)
A won Arena match counts as an Everdark win for the game (seen: the vanilla Sovereign Sigils tutorial at the table afterwards,
testing-log ARENA-4 runs 1794280877..1794281105). Leonardo finds the Everdark reward fair for a won match ("acho justo"), so it stays
for the open release. Seamless Co-op keeps its own save (`.co2`), the vanilla `.sl2` is not touched. What else the win marks
(rewards, journal, win counts) is `[HYPOTHESIS]`: only the tutorial was seen. If it is reopened: keep the Arena WIN from setting the
game's clear flags.

## 2026-11-11 — Cloud: logs first, match data later, accounts optional and later; server in C# (Leonardo)
Leonardo asked whether a database for player logs, matches and metrics is worth it. Decided: a **Send logs** button in the launcher
first (before the open release), match summaries after the release, **optional** accounts later with Steam sign-in and a Discord
link, no passwords of our own, never needed to play. No rankings (no anti-cheat, results come from the clients). The server is C#
(ASP.NET Core) on Leonardo's Lightsail with his Postgres; log files on disk, never in Postgres; no personal data by default (a random
install id; Steam IDs in logs hashed by the launcher). Design: [CLOUD.md](CLOUD.md).

## 2026-11-13 — Player releases live in their own public repository; the launcher needs no token (Leonardo; releases part superseded 2026-11-23)

Releases moved from `aspherya/nightreign-pvp` to `aspherya/nightreign-pvp-releases`: a release in the source repository ships
GitHub's source archives, and a token that can read its releases can read its source. The releases repository is public, so the
launcher reads it without a token and nothing secret is in the exe. A read-only token built into the launcher was implemented
first and dropped once the repository went public: anyone with the exe could have recovered it, and it would have expired on
every player. Only CI holds a token (`RELEASES_PUBLISH_TOKEN`, write to the releases repository only). How-to: RELEASE.md §6.

## 2026-11-13 — Battle Royale and Arena always ship together; CI builds the game data (Leonardo)

No more `arena` cargo feature and no separate BR-only game-data package (`gamedata-player`): every build, dev or player, has both
modes and the saved-loadouts menu. The release workflow builds `dist/gamedata` itself from pinned inputs (original game files +
WitchyBND, ESDLang, Smithbox DLLs, me3; `scripts/prepare-ci-inputs.ps1`) instead of a prebuilt BR-only package, so a change to
`gamedata/` or `tools/loadouts/` reaches players without a manual rebuild. Why: the split kept the Arena and saved loadouts out of
every release (v0.1.28 had the code compiled out). How-to: RELEASE.md §6.

## 2026-11-13 — Merge commits only; release versions count up from the workspace version (Leonardo)

The source repository allows only merge commits (squash and rebase merging are off in the repository settings; branch rules
need a paid plan on a private repository). Why: the squash of the dev → main PR #7 made the next dev → main PR conflict on
every shared file. Release versions: the workspace version (`Cargo.toml`, now 0.3.0) or one patch above the highest tag in the
releases repository, drafts included; no run number. Why: the new releases repository started at 0.1.x, below the 0.2.0 testers
had installed, and the launcher refuses downgrades. How-to: RELEASE.md §6.

## 2026-11-17 — An Arena round ends at 1 HP, with no down (Leonardo)
For the whole Arena match each game holds its player immortal (Set Character Immortality 2004:12, flag 10007520, event 99100920):
a real hit stops at 1 HP and that ends the round (`arenarounds::BEATEN_HP`). Nobody is downed, so no get-up is needed. Why: the
get-up after a down killed the loser early in the next round on real Steam twice (2026-11-15, 2026-11-17, 0.3.0). The bar get-up of
2026-11-16 stays only as the fallback should a down still happen.

## 2026-11-17 — Arena: one ultimate per round, consumables back every round (Leonardo)
- **One ultimate per round:** every round starts with the ultimate gauge full; once used, it cannot charge again in that round
  (hits that would charge it are taken back). Replaces "Ultimate only in the last round" (2026-11-08). Built in
  `game/arenarounds.rs` (`UltOnce`): an ultimate whose gauge drains while it plays is never cut short, the gauge is only kept from rising.
- **Consumables reset every round:** each round reset gives back the pouch consumables captured at the Roundtable
  (`arenaloadout::refill_goods`), as the flasks already were.
- **Ultimates must hurt the rival like any enemy:** some ultimates deal no damage to a rival player (Leonardo, 2026-11-17). Open:
  which ones, and why (TASKS ARENA-ULT-DMG).

## 2026-11-17 — Arena timeout: overtime with an HP drain, then HP % (Leonardo)
At the 3-minute limit nobody wins on the spot: for up to 60 s (`arenarounds::OVERTIME_MS`) each game drains its own player's HP,
2 % of the maximum per second (the bot's too in a bot match), and the first to fall to 1 HP loses the round through the 1 HP rule.
In overtime only the host judges and sends the verdict (both at 1 HP in its view = a draw, played again); nobody at 1 HP at the end
of the overtime = the old HP % judgement. A "One minute left!" message comes 60 s before the limit and the rune counter shows the
seconds left (ARENA-CLOCK). Why: the HP % rule alone rewarded running away after a first hit in a large arena, and flasks skewed it;
the drain forces a fight, keeps a comeback possible and needs no new lag-sensitive judgement. Options weighed: HP % (kept as the
fallback), sudden death (host advantage under lag), replay-only draws (endless).

## 2026-11-17 — The launcher refuses an old mod, and refuses to start without the version check (Leonardo)
`nrpvp_launcher.exe` and the launcher app's Play do not start the game when the installed mod (`VERSION.txt`'s `version` line, else
the app's `release.json`) is older than the newest published release, or has no version at all. **When the newest version cannot be
learnt** (offline, GitHub's 60-per-hour limit, an error, 10 s per request) **the game does not start either**: the player is told to
connect and try again, and `launcher.log` says why. Why: everyone in a match needs the same version, and the old "Play without
updating" link let players into mismatched matches. Claude first proposed starting anyway when GitHub is unreachable; Leonardo
chose to block ("simply does not let the game open"). Accepted cost: a GitHub outage, or a shared IP over the 60-per-hour limit,
stops every player until it passes. Zips built locally without `-Version` say `version local` and are never checked, so
friend-test zips keep working; `NRPVP_SKIP_VERSION_CHECK=1` is the developer escape. How-to: RELEASE.md §5c.
**Amended 2026-12-04, "No GitHub API for releases; a check under a day old counts" below.**

## 2026-12-04 — No GitHub API for releases; a check under a day old counts (Leonardo)
Why: on 2026-12-04 (v0.4.4 release day) a friend's launcher said "GitHub's download limit was reached" and he could not play: the
launcher read releases through `api.github.com`, which allows 60 requests an hour per IP without a token (every open, Play, install,
update and Retry used 2 to 4). (1) The launcher reads `release.json` and downloads every asset through the plain download links
(`github.com/<repo>/releases/latest/download/…`, `…/releases/download/<tag>/…`), which have no such limit; redirects may only go to
HTTPS GitHub hosts and every asset's SHA-256 is still checked. (2) Every successful check is kept in
`%LOCALAPPDATA%\NightreignPvP\last-release.json`; when GitHub cannot be reached, a check **under 24 hours old** decides instead: the
game starts if the install is that version or newer, an older install stays blocked. With no recent check it still blocks (the
2026-11-17 rule). Considered and left out: the mod version in the Steam lobby (`proto` already keeps incompatible builds apart, and
it would split players on every compatible release) and the cloud server as a second address (a shared small box; revisit only if
the download links ever fail). Agent's proposal, Leonardo agreed ("finish them"). How-to: RELEASE.md §5c.

## 2026-11-23 — Releases go back into the source repository, now public at notgonnaleo/nightreign-pvp (Leonardo)

Leonardo transferred the repository from `aspherya` to his account `notgonnaleo` and made it public, and asked that releases be
published in it instead of `aspherya/nightreign-pvp-releases`. The 2026-11-13 reasons for a separate repository (source archives on
every release, a token that reads releases reads source) no longer apply to a public repository. CI now publishes with the built-in
`GITHUB_TOKEN` and tags the source commit; the build-inputs draft stays a draft (drafts are invisible to the public). The workspace
version went to 0.4.0 so the first release here is above v0.3.3. **Bridge:** launchers up to v0.3.3 have the old repository built
in, so every release is also mirrored there (`LEGACY_RELEASES_REPO`, needs `RELEASES_PUBLISH_TOKEN`); their auto-update installs a
launcher that reads the new one. Drop the mirror once no player runs such a launcher. The download page moved here too
(`docs/`, GitHub Pages from `main` `/docs`, Leonardo, same day). How-to: RELEASE.md §5b, §6.

## 2026-11-23 — No mirror: the old releases repository is gone (Claude)

The 2026-11-23 bridge (copy every release to `aspherya/nightreign-pvp-releases`) failed on its first run: the repository had been
deleted. CI no longer mirrors or reads it, and needs no personal token (`RELEASES_PUBLISH_TOKEN` can be deleted). Consequence:
players on a launcher up to v0.3.3 are stopped by the version gate and must download the new launcher from
https://notgonnaleo.github.io/nightreign-pvp/ once. Leonardo tells them in the Discord announcements instead of recreating
the old repository. How-to: RELEASE.md §5b, §6.

## 2026-11-24 — Public name Nightclash; repository renamed, internal names kept (Leonardo)

The project's public name is **Nightclash** (chosen over Nightrivals, Nightfall, Nightmare and keeping "Nightreign PvP"),
applied in one go the same day: the GitHub repository is `notgonnaleo/nightclash` (was `notgonnaleo/nightreign-pvp`), the
download page is https://notgonnaleo.github.io/nightclash/ (the old page address is dead: GitHub does not redirect project
Pages), and the README title, the launcher app's window and texts, the old launcher's title and version-gate messages and the
download page say Nightclash. **Kept on purpose:** crate names (`nrpvp`, `nro`, `nrcon`), `NightreignPvP.exe`,
`nrpvp_launcher.exe`, `NightreignPvP.zip`, `NightreignPvP-Launcher.exe`, the `NightreignPvP\` install folder (the installer and
version gate depend on it), the Tauri app identifier (`io.github.notgonnaleo.nightreignpvp`, the app's install identity) and
external accounts (YouTube `@nightreignpvp`, Discord). Launchers built before the rename have the old repository name built in
and reach the new one through GitHub's redirect, so **no repository may ever be created as `notgonnaleo/nightreign-pvp`**
(that would end the redirect and cut them off, as the deleted releases repository did on 2026-11-23). The release scripts read
the repository name from CI or the git remote, so a future rename needs no script edit. The README shows a flame icon (`docs/brand/flame-light.svg` / `flame-dark.svg`): the silhouette of a game menu icon
(`MENU_MenuIcon_40411`), so it is FromSoftware's art, not ours. Leonardo, 2026-11-24: the flame is the public icon (YouTube
profile picture and banner too); Nightclash is a non-profit fan project, so he sees no problem using it. Source files:
`.claude/experiments/branding/` (gitignored; `make_brand_kit.py`, `make_youtube.py`).

## 2026-11-24 — License: GPL-3.0-or-later (Leonardo)

The code is licensed under GPL-3.0-or-later (`LICENSE`, `Cargo.toml` `workspace.package.license`), replacing the `MIT OR
Apache-2.0` that `Cargo.toml` declared without a license file. Why: Nightclash is an end-user mod, and copies people share must
stay open source; the comparable fan PvP project Twelve Weeks uses GPL-3.0 too. Checked before switching: all Rust dependencies
are GPL-3.0-compatible (MIT, Apache-2.0, BSD, ISC, Zlib, MPL-2.0, CDLA-Permissive), me3 ships in the zip as a separate program
under its own MIT / Apache-2.0 license files, and Seamless Co-op is not bundled. The license does not cover the game's content
(its art and the data in `gamedata/` and the game-data package taken from or based on its files); the README's License section
says so. Relicensing later needs every outside contributor's consent.

## 2026-11-24 — Arena Duo / Trio rules (Leonardo)

Arena Duo (2v2) and Trio (3v3) (PROJECT_SCOPE §Arena, TASKS ARENA-5). Leonardo's choices, asked 2026-11-24:
- **A player beaten while a teammate still fights is out of the round and watches** ("Out, spectate", chosen over a black screen
  and over a teammate revive: the game's own down / get-up is what broke Arena rounds before, ARENA-HP1). Built first as a
  sideline seat: frozen, screen on, moved to the team's bench 25 m behind its spawn, facing the fight. A camera that follows a
  teammate (as the Battle Royale spectate) needs the body hidden from the others, which is unproven for a living player at 1 HP
  `[HYPOTHESIS: EMEVD Change Character Enable State 2004:5 / DispMask 2004:26 on the player; not tried]`.
- **A leaver's team plays on short-handed** (chosen over "the whole team loses"); the match is lost only when the whole team is gone.
- **Prove it with four instances on one PC** (chosen over a 2v1 test mode and over "friend session only"): `nro` takes a fourth
  emulated id, whose save was made by playing the new-game start once.
Agent's rules, not objected to: the round ends when every player of a team is at 1 HP (a player once beaten stays beaten for the
round, so a heal on the bench changes nothing); at the time limit each side's **mean** HP fraction decides (= the sum for equal
teams; a short-handed team keeps a fair number); the host's verdict carries the host's roster team, so its teammates take its
outcome and only the rivals the opposite; teammates spawn 4 m apart; Duo / Trio queues fill a short party with random players as
in Battle Royale (MM-FILL); bots stay Solo only.

## 2026-11-24 — Arena: the beaten player watches its team; Duo / Trio against bots (Leonardo)

Replaces "built first as a sideline seat" of "Arena Duo / Trio rules" above (TASKS ARENA-6). Leonardo, after the four-instance 2v2:
- **A beaten player spectates its living teammates, as in Battle Royale** (the bench was not what he wanted): no control, the camera
  on a teammate, the spectator's switch inputs change who. Built as: frozen, collision and gravity off, moved to a far bench, the
  character disabled there, then the body moved onto the watched teammate every tick (the camera follows it). Leonardo proposed the same idea ("alive,
  invisible and locked, tracking the player alive"). The two-instance lab (2026-11-25) showed the disable hides the body only on its
  own game but freezes it in place for the others, so it is hidden on a far bench before it follows. **If the 2v2 still shows the
  body to the others**, **the fallback is a real death** (Leonardo chose it over keeping the bench): the game hides a dead, held
  body on every game (Battle Royale, proven on real Steam), at the cost of the comeback and level loss at the reset.
- **Bots On with Duo / Trio on the Arena card = LOCAL plus bot allies against a bot team** (2v2: one ally vs two bots; 3v3: two
  allies vs three), offline as the Solo bot match (chosen over "LOCAL alone against a bot team"; friends + bots stays impossible,
  BOT-0). Agent's rules: allies keep the game's ally team 2, enemy bots get 6 so they do not fight each other (29 makes every bot a
  rival of every other); a bot is beaten at 0 HP and replaced at the reset, as in Solo.
- **Ultrawide (UW-1) is on by default in every mode** (Leonardo, 2026-11-25, after the in-game PASS; testing-log 2026-11-25
  "Ultrawide"): no 16:9 bars on a wider screen, nothing changes on a 16:9 one. A wider screen sees more to the sides, which Elden Ring
  PvP accepts, so no 21:9 cap and no Arena exception. `ultrawide = false` in `nrpvp.toml` stays as the off switch; no launcher checkbox.
  Our own one-byte patch, not the community DLLs (one has no licence, the other no source; both need their own loader).

## 2026-11-26 — Cloud database stays Postgres; no database on the player's PC (Claude, Leonardo agreed)
SQLite was weighed after reading Twelve Weeks (its server keeps everything in one SQLite file). Kept **Postgres**: Leonardo has a
server for it and already runs Postgres with EF Core + Npgsql in his other projects, so SQLite's one advantage (nothing extra to run)
does not apply to us. Several programs will read the data (the API, the website, a Discord bot, an admin page), the website needs a
`SELECT`-only role (CLOUD §6), and `extra` fields are `jsonb`. Twelve Weeks' lessons that still apply are rules in CLOUD §2: one API
service, Postgres on the same server as the API, EF migrations from the first table, a nightly `pg_dump` copied off the server and
restored once before the open release, integration tests on a real Postgres. This unblocks CLOUD-1. On the player's PC: no
database in the DLL or the launcher; small versioned files written atomically (ARCHITECTURE §4) and an append-only local match
history that is also what CLOUD-3 sends (CLOUD §8, card CLOUD-3a).

## 2026-12-03 — Cloud server: the shared Lightsail box, kept light; player count from a mod heartbeat (Leonardo)
**Where:** Leonardo's existing AWS Lightsail box with Dokploy, which also runs another project. On 2026-12-03 it had 2 GB RAM with about
230 MB free and 45 GB disk free. No budget for a second box; when the project grows, Leonardo moves it to its own box or upgrades this
one (everything is a compose file plus backups, so a move is: new box, restore, DNS). Weighed and dropped: a separate 1 GB box (costs
money), a 4 GB upgrade (same), free-tier hosts (apps sleep or databases pause when idle, limits change), a home PC behind a Cloudflare
Tunnel as Twelve Weeks does (up only while the PC is on; Twelve Weeks lost its database file to a power cut).
**Kept light** so the other project on the box is never starved (CLOUD §2): no Postgres container of our own when the box already runs one, but a separate
`nightclash` database and user in it (never Dokploy's internal Postgres); the API container capped at 128 MB; a swap file as a safety
net; the heartbeat every 2 minutes. This replaces "API and Postgres in their own containers" from the chat; memory beats isolation here.
**Player count:** the launcher closes after Play (`nrpvp-app/src/main.rs`, `app.exit(0)`), so only the mod can say "I am playing". It
sends a small heartbeat; the server counts installs heard from in the last 5 minutes (CLOUD §9). Leonardo agreed 2026-12-03.
**Order** (Leonardo, later the same day): the server first, so the clients are a plug-in change; on it registering installs, match
submits and log submits come first (CLOUD-1), the heartbeat after (CLOUD-5).
**Migrations as plain SQL files** in `database/`, applied by Leonardo by hand (replaces "EF migrations applied at start", CLOUD §2).

## 2026-12-04 — Cloud tables kept simple; players stored by Steam ID (Leonardo)
Four small tables with `bigserial` ids one file per table in `database/tables/` (`1_players.sql` …): `players` (Steam ID, name, install id), `matches`,
`player_matches` (one player's result in one match), `logs`. Replaces the first draft (separate install, match-report and log-upload
tables with many checks, a migration-tracking table). Each game sends only its own player's row. The Steam ID is stored (replaces "no
personal data by default", CLOUD §3.4) but is self-reported: fine for counts and stats, not for anything a player gains from until
accounts prove it; a notice in the launcher and a privacy page come before players' games send anything. The install key (CLOUD §6)
waits for CLOUD-4.

## 2026-12-04 — Cloud API: Dapper, vertical slices; repositories and services when needed (Leonardo)
**Data access:** Dapper + Npgsql, not EF Core: the tables come from hand-written SQL, upserts use `ON CONFLICT`, and it is light on
the 128 MB container. Replaces "EF Core + Npgsql" (CLOUD §2).
**Layout:** vertical slices while the API is small: `Features/<Name>/` (routes and SQL of one feature), `Models/` (request, response
and row records), `Enums/` (enums stored as `smallint`), `Program.cs` wiring only. Shared SQL moves to a small class once a second
feature needs it, not before. A repository and a service layer are the go-to for complex features; a feature moves to them as a
whole, so handler SQL and repositories are never mixed inside one feature (CLOUD §2).

## 2026-12-04 — Arena Free-for-All (Leonardo)
Why: a group of 3 (or 5) friends could not play Arena, which needs 2 / 4 / 6 (TASKS ARENA-FFA, PROJECT_SCOPE §Arena 1b). Leonardo, asked 2026-12-04:
- **Its own card, "Free-for-All"**, right after the Arena card (chosen over a fourth option after Trio in Matchmaking Settings, on
  the agent's advice: the card needs no new menu option and Solo / Duo / Trio simply do not apply to it).
- **3 to 6 players**, everyone against everyone; **the first to win 2 rounds wins**; a round ends when one player is left standing,
  a player beaten earlier spectates until the next round.
- **The match starts once and nobody joins it later.** Public: the countdown (90 s fill wait) starts when 3 are in the lobby, the
  match starts at once with 6. Private code: a 15 s countdown. A party of 3 starts at once on its own.
  **Amended 2026-12-16 (Leonardo):** the fill wait is 40 s, not 90 s; the queue stays one (3 to 6), no "3 / 4 / 5 / 6 players" choice
  (it would split a small player base into four queues; an exact size is a custom room). Private code is now the custom room.
Agent's rules, not objected to: a party of up to 3 queues together and is split into rivals; a trade with nobody standing is a draw
and the round is played again; at the time limit and after overtime the highest HP % wins the round; spawns on a 15 m circle facing
the centre; no bots yet; FFA lobbies (kind `ffa`) never mix with 1v1 / 2v2 / 3v3 Arena lobbies.

## 2026-12-06 — The heartbeat is always on (Leonardo)
The player build sends `POST /v1/presence` with no switch to turn it off (the `telemetry` switch of CLOUD §9 is dropped for the
heartbeat); an opt-out comes only if we build one later. Developer builds and `nro` send only to `NRPVP_API_URL`. Still needed before
it ships: the launcher's short notice and the privacy page (CLOUD §3 rule 4), because the heartbeat carries the Steam ID. Match
summaries (CLOUD-3) are not covered by this decision.
- **BR death: respawn on the hawk until the Day 2 closing** (Leonardo, 2026-12-08, C# rewrite; replaces "Downed always, in Solo too" of 2026-10-24 for the defeat rule): in Solo, Duo and Trio a dead player comes back through the game's own respawn, on the hawk, with only the character's default items. Vanilla penalties stay (one level and the runes lost); in addition the mod drops the player's items on the ground. The only death that loses the match is one after the Day 2 circle closes to its vanilla size (before the mod's own "close the whole map" step). The moment is the final circle, 20:24 on the Day 2 clock (Leonardo, 2026-12-08; MEMORY_MAP §16); the Rust code used 12:30, the first closing. Rust reference: `features/br_match/respawn_far.rs` (hawk), `game/defeatdrop.rs` (drop), `features/br_match/defeat.rs` + `TIDE_FROM` (Day 2 gate).

## 2026-12-09 — The Arena moves to the Raider's Tourney arena (Leonardo)
The Arena (1v1 / 2v2 / 3v3 and Free-for-All) warps into `m13_20_00_00`, the arena of the Raider's remembrance, instead of Heolstor's
`m18` (decided 2026-11-08). Why: it is built for a duel (~35 m between the two start points), where m18 is ~300 m across.
Findings and the patch: MEMORY_MAP §31. The m18 and common_func patches (Heolstor disabled, his fight start ENDed) are commented out as legacy: m18 is vanilla again.

## 2026-12-09 — Arena card keeps the working start; new starts go on the Experimental Arena card (Leonardo; Experimental Arena removed 2026-12-10, below)
The Arena card starts as in commit `e19afb3`: the game's own expedition departure (character select included), then the mod
warps the party to the arena after the expedition loads. That start worked on two local instances and on real Steam, and the
game keeps the multiplayer session through it. Samuel's departure with the character choice and the departure movie skipped
(`ArenaDepartureService`, commit `400ad0e`) moves to the second card, renamed from "Legacy Arena" to "Experimental Arena", with
its own queue. The direct warp from the Roundtable (commits `6112b5c` to `e390407`) is off both cards: on two local instances
(2026-12-09 21:24) the session dropped during the Tourney map load and did not come back. Why: keep what works working and put
new or investigation work on a separate path, so it never blocks the main one.
## 2026-12-10 — Battle Royale: deathmatch deaths, rival respawn level, relics (Leonardo)

- In the deathmatch **any** death is a defeat (a rival, the tide, a mob or a fall), for now; changed if players complain.
- A player killed by a rival respawns with the Nightfarer's default equipment at +0 and **keeps their level**.
- Relics stay vanilla in Battle Royale.
- Reviving a downed ally is not a respawn: no hawk.
- Kill runes go only to the player who landed the killing blow (last hit), not to everyone who hit the enemy. When no
  game saw the killing blow (bleed, poison, some projectiles), the player who hit last on their own game is paid: losing
  those runes is worse than a rare double payment (to polish later).
- A respawned player takes no damage from standing up until they are on the hawk (InvincibleFlag).
- Commence on the Battle Royale card searches through the same Steam queue as the Arena (its own queue, 2 players until 2026-12-24) and
  departs on the Battle Royale card; "Invite Members" with a party still takes the game's own party path.
- (Replaced on 2026-12-12, see "Respawn at the game's own point".) Respawn far is back (it was dropped with RW-7 earlier today): while no circle is closing, a respawn under 300 m from
  another player starts the hawk above the recorded ground place farthest from every other player, as the Rust build did.
- The Arena trace diagnostics (`arena-trace.enabled`) stay off: its breakpoints took the slots the revive block needs, and
  making the Battle Royale work comes first (Leonardo: remove the experimental Arena work if it is in the way).

## 2026-12-10 — Battle Royale: respawns until the deathmatch, easier enemies (Leonardo)
Replaces "rival or tide = out for good" (RW-1), "respawn far" (RW-7), "runes discarded" (2026-11-01), "the final circle closes to a
point" (2026-11-07) and "enemy strength follows the team size" (RW-10). Rules in `re/PROJECT_SCOPE.md` (Battle Royale §1, §3, §5, §6):
- Before the deathmatch every death respawns on a hawk; a death by another player also drops the victim's items and gives them the
  default loadout with no upgrades; runes are vanilla (left where the player died).
- The deathmatch starts when Night 2's circle reaches its vanilla final size (toast "Deathmatch started, you are on your own now.");
  from then on a death is a defeat. 5 minutes later the circle closes over the whole map (toast "No mercy, good luck").
- Enemies use the vanilla Solo strength for everyone, made easier still (less HP).
- A 3-player start, a most-kills tiebreak and SOLO-REVIVE are future investigations.

## 2026-12-10 — Experimental Arena card and arena transfer diagnostics removed (Leonardo)
The Experimental Arena card (row 6, its own queue, `ArenaDepartureService`: character select expired and the departure movie
skipped) and the arena transfer memory dumps (`ArenaTransferDiagnostics`, console `arena_memory_dump`, already disabled) are gone.
Why: the fast departure lost the client's session on two instances; the Arena card's full departure
works. What they found is kept in `re/MEMORY_MAP.md` §12 ("Departure screens, skippable") and §25 (protocol 5 / 7 / 8, map re-entry).
Card row 6 is hidden again like every other vanilla row.

## 2026-12-12 — Respawn at the game's own point; no rescue at sea (Leonardo)
Replaces "Respawn far is back" (2026-12-10).
- A respawn starts above the game's own point, near the player's runes, however close the rival is. The hawk and its height are
  enough to pick a better place; going back to the rival is the player's choice.
- The mod must never carry a respawned player off the island. A player who steers off it dies: no rescue, no fence.
- With a circle up the hawk faces the point the circle closes to, not the island's middle (nor the centre of the moment, which
  moves there while it closes). When it closes to under 300 m, or there is no land past that point, it drops the player so that
  they land there, at the earliest 1 s after the screen is back. A player who respawns already inside that last circle is let go
  as soon as the screen is back, with the game's "Disembark" (ALT, a plain fall) instead of the "Descend" glide (Leonardo). The
  player can still steer or drop anywhere. Why: the game only picks a respawn point inside the circle; in a simulation on the island's grid a ride towards the
  island's middle ended outside for 10 % (radius 528 m) to 100 % (120 m) of the players who do not steer.
- The screen is black from the start of the respawn until the hawk carries the player: they never see the respawn, only their
  flight, to choose where to drop. No exception for places where the game holds the player for long: the mod cuts the game's two
  respawn waits (MEMORY_MAP §17) instead. With no hawk the player stays on the ground, invincible for 3 s.

## 2026-12-13 — End goal: player-made servers and mods; now: functional, high quality (Leonardo)
- The final goal is the feeling of the Source engine: players create their own servers and install more mods.
- For now the mod only has to be functional, with high quality. The proof-of-concept / MVP phase is over.
- For our own screens his preference is the game's own UI parts, over an overlay. What we know about them: `re/GFX_UI.md` §10. ImGui
  stays the fallback (2026-12-01).

## 2026-12-14 — Custom matches: rules of the room (Leonardo)
- Opened from a new "Custom Matches" row at the Roundtable table, under Armory. Public rooms (in the list, anyone enters) and private
  rooms (not in the list, by invite only). No password and no room code; replaces the code of the Rust launcher.
- Invites go through Steam's own window, not a friends list of ours. A friend without the mod open has to open it themselves.
- The room stays open after a match. The owner leaving closes it. Arena 1v1 first; the other modes come later in the same room.
- The room is our own Steam lobby; the game's lobby exists only during a match (approved the same day). Full rules and design: CUSTOM_MATCHES.md.
- After the first two-player test, same day: no Ready in the room; after Start the first row of the table is Ready. The owner can force the start
  (10 s countdown) or cancel it. The normal queue stays with no Ready.
- **The owner of a custom match decides mode and size, nothing is fixed by the mode** (Arena 1x3 is valid). Recommended sizes are only where a
  room starts; minimum and maximum belong to the normal queue.
- Same day: a room takes 2 to 6 players in Arena, Battle Royale Solo, Duo and Trio; the owner changes mode, teams and size with the room open.
  The rules between teammates come with it: no damage, revives, last team standing; in the Arena a beaten player watches a teammate (as decided 2026-11-24).
- After the three-player test, same day: Force start loads at once (no 10 s countdown), and any number of matches run in one room without anybody
  leaving it. A player whose game closed, or who quit to the main menu, is out of the room.
- Same day, after "Team disbanded" showed between matches: the game's party stays from one match of a room to the next, instead of being made
  again for each match (Leonardo: "clearly the cleanest solution").
- 2026-12-14 (Leonardo, confirmed after the test): a room and the queue never mix. In a room the table has no Commence; to search, leave the room.
  The room is not turned into a queue party: once Duo/Trio exists, "search together from the room" can be its own feature.
- Same day (Leonardo): in a room the table's first row is "Open room", in place of Commence; out of a room the game's order stays, with Custom
  Matches under Armory.
- 2026-12-15 (Leonardo): the multi-instance setup becomes an official developer tool, **Nightclash Lab** (`nclab`, C# console,
  `Source/Nightclash.Lab`, owner doc LAB.md), so Samuel can test the same way. Its Steam emulator (gbe_fork `steamclient64.dll`,
  release-2025_11_27, LGPL-3.0, unmodified) is **committed** in `Source/Nightclash.Lab/gbe_fork/` ("it will not change"; plug and play), replacing
  the 2026-10-26 rule "emulator binaries are never committed" (orchestrator/MULTI-INSTANCE.md §3.2). Never in the player zip. The
  license text in that folder is Leonardo's to add later.
- 2026-12-16 (Leonardo): **the K/D scoreboard lives in the pause menu's Status page** (`02_070_status`, opened with Esc / pad Start),
  in place of its player card: one row per participant (portrait, name, kills, deaths, "You" / "Eliminated" / "Left the match"),
  own row framed, eliminated rows dimmed; no new tab and no new button (no free pad button; Start also opens while defeated). The
  same page stops showing rivals' level and equipment. Approved mockup: `re/mockups/scoreboard-status.html`. Replaces the 2026-11-07
  choice of the blinking centre message on menu open (SCOREBOARD §10).
- 2026-12-16 (Leonardo): **our API is a plug-in layer, never a need.** If the server is down or the project is dropped, everyone
  still plays the same: the mod only writes to it, from its own thread, with a timeout and a growing wait after failures; nothing in
  the game or the launcher waits for it or reads from it. CLOUD.md §3 rule 0. The heartbeat now counts players per state (menu,
  searching, in a room, in a match), mode and team size (CLOUD.md §9).

## 2026-12-20 — Arena rounds end with a real death (Leonardo)
- A round no longer stops a player at 1 HP: a player who goes down or dies is out of the round. Nobody revives in the Arena, a teammate
  neither: a down ends at once (the mod runs the bleed-out out). The dead player comes back through the game's own respawn, then goes to
  their spawn with the next round. The overtime drains to 0 HP. Why: `killed` means the same in the Battle Royale and the Arena
  (one `combat_events` table, CLOUD.md), and other round-based games end a round with a death.
- Same day, after the first test with Samuel (the dead player came back about 9 s after the winner, whose round had already started):
  nobody dies in the Arena. A down is held (the bleed-out stands still) and the player's own game stands them up 2 s later, as a revive
  would; they stay out of the round. Only a stand-up that fails lets the down run out and the game's respawn bring them back.
- Same day, after the second test: nobody may see another player stand up or heal. Between rounds every game keeps its screen black
  until every player is up and healed on their spawn. A player who goes down while a teammate fights on watches from the down (the
  downed body goes to the bench, hidden); if that body cannot be moved, they stand up first, as before (Leonardo: "the safe path").

## 2026-12-21 — The Arena loadout is the saved slot put on last, not what the player wears (Leonardo)
- An Arena match gives the saved loadout the player put on last at the Roundtable (Load, or a save of the current weapons), read from
  loadouts.json. What the player wears no longer counts: weapons taken at the Sparring Grounds and never saved in a slot stay behind,
  and changing the weapons after a load keeps that slot. With no slot put on since the game started, the player keeps the starting
  weapons and is told so. Why: the old rule guessed which captured weapons were the Nightfarer's starting ones, and guessed wrong when
  the game opened with a loadout still on (2026-12-20 with Samuel: the expedition start's starting weapons replaced slot 4). Leonardo
  expects a player to pick their loadout before the match; a later step can put that choice on its own screen (pick the character,
  then the loadout).
- Same day: Commence on the Arena or Free-for-All card asks for the loadout first (Leonardo). With saved loadouts the search waits;
  once the expedition menu is closed a list shows every saved loadout and "Starting weapons", and the pick starts the search
  (backing out starts none). While searching, a Load at the Roundtable changes the choice. Once a match is found the loadout is
  locked until it ends. The Battle Royale card, custom rooms and party members who follow their host are not asked (rooms: not
  decided yet).
- Same day: custom rooms (Arena and Free-for-All) choose the loadout on a row of its own at the table, "Arena loadout: <choice>",
  not at Ready (Leonardo, after Claude proposed asking at Ready): Ready stays one press and the choice can change at any time. The row
  shows the current choice; a toast says which loadout a match uses when it starts.
- 2026-12-21: server and web app settings come from user secrets (local) and env vars (Dokploy), not `appsettings*.json` (Leonardo;
  rule: CODE_GUIDELINES 23). Uploads use the volume model of his other API (CLOUD §2, "Log files").
- 2026-12-21: the table `logs` becomes `log_files` (id, file name, path, size, created, uploaded), with no player or match id
  (Leonardo): a log is the player's whole game session, not one match. The file name starts with the Steam ID.
  Since 2026-12-27 it has a `player_id` (Leonardo), before more people play; still no match id.
- 2026-12-21: the launcher asks our API which versions exist (Leonardo; details: CLOUD §2 "Releases", §4). Stable zips stay on GitHub,
  which is also the fallback when the API is down; beta zips are kept on our server, for players with `has_beta_access`. Replaces the
  R2 bucket idea of 2026-11-08.
- 2026-12-21: the launcher signs in with Steam through the browser and a localhost address, checked by our server (CLOUD §6). Needed only for
  what a player gains from (the beta); the mod's own calls still send an unproven Steam ID.
- 2026-12-22: version numbers follow VERSION.md, the C# mod starts at `0.5.0-beta.1` (Leonardo). Every release is a row of `releases`
  with its patch notes as plain text, one note per line; only the 3 newest betas keep their zip, older rows stay as history.
- 2026-12-24: in a Battle Royale the last death always wins (Leonardo), also when the tide takes the last players a moment apart. The
  victim's game sends when they died on Steam's clock (MessageBus topic 8), and every game compares the same times. Replaces "most
  kills wins, then most HP" for simultaneous deaths (2026-11-07): kills count only at the very same millisecond, then a draw by lot
  (Leonardo; the match id picks, so every game draws the same team). Why:
  each game decided from what it saw, so two deaths close together gave two answers (testing-log 2026-12-23, run 2).
- 2026-12-24: the Battle Royale queue always waits for 6 players in Solo, Duo and Trio, with no start with fewer after a time (Leonardo):
  who wants a smaller match opens a custom room. The Arena keeps 2 teams (2 / 4 / 6), Free-for-All 3 to 6.
- 2026-12-24: every Arena round, the first too, starts together (Leonardo): each game tells the others when its player is ready (on the
  spawn, loadout given, full HP; MessageBus topic 9), then everyone sees the arena frozen for a 3, 2, 1 and "Fight!" lets them go. The
  wait gives up after 15 s, 30 s in the first round. Hits count from "Fight!", no longer 1.5 s into the round. Why: a game judged the
  others by their HP, and a player the game respawned has full HP before they are back on their spawn, so in 6 of 15 round changes
  the winner started 1.3 to 2.6 s earlier (logs 2026-12-23 and 24).
- 2026-12-25: finishing a downed player does nothing in the Arena (Leonardo): the hits land, but the down is held until the screen is black
  and the player's own game stands them up. In a Battle Royale each hit still takes 3 s off the bleed-out. Why: a finished player died and
  came back through the game's respawn, and in the 3 rounds of the run of 2026-12-25 that made the wait longer. With it the black screen
  comes 3 s after the round, not 5: as long as the "RIVAL FELLED" banner (3 s) and "YOU DIED" (2.8 s) last.
- 2026-12-25: the round countdown is in the middle of the screen, "ROUND 2" over a big 3, 2, 1, then "FIGHT!" (Leonardo, picked from three
  mockups; the others: an emblem as in "DAY 1", a dark strip as in "YOU DIED"). How it is made: re/GFX_UI.md §12.
- 2026-12-25: between two Arena rounds the score fills the screen, "Leo   1 - 0   Sam", for the 3.9 s a downed player needs to stand up, and the
  countdown says "MATCH POINT" when one side can win the match with the round, "FINAL ROUND" when both can (Leonardo). Teams are "YOUR TEAM"
  and "RIVALS"; a Free-for-All names the best rival. With 2 rounds to win, "ROUND 2" is therefore never shown.
  A rematch at the end of a match waits: Leonardo has his own plan for it.
- 2026-12-25: in the Arena a player who goes down has lost the round at once, whatever HP they fell with, and the mod never takes a player's HP
  there (Leonardo). Why: a player fell with 681 of 840 HP, the round went on for 15 s, and when they got up the revive guard killed them. The
  downed player still stands up instead of dying and respawning, but 0.5 s after the score comes, so nobody sees it. A real death took the same
  12.5 s from the fall to "FIGHT!" (one case), but goes through the game's loading. "DAY 1" is off in the Arena: it came over the countdown.
- 2026-12-25: every banner of an Arena round has a sound, all from the game's own menu sounds (Leonardo asked for sounds everywhere; the picks are
  Claude's, from measurements; he approved them in the game). Which and why: `ArenaCountdown`, `ArenaScoreScreen`, re/GFX_UI.md §12.
- 2026-12-25: `CompanionRepository` holds what is the same for every character that belongs to a player (the Executor's beast, the Revenant's
  family). A repository per Nightfarer (`RevenantRepository`, `ExecutorRepository`, `DuchessRepository`) is created with the first thing only
  that Nightfarer has, not before (Leonardo). He plans such changes soon, e.g. the damage of the Revenant's family and how Duchess's
  invisibility works. Rules for every player stay in the modules of the mode.
- 2026-12-25: at every Arena round change the Revenant's family is sent away, whoever won, and comes back to full HP (Leonardo): she starts each
  round without it and summons it again.
- 2026-12-26: one Loadouts menu at the Roundtable table makes, edits and selects, always the second row, and the first row is always the main
  thing to do (Open room in a room). It replaces the separate "Arena loadout" row of 2026-12-21 (Samuel: choosing and editing were in two
  places; Leonardo agreed). The room screen has a Loadout row too. In a room the choice locks when the match departs, not at Start match.
  The choice is not kept when the game closes (Leonardo). Layout: CUSTOM_MATCHES §3a, §3d.
- 2026-12-26: a rival's map marker makes no sound and shows no toast, item markers included; a teammate's marker is vanilla, its toast too
  (Leonardo). It replaces "a teammate's toast goes too" of 2026-11-02. How: re/TOAST_KILLFEED.md §1.
- 2026-12-26: the match clock is a text of our own on the combat screen (Leonardo, from a mockup). Arena: in the middle at the top (not at
  the compass's height: the Arena has no compass), "Round 2 · 1 – 0" and the time left, red in the overtime with the overtime's time left.
  Battle Royale: under the runes, "Day 2" and the match time; in the deathmatch, red, "Circle closes in" with the time left. The Arena's
  rune counter shows runes again. It replaces the rune counter as the clock (2026-11-17). Fields: `UI/GameChanges/match-clock.json`.
  The game's save icon showed right over the corner clock: it moves down, under the clock (`UI/GameChanges/save-icon.json`), in every mode.
  The letters have a black halo, the effect the game puts on the names over the heads: over a bright scene the plain text was hard to read.
- 2026-12-27: a match ends with a scoreboard at the Roundtable that stays until Continue (Leonardo, from a mockup of 2026-12-26). It replaces the Rust build's
  paged dialog. The list is sorted by place, not by kills; the Arena shows the rounds in the title and no places. Details: SCOREBOARD §11.
- 2026-12-27: the scoreboard takes the place of the game's Result screen in our matches; a normal expedition keeps it (Leonardo). The map with everyone's
  route is no longer shown after a match. The scoreboard at the Roundtable stays as the fallback.
- 2026-12-27: the scoreboard takes the whole screen and uses the game's own menu textures and painted portraits, not plain colors (Leonardo, from a mockup). SCOREBOARD §11.
- 2026-12-27: a drag-and-drop UI editor of our own (Leonardo): a local web page in JavaScript, with JSON files in the repo as the source. `Nightclash.Gfx`
  turns them into the game's files with Smithbox 3.0's library. The HUD comes before the timeline, and all layouts in C# become JSON at once. UI_EDITOR.md.
- 2026-12-27: the editor's stage is plain HTML, without the Konva library of the first plan (Claude): it had nothing left to do. UI_EDITOR §6.
- 2026-12-27: the deathmatch starts with a sound like the one of the night boss (Leonardo). The pick is Claude's, he tested it in the game: the one the game
  plays when the night arrives at the boss's arena. Which and why: re/GFX_UI.md §12.
- 2026-12-27: between two rounds of a Free-for-All the score names who won the round and lists every player with their rounds, the same on every
  screen (Leonardo, from a sketch). "You - best rival" did not change when a second rival drew level. 1x1, 2x2 and 3x3 keep the score of two sides.
- 2026-12-27: how the code deals with one Nightfarer (Leonardo). Fixed values of the game are data: `Nightclash.Tools/Params/Nightfarers/<Hero>Params.cs`.
  What depends on the match is a rule: `Nightclash.Mod/Modules/Nightfarers/<Hero>Module.cs`. What any player can have (an active effect, being
  a lock-on target) goes in `PlayerRepository`, not in a repository of its own (Leonardo). A `<Hero>Repository` still comes only with the first
  memory that only that Nightfarer has (2026-12-25). No general `NightfarerRepository`: it would repeat `PlayerRepository`. ARCHITECTURE §9.
- 2026-12-27: the Duchess's clock keeps its vanilla numbers, 3 s remembered (Leonardo: it is already strong). It only has to work on rivals.
  A first try of the same day with 6 s was taken back. MEMORY_MAP §40.
- 2026-12-27: the Duchess's ultimate hides her and her allies completely from the rivals, who also cannot lock on to them. She and her allies keep
  the normal look (Leonardo). The trail of light points stays for now (Leonardo, after the test). MEMORY_MAP §41.
- 2026-12-27: the mods tell each other "I am here" during a map load too, and a host only ends a match when it neither sees nor hears the others
  (Leonardo chose this over only a longer wait). Silence of 10 s = gone; heard but never seen = 60 s. Replaces the flat 5 s, and the 30 s of the
  first round for a player who is still loading. MATCHMAKING §5.
- 2026-12-27: **bots in the C# mod, first version** (Leonardo approved the scope). "Fill with bots" in a custom room, which may then start with one
  player; Battle Royale Solo / Duo / Trio, Arena up to 3v3 and Free-for-All, with bots as teammates too; names "Bot 1" to "Bot 5". First a
  technical test, then Arena and Free-for-All, then Battle Royale. Friends + bots is the second phase. Not in it: the public queue, the hawk,
  bots that pick up loot or drop it, server stats. Replaces the "Bots: On" setting of the older build. BOTS §3.
- 2026-12-28: **no separate technical test of the bots** (Leonardo): he cannot start a normal expedition card, and prefers the real option in the
  custom room. The console command `bot_test` is gone; Arena, Free-for-All and Battle Royale with bots are built at once.
