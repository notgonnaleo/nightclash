# Custom matches: the room (design)

Status: **design approved (Leonardo, 2026-12-14). Stages 1 and 2 built the same day, console only; not run in the game yet** (test: §10). Owns: rules, screens, lobby data, failure cases and
build order of custom matches. The queue stays in [MATCHMAKING.md](MATCHMAKING.md), the menu parts in [re/GFX_UI.md](re/GFX_UI.md) §11.

Goal: set up a closed match with friends, or enter an open room, without leaving the game and without a code.

## 1. Rules (approved by Leonardo, 2026-12-14)

- **Public room:** shown in the list, anyone enters. It leaves the list when it is full or when the match starts.
- **Private room:** never in the list, entered only by invite. No password, no code.
- Anyone in the room can invite, through Steam's own invite window.
- Each player picks their own team; the owner can move anyone.
- Only the owner starts, with everyone else ready. Uneven teams only give a warning.
- Only the owner removes a player. The owner leaving closes the room, and everyone is told.
- At most 6 players (Seamless Co-op's limit). After a match everybody returns to the Roundtable **with the room still open**.
- First version: Arena 1v1. Later, in the same room: Battle Royale, 2v2, 3v3, Free-for-All.
- Out: password, in-game friends list, chat, handing the room to another owner, a server of ours.

Follows from the rules (agent, for review):

- The room takes as many players as its mode: 2 for Arena 1v1. So "uneven teams" cannot happen in the first version; it needs one
  player on each side.
- The owner pressing Start is the owner's ready.
- A removed player cannot come back to that room.
- A player is in one room at a time, and cannot be in a room and in the queue at once.
- The room is named after its owner ("Leonardo's room"). A name typed by the owner is not in the first version (the typing box exists).

## 2. The main choice: the room is our own Steam lobby

Two lobbies, as the queue has today:

| | Room lobby | Match lobby |
|---|---|---|
| Made by | Our mod | The game, adopted by Seamless Co-op |
| Lives | From Create until the owner leaves | One match: made at Start, left back at the Roundtable |
| Holds | Teams, ready, mode, who is in | The game's own session |

Why not keep everybody in the game's lobby, as first proposed:

- **It does not survive a match.** Back at the Roundtable the session role is None on both games
  `[VERIFIED: C# logs e8048ece, be8f8ff3]`, and the guest's game may be out of the lobby already (MEMORY_MAP §25, MM-REQ lab
  2026-11-13). A new match lobby per match works: the queue already plays matches back to back this way `[VERIFIED: e8048ece, 13:41-13:45, two instances]`.
- **No known way for a guest to leave it.** The game's leave function acts on a lobby object that reads "not held" on the guest
  `[VERIFIED: "game lobby not held, session role Client" in every guest log]`. Leaving and removing a player would need new research.
- The room no longer depends on Seamless Co-op, which we will replace (NETWORKING.md).

This keeps the rule "a match is never joined through a lobby our mod made": only the room is ours, the match is the game's.

**What the player notices:** while the room waits, players do not see each other at the Roundtable, only in the room screen. They meet
there when the owner starts, then the match loads. In the queue, from "match found" to the expedition took 31-98 s, usually about 47 s
`[VERIFIED: 56 starts in the C# logs]`; a room start should take the same `[HYPOTHESIS]`.

### 2a. Public, private, invites

- **Both kinds use Steam's Invisible lobby type**, as the queue does. Steam allows one regular lobby plus up to two invisible ones
  per user `[SOURCE: partner.steamgames.com/doc/api/ISteamMatchmaking, ELobbyType]`, and the match lobby is the regular one. So Steam's own
  Private type is not used for the room: it would compete with the match lobby.
- **Public:** tagged `access=public`; the room list searches for that tag.
- **Private:** tagged `access=private`, so our list never asks for it. Each player who invites
  gets a random **invite key** of their own, kept in their member data (only people inside the lobby can read it, a search cannot). The key
  travels inside the invite, and the owner's mod turns away whoever comes without a key somebody in the room gave out. So the invites
  stay good when the room changes between public and private, or when the one who invited has left.
  Limit: this stops every player using our mod; it does not stop someone who writes their own Steam program.
