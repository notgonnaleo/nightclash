# 2026-12-06: bug report "another player became my ally in a solo Battle Royale" (hotfix)

Source: a player's report on Discord and his session log (release 0.4.x player build, game 1.3.3.0, Seamless Co-op 1.1.3). Player
names and Steam IDs are left out of this public repository. Only the reporter's log exists; the other two players' logs do not.

## What the player saw

Solo Battle Royale, 3 players (the fill wait of 90 s started it with 3 of 6, `mm_min_players = 2`). One rival showed as an ally: he
could damage the reporter, the reporter could not damage him. The other rival behaved normally.

## What the log shows `[VERIFIED: reporter's log nrpvp_2026-12-06_20-31-25]`

- 21:22:44: rival C mapped to his own team and written `team_type 2 -> 29` (correct).
- 21:25:10: C is no longer in the Seamless Co-op lobby's member list (`sc_members` 3 -> 2) but is still in the match: the heartbeat
  keeps `players=3` and our net channel keeps him as a peer (it also reads the game's expedition lobby). The mod logs
  `teams (roster map 2/3, others neutral)` and `T-026: roster change: restored PlayerIns ... 29 -> 2`: C becomes an ally (team 2)
  on the reporter's game for the rest of the match.
- 21:39:43: rival B, downed and back at the Roundtable, republishes the Roundtable session id (the same as the host's); the
  duplicate wiped the whole roster map, then B left the lobby and C was restored to 2 again.

## Root cause

- `mm_team` (`mm/machine.rs`, `team_tick`) rebuilt the session id -> team map every tick from the members of the Seamless Co-op
  lobby right now, so a member who dropped out of that list (or published a clashing id) vanished from the map.
- `build_view` treats an unmapped player as neutral (meant for the 1-4 s while ids are republished at load), and `plan_pvpve`
  restored every written player who was no longer a rival, neutral included: 29 -> 2.
- One-way damage: the game decides a hit on the attacker's side. On the reporter's game C was team 2 (no damage); C's own mod most
  likely still had the old map (he had left the lobby, so it was never rebuilt) and saw the reporter as a rival `[HYPOTHESIS]`.
- Why C dropped out of the Seamless Co-op lobby's member list without leaving the match: UNKNOWN (only the reporter's log).

## Fix (branch `hotfix/rival-turns-ally`)

1. `merge_team_claims`: a member's (session id, team) entry lasts the whole match. A member gone from the lobby keeps it; a
   session id claimed by two members is refused and both keep their earlier entries; a unique claim of an id moves it to its new
   owner. Cleared when the match ends.
2. `plan_pvpve`: a written rival is restored only when the rosters call him an ally (or LOCAL), never when his relation is unknown.

Unit tests: `team_claims_last_the_match_through_lobby_drops_and_roundtable_clashes` (the log's timeline),
`a_written_rival_who_becomes_neutral_keeps_his_team`, and the updated
`the_worker_maps_session_ids_to_roster_teams_from_the_sc_lobby_members`. `cargo test -p nrpvp --lib`: 743 passed; clippy clean
(dev and player build).

Not shown on one PC: a real member dropping out of the Seamless Co-op lobby mid-match. Next Friend Session (TESTING §6) with 3
players: watch for `(kept: no unique id from this member in the Seamless Co-op lobby now)` in the log and no `roster change:
restored` line for a rival.
