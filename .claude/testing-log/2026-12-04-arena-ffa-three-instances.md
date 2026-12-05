# 2026-12-04: Arena Free-for-All on three instances (ARENA-FFA), and a Battle Royale A/B

Build: branch `arena-ffa` f9942cd, dev DLL; game data with NightBossMenuParam row 19 (`build-gamedata.ps1`, esdtool on .NET 8 via
`DOTNET_ROLL_FORWARD=Major`). Game 1.03.3 (exe 1.3.3.0), Seamless Co-op 1.1.3, me3 0.11.0. One PC, 32 GB, three emulated instances
(`nro launch --emulated 1..3 --world`, config as `scenarios/mi-arena-ffa.toml`, `private_code = "ffa-test"`), `four-instances.ps1
-Prepare` (WINDOW 960x540, LOW). Leonardo by hand on instances 1 and 2; Claude's console on instance 3 and in the later tries.

## What worked `[VERIFIED: logs runs/1796399757-session, 1796399824-session, 1796399890-session]`

- The Free-for-All card's Commence queued `mode=ffa kind=ffa` on instances 1 and 2 (Leonardo by hand; whether the card shows third was
  not written down). Two players: `Queue: ffa 2/6 searching`, no start.
- The third (`mm_queue_ffa`, instance 3 stood in the Sparring Grounds with its tutorial panel open): `starting with 3 of 6 players: the
  fill wait of 15 s is over and the minimum is 3`, `MATCH READY ... kind=ffa ... mode=ffa`, roster teams 0 / 1 / 2 by id, `team size
  override ... = 1 (ffa mode)`, all three in the Seamless Co-op lobby, `ALL PRESENT 3/3`.

## What failed: the game's own session never starts the expedition

Every try (16:04, 16:10 by hand `expedition_start`, 16:23 after a reboot): the host's ready makes the game's lobby, both clients are in
the session within 1-3 s (`session: role ... -> client (6), 3 player(s)`), then 45-60 s later all three leave together (`role ... ->
other (7)` then `none (0)`) and every screen shows "Failed to enter multiplayer session. Unable to join matched players. Returning to
Roundtable Hold." The first try also lost the auto-ready: the worlds reloaded at 16:05:23, after the third and last try at 16:04:20.

**A/B, Battle Royale solo with three instances** (`mm_queue_solo`, `mm_match_players = 3`, same code, runs 16:36-16:38): the same
timeline and the same failure (ready 16:37:07, three in the session by 16:37:12, all out at 16:37:53). So the failure is **not in the
FFA or Arena code**: three emulated instances on this PC do not get through the game's session start today. Free RAM was 0.2 GB with
three games loaded (each ~10.7 GB private); cause UNKNOWN (memory pressure, or a regression for 3+ players; `mi-host-kill` reached a
3-instance expedition on an older build).

Not shown: anything after the expedition start (arena warp, the 15 m circle, rounds, spectate, verdicts, the summary).

## Is it the code? Three instances on the last build known to work (16:55-16:59)

The DLL of commit a944b17 (branch `arena-duo-trio`, the build on which **four** instances passed `mi-arena-duo` on 2026-11-24/25),
built fresh into `nr-old-dist`, launched with `--mod-dist` (no ultrawide line in its logs = the old DLL), same settings, Battle Royale
solo with `mm_match_players = 3`: **the same failure**. Ready 16:57:43, both clients in the session by 16:57:52, clients out at
16:58:47, host at 16:58:53. Instance 1's screen just before: the Nightfarer selection ("Gather in 11", Ready), **5 FPS**, CPU 100 %,
RAM 31.4 of 32 GB in use; the three games were the only real CPU users (8 cores / 16 threads).
**Verdict: not a regression in the mod.** Code from before every change since the four-instance run fails the same way on this PC
today. Cause: this PC's state, most likely memory and CPU load (the host at 5 FPS while the game's peers connect). Not ruled out: the
game-data package (both builds ran today's `dist\gamedata`) and a Windows or network change since 2026-11-25.