- **Invite:** `ActivateGameOverlayInviteDialogConnectString` opens Steam's invite window with our text (`nightclash_room=<lobby>,<key>`)
  instead of a lobby. The game's own `steam_api64.dll` exports it `[VERIFIED: export list]`. On accept, the friend's running game gets
  `GameRichPresenceJoinRequested_t` with that text `[SOURCE: ISteamFriends]`; our mod reads it and enters the room.
  Why not a lobby invite: the game would try to enter our lobby itself and leave it in 0.1 s `[VERIFIED: FS-MM2]`.
  UNKNOWN until the friend test: that the callback reaches our mod, and that the game ignores it.
  If it fails: a normal lobby invite, with our mod entering right after the game gives up.
- A friend whose game is closed gets the game started by Steam, without the mod. Opening the mod is their responsibility (Leonardo).

## 3. Screens

All on the game's own parts (GFX_UI §11): a row list on the left, our boxes on the right. Closing a screen never leaves the room; the
player walks around and reopens it at the table.

### 3a. Roundtable table menu

One more row under Armory: **Custom Matches**. In a room it opens the room screen at once; otherwise 3b.

### 3b. Custom Matches

| Row | Does |
|---|---|
| Create public room | Makes the room, opens 3d |
| Create private room | Same, private |
| Browse rooms | Opens 3c |

### 3c. Room list

One row per room: `Leonardo's room   Arena 1v1   1/2`. Up to 18 rooms, refreshed every 5 s while open. Choosing a row enters it.
Only rooms of the same mod version that are waiting and have a free place. Empty: "No open rooms. Create one." First row: Refresh.

### 3d. Room

Right side: Team A and Team B with their players (owner marked, "Ready" / "Not ready"), and one line under them saying what is missing
("Waiting for a rival", "Waiting for Samuel to be ready", "Everyone is ready", "Starting the match...").

| Row | Who | Does |
|---|---|---|
| Start match | Owner | Starts; while something is missing it only says what (our rows cannot be greyed yet) |
| Ready / Not ready | Guests | Toggles |
| Change team | All | Goes to the other team if it has a place. The owner swaps places with a player there when it is full (in 1v1, always) |
| Invite friends | All | Steam's invite window |
| Mode | Owner | Next mode. The row appears with the second mode; until then the line under the teams says "Arena 1v1" |
| Room: Public / Private | Owner | Switches; everyone inside stays |
| Players | Owner | Pick a player, then: Move to the other team / Remove from the room |
| Leave room / Close room | Guest / owner | Asks to confirm for the owner when somebody else is inside |

Names are the players' Steam names, with the characters the game cannot show cleaned. Hero portraits are drawn in the layout but need
the player's hero number, whose place in memory is UNKNOWN in the C# mod: the first version goes without them if it is not cheap to find.

Toasts, so the player can stay out of the screen: joined, left, removed, everyone ready (owner only), match starting, room closed.

## 4. What is stored in the room lobby

Steam lets **only the owner** write lobby data, and each member write only their own member data.

| Lobby key (owner writes) | Value |
|---|---|
| `nrpvp` | `room` (the queue uses `1`, so neither search finds the other) |
| `proto` | Room protocol version; changes whenever two mod versions cannot play together |
| `access` | `public` / `private` |
| `mode` | `arena1` |
| `host` | Owner's Steam id when the room was made |
| `name` | Owner's name, for the list (a search cannot read the members) |
| `state` | `waiting` / `starting` / `match` (stage 3 adds the last two). A room is closed when its Steam owner is no longer `host` |
| `round` | Number, +1 when the mode changes and when a match ends or fails to start |
| `teams` | `<id>,<id>;<id>` (team A; team B) |
| `removed` | Ids the owner took out: they cannot come back |
| `denied` | Ids inside without a valid invite (private room): their game leaves; a good invite lets them in later |
| `sc_lobby`, `arena_start`, `roster` | The queue's own keys, written only for a start, cleared after it |

| Member key (each player writes) | Value |
|---|---|
| `proto` | The player's room protocol version |
| `token` | The invite key they came with, empty when from the list |
| `invite` | The key they invite others with |
| `side` | The team they ask for, with the time so that each request is new |
| `ready` | The `round` number they are ready for |
| `arena_ready` | The queue's own key, at a start |

- **Teams:** a player asks, the owner's mod grants it if there is a place and writes `teams`. One writer, so two players can never take the
  last place. Screens always show `teams`, not the request.
- **Ready is a number, not yes / no:** it counts only while it equals `round`. Changing the mode or ending a match makes everybody not
  ready without anyone writing anything.
- Member limit = the mode's size (`SetLobbyMemberLimit`), so Steam itself refuses a third player.

## 5. From Create to the next match

1. **Create.** Refused with the reason when: not at the Roundtable, searching in the queue, in a room, in a Seamless Co-op party.
2. **Waiting.** The owner's mod keeps `teams` right as people come and go. New players go to the side with fewer people.
3. **Start.** Checks: everyone else ready, both teams have somebody, no more players than the mode takes. Then `state=starting`, the lobby
   closes to newcomers, and all mod screens close.
4. **Departure.** Exactly what the queue does after "match found" (MATCHMAKING.md): the owner's game makes the match lobby, guests open its join link, all meet
   at the Roundtable, each game marks itself ready, the expedition loads. `state=match`.
5. **Match.** The room lobby stays held in the background. `[HYPOTHESIS: nothing in the match touches it; today the queue lobby is left when
   the expedition loads]`
6. **Back at the Roundtable.** Every game leaves the match lobby, as today, and stays in the room. The owner's mod writes `round`+1 and
   `state=waiting`, opens the lobby again (and the list, if public), and the room screen can be opened.

In the first version the team picks the spawn: Team A takes spawn A, Team B spawn B (today the host is always A).

## 6. When something goes wrong

| Case | What happens |
|---|---|
| A guest leaves or their game closes, while waiting | Their place frees up, toast, the owner cannot start |
| Same, during the departure | The start is cancelled (the queue's 3 s rule), everyone leaves the match lobby, the room is back to waiting: "The match did not start" |
| Same, during the match | The match's own rules decide; the room goes on without them |
| The owner leaves, or their game crashes | Steam gives the lobby to another member; every mod sees owner ≠ `host` and leaves: "The owner left: the room is closed". In a match, the match goes on and this is said back at the Roundtable |
| The match does not start in time | The queue's limits (120 s to meet, 120 s to depart): back to waiting, nobody is ready, the owner can start again |
| The room filled up, started or closed before the player got in | "This room is full" / "already in a match" / "no longer exists", and the list refreshes |
| Different mod version | Not in the list. By invite: "This room uses a different Nightclash version" and the player is out |
| Invite accepted inside an expedition or at the title | Kept until the player is at the Roundtable, then used. Only the newest one is kept |
| Invite accepted while in another room | A guest changes rooms. An owner with people inside is told to close their room first |
| Invite accepted while searching in the queue | The search stops, the player enters the room |
| Entering a private room without the key | Out: "This room is private" |
| The removed player's mod does not leave | Never counted in `teams`, so the owner starts without them; their place stays taken (Steam has no kick) |
| Steam overlay off | "Turn on the Steam overlay to invite friends" |
| Commence on the Arena or Battle Royale card while in a room | The notice says "You are in a custom room. Leave it to search." |
| A player in a room starts any other expedition | They leave the room after 5 s outside the Roundtable |
| Steam is down or the lobby cannot be made | "Could not create the room", nothing else changes |

## 7. Code

```
GameApi/                          nothing new (leaving and making the match lobby, ready: all there)
Mod/Services/SteamService.cs      + invite window, the join-request listener, member names
Mod/Services/RoomCommands.cs      the console commands
Mod/Models/CustomRoom.cs          the room as one photo per tick: players, teams, ready, mode. No Steam in it
Mod/Models/RoomTeams.cs           who is on which side, and who may move
Mod/Modules/CustomRoomModule.cs   the rules of §1, §5, §6: create, enter, grant teams, start, close
Mod/Modules/MatchStartModule.cs   split from MatchmakingModule: everything from "these players play now" to "back at the Roundtable".
                                  The queue and the room both call it; only this file knows about Seamless Co-op
Mod/Modules/CustomRoomScreens.cs  the three screens; reads CustomRoom, calls CustomRoomModule
Tools/Dialogues/RoundtableShortcuts.cs, Shared/ModFlags.cs   the Custom Matches row and the flag it sets
```

- Console commands, for the stages with no screen: `room_create public|private`, `room_list`, `room_join <n | lobby id>`, `room_status`,
  `room_team`, `room_ready`, `room_invite [steam id]`, `room_access public|private`, `room_move <n>`, `room_remove <n>`, `room_leave`; `room_start` comes
  with stage 3.
- The split of MatchmakingModule changes no behaviour. It is the only risk to what works today, so stage 1 re-runs one Arena queue match.

## 8. Build order and tests

| Stage | Builds | Passes when |
|---|---|---|
| 1 | Room with no screen: create, list, enter, teams, ready, remove, close | Two instances, console only: each line of §6 that needs no match |
| 2 | Invite window and the join-request listener | **Real Steam with a friend:** invite accepted with the game open enters the private room; the friend does not see it in `room_list`; `room_join` without the key is turned away |
| 3 | `MatchStartModule` and Start | Two instances: two Arena matches in a row from the same room, plus one from the queue |
| 4 | Table row, Custom Matches and room screens | Leonardo plays the whole flow with no console |
| 5 | Room list screen | A public room appears, fills, disappears, comes back after the match |

Then: Battle Royale in the room (the departure already knows its card), 2v2 / 3v3 and Free-for-All with Samuel's Arena work. The rooms'
data and screens already take 6 players; the queue's departure code is written for 2 (`Need`, `opponent`) and has to take a list.

## 9. Unknown, and where it gets answered

- The invite text reaching our mod on real Steam, and the game ignoring it: stage 2.
- The room lobby staying held through a whole match, next to the match lobby: stage 3.
- The hero number in player data: before stage 4, only if cheap.

## 10. Test of stages 1 and 2 (two PCs, real Steam, Leonardo L + Samuel S)

Before it: the room rules passed 52 checks with three simulated games on a fake Steam, real room code (2026-12-14; private and public rooms, invites,
teams, ready, removal, owner crash, version mismatch). What only this test shows: Steam's invite reaching the mod, and the game and
Seamless Co-op leaving our lobby alone.

Both at the Roundtable, same build, not in a party. Console: F8; commands are typed there.

| # | Who | Do | Expect |
|---|---|---|---|
| 1 | L | `room_create private`, then `room_status` | "Private room created"; status shows Leonardo alone and the lobby id |
| 2 | S | `room_list` | "No open rooms." |
| 3 | S | `room_join <lobby id>` (L sends the number) | "This room is private: you need an invite" |
| 4 | L | `room_invite`, invite Samuel in Steam's window | The window opens with friends to invite |
| 5 | S | Accept, with the game open | "You entered ...'s room"; L sees "... entered the room". **The main question** |
| 6 | S | `room_ready` | L: "Everyone is ready: you can start the match" |
| 7 | L | `room_team`, then `room_status` on both | The two changed places, same on both |
| 8 | L | `room_remove <S's number>` | S: "The owner removed you from the room"; accepting the old invite again does not let S in |
| 9 | L | `room_leave`, `room_create public` | "Public room created" |
| 10 | S | `room_list`, `room_join 1` | One room, 1/2; S is in |
| 11 | Both | Walk around for 2 minutes, then `room_status` | Still both in: nothing threw us out of the lobby |
| 12 | L | Close the game | S: "The owner left: the room is closed" |

Both logs needed (`nightclash-*.log`, newest, next to the DLL).
