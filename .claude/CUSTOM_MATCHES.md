# Custom matches: the room (design)

Status: **first version played by two players on real Steam (2026-12-14, testing-log). Built the same day, not run in the game yet:** the Battle
Royale and main menu fixes, and room sizes of 2 to 6 with teams (test: §10). Owns: rules, screens, lobby data, failure cases and
build order of custom matches. The queue stays in [MATCHMAKING.md](MATCHMAKING.md), the menu parts in [re/GFX_UI.md](re/GFX_UI.md) §11.

Goal: set up a closed match with friends, or enter an open room, without leaving the game and without a code.

## 1. Rules (approved by Leonardo, 2026-12-14)

- **Public room:** shown in the list, anyone enters. It leaves the list when it is full or when the match starts.
- **Private room:** never in the list, entered only by invite. No password, no code.
- Anyone in the room can invite, through Steam's own invite window.
- Each player picks their own team; the owner can move anyone.
- Only the owner starts. Nobody gets ready in the room: after Start everyone meets at the owner's Roundtable, and the table's first row is
  **Ready** (two presses at the table). Everyone ready = the match loads. There is no time limit for getting ready.
- The owner can **Force start**: the match loads at once, whoever is not ready, with no countdown (Leonardo, 2026-12-14). With somebody still on
  the way it says who, and leaves as soon as they are in. And **Cancel match**; a guest can leave the room.
- Any number of matches in a row in the same room: nobody ever has to leave it and enter again (Leonardo, 2026-12-14).
- **The owner decides the mode and the size.** A mode's usual size is only where the room starts, never a limit: Arena 1x3 is a valid
  match (Leonardo: "nothing fixed, the idea is CUSTOM"). Minimum and maximum belong to the normal queue only.
- The normal queue has no Ready: nothing to press after Commence.
- Only the owner removes a player. The owner leaving closes the room, and everyone is told.
- At most 6 players (Seamless Co-op's limit). After a match everybody returns to the Roundtable **with the room still open**.
- Arena, and Battle Royale as Solo, Duo or Trio, each with 2 to 6 players (§1a).
- Out: password, in-game friends list, chat, handing the room to another owner, a server of ours.

Follows from the rules (agent, for review):

- The size goes from the players already inside up to 6. A new room starts at the mode's usual size (Arena 2, Battle Royale 6); once the owner
  chose a size, changing the mode keeps it.
- The only thing a start needs: players in at least two teams.
- The owner gets ready at the table like everyone else.
- A removed player cannot come back to that room.
- A player is in one room at a time, and cannot be in a room and in the queue at once.
- The room is named after its owner ("Leonardo's room"). A name typed by the owner is not in the first version (the typing box exists).

### 1a. Teams

| Mode | Teams | Places in a team |
|---|---|---|
| Arena | 2 | Room size − 1, so any split: in a room of 4, 1x3 and 2x2 are both just players picking a side |
| Battle Royale Solo | none, everyone alone | |
| Battle Royale Duo | 3 | 2 |
| Battle Royale Trio | 2 | 3 |

In the match (who is with whom: `MatchTeams`, the same teams in every game, fixed at Start):

- Teammates are no enemies, and revive each other (Battle Royale). Runes of a kill stay in the team.
- **Battle Royale:** the last team standing wins, and its fallen players win with it. Who is out watches their team first, and the others only once
  no teammate is left.
- **Arena:** a player at 1 HP is out until the next round; the round ends when a whole team is out. Who is out while a teammate fights on
  watches them (left / right click: another one). Teammates start 3 m apart. On time, the team with more HP on average wins. A team
  plays on without a player who left; a match with no rival left is won.

## 2. The main choice: the room is our own Steam lobby

Two lobbies, as the queue has today:

| | Room lobby | Match lobby |
|---|---|---|
| Made by | Our mod | The game, adopted by Seamless Co-op |
| Lives | From Create until the owner leaves | Made at the first Start; kept for the next matches of the room while everybody in it plays them too |
| Holds | Teams, mode, who is in; who is ready after Start | The game's own session |

Why not keep everybody in the game's lobby, as first proposed:

- **It does not survive a match.** Back at the Roundtable the session role is None on both games
  `[VERIFIED: C# logs e8048ece, be8f8ff3]`, and the guest's game may be out of the lobby already (MEMORY_MAP §25, MM-REQ lab
  2026-11-13). A new match lobby per match works: the queue already plays matches back to back this way `[VERIFIED: e8048ece, 13:41-13:45, two instances]`.
- **No known way for a guest to leave it.** The game's leave function acts on a lobby object that reads "not held" on the guest
  `[VERIFIED: "game lobby not held, session role Client" in every guest log]`. Leaving and removing a player would need new research.
- The room no longer depends on Seamless Co-op, which we will replace (NETWORKING.md).

The room is never remade. The game's party stays from one match to the next (Leonardo, 2026-12-14): back from a match the players still see each
other at the owner's Roundtable `[VERIFIED: owner's log 21:48:40, "players: 2" until the party was left]`, and leaving a party shows everybody in it
"Team disbanded". A new party is made only when somebody in the old one is not in the next match (left the room, closed the game), or when a
game stays stuck (§5.4). Who leaves the room leaves the party too, owner or guest. From 2026-12-15 to 0.5.0-beta.5 each guest left the party
on the way back from a match and was alone in the own Roundtable about 1 s later `[VERIFIED: logs of both players, 2026-12-24 and 2026-12-26]`;
changed 2026-12-26: both stay together after the match `[VERIFIED: two instances, 2026-12-26, emulated Steam; real Steam not seen yet]`.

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

The first row is always the main thing to do and **Loadouts: <selected one>** is always the second (Leonardo and Samuel, 2026-12-26):

| Out of a room | In a room | A match waits for Ready |
|---|---|---|
| Commence expedition | Open room | Ready / Cancel ready |
| Loadouts | Loadouts | Loadouts |
| Change character, Relic Rites | Change character, Relic Rites | Change character, Relic Rites |
| Custom Matches | | Force start (owner), then Cancel match (owner) / Leave room (guests) |

**Custom Matches** is there out of a room; it opens 3b. The dialogue sets flag
10007950 and waits while the mod holds 10007951 (a screen is open), so the table's own button does nothing under our screens.
The room screen also opens by itself when the player gets into a room, by invite too.

In a room the first row is **Open room** (the room screen at once), in Commence's place, and Custom Matches is gone (flag 10007958, mod -> dialogue). Commence is gone because the room's party is held between matches, and with a
party the game's own Commence never reaches our check, so it started a plain party expedition outside the room `[VERIFIED: two instances
2026-12-14, 22:32]`. Matches start from the room; to search the queue, leave the room first.

**Loadouts** is one menu for everything: make, edit and select. Putting a loadout on, or saving one, selects it for the next Arena or
Free-for-All match; "Starting weapons" (flag 10007961) selects none. The mod writes the selected one into the table's row and marks it
"Selected" in the menu. The room screen has the same choice (3d). In a room the choice stays open until the match departs, so it can
change while the players get ready; a toast then says which loadout the match uses.

While a started match waits for its players the same menu changes, the third column above (flag 10007952; pressed rows reach the mod as flags 10007955..10007957).

"Commence expedition" and "Custom Matches" are gone until the match loads or is called off.

**Quitting to the main menu leaves everything** (Leonardo, 2026-12-14): the room (the owner's closes), the search, and the match. A loading screen
is not quitting (MEMORY_MAP §34).

### 3b. Custom Matches

| Row | Does |
|---|---|
| Create public room | Makes the room, opens 3d |
| Create private room | Same, private |
| Browse rooms | Opens 3c |

### 3c. Room list

One row per room: `Leonardo's room   BR Duo   3/6`. Up to 18 rooms, searched again every 5 s while open: the rows say what changed and
keep their place, so nobody presses the wrong one; new rooms come with "Search again", or at once when the list was empty.
Only rooms of the same mod version that are waiting and have a free place.

### 3d. Room

Right side: the players, owner marked, free places as "Open". Two boxes (Arena, Trio), three (Duo), or one list (Solo). Under them the mode,
how many are in, what wins, and what is missing ("Waiting for a rival", "Everyone is in the same team", "You can start the match",
"Waiting for the owner to start").

| Row | Who | Does |
|---|---|---|
| Start match | Owner | Starts; while something is missing it only says what (our rows cannot be greyed yet) |
| Loadout: <selected one> | All, always the second row | Opens the list of saved loadouts and comes back; Battle Royale uses none and says so. Loadouts are made and edited at the table, whose menu opens the game's own equipment window |
| Teams: Solo / Duo / Trio | Owner | Battle Royale only; the Arena always has two teams and says so |
| Room size: 2 to 6 | Owner | Next size, never under the players inside |
| Fill with bots: yes / no | Owner | Bots take every free place ("Bot 1" to "Bot 5") and the match can start with one player. A player who enters takes a bot's place, and "Change team" changes places with a bot when that team is full. Works with friends in every mode. "Players" moves a bot to another team; a smaller room has fewer bots. Rules and limits: BOTS.md |
| Change team | All | Goes to the next team with a place. The owner swaps places with a player when all are full (in 1v1, always). In Solo it only says there are no teams |
| Invite friends | All | Steam's invite window |
| Mode: Arena / Battle Royale | Owner | The other mode; guests are told |
| Room: Public / Private | Owner | Switches; everyone inside stays |
| Players | Owner | Pick a player, then: Move to Team A, B, C / Remove from the room |
| Leave room / Close room | Guest / owner | Asks to confirm for the owner when somebody else is inside |

Names are the players' Steam names, with the characters the game cannot show cleaned. Hero portraits are drawn in the layout but not used:
the hero number is known since 2026-12-27 (`Player.Hero`, MEMORY_MAP §5), for the players this game has loaded.

Toasts, so the player can stay out of the screen: joined, left, removed, "you can start" (owner only), the mode changed, who is ready (1/2), who
is still missing, cancelled, room closed.

## 4. What is stored in the room lobby

Steam lets **only the owner** write lobby data, and each member write only their own member data.

| Lobby key (owner writes) | Value |
|---|---|
| `nrpvp` | `room` (the queue uses `1`, so neither search finds the other) |
| `proto` | Room protocol version; changes whenever two mod versions cannot play together |
| `access` | `public` / `private` |
| `mode` | `arena` / `br-solo` / `br-duo` / `br-trio` / `ffa` (Free-for-All, everyone alone, since 2026-12-16) |
| `size` | `2` to `6` |
| `bots` | `1` = bots have the free places (they are in `teams` as 900000001 to 900000005), empty = no bots |
| `host` | Owner's Steam id when the room was made |
| `name` | Owner's name, for the list (a search cannot read the members) |
| `state` | `waiting`, or `start:<round>:<teams>:<match id>` from Start until the owner is back (the match id is a GUID the owner draws at Start, for our API only). A room is closed when its Steam owner is no longer `host` |
| `teams` | `<id>,<id>;<id>` (team A; team B; ...; in Solo one player each) |
| `removed` | Ids the owner took out: they cannot come back |
| `denied` | Ids inside without a valid invite (private room): their game leaves; a good invite lets them in later |
| `alive` | The owner's sign of life: Steam's clock, every 5 s |
| `sc_lobby`, `arena_start` | The queue's own keys (`arena_start`: `go` / `cancel`). In a room each value starts with `<round>:`, so one left from an earlier match does not count |

| Member key (each player writes) | Value |
|---|---|
| `proto` | The player's room protocol version |
| `token` | The invite key they came with, empty when from the list |
| `invite` | The key they invite others with |
| `team` | The team they ask for, with the time so that each request is new |
| `alive` | Sign of life: Steam's clock, every 5 s, also during a match |
| `playing` | `1` from the start of a match until this player is back from it |
| `arena_ready` | The queue's own key, with the round too: `here` = this game sees everybody at the Roundtable, `go` = and its player is ready |

- **Teams:** a player asks, the owner's mod grants it if there is a place and writes `teams`. One writer, so two players can never take the
  last place. Screens always show `teams`, not the request.
- **Ready belongs to one start:** its value begins with the round, so nobody is ready for the next match by accident.
- **Who is in the room** = the members whose game still runs. Steam's list alone keeps a closed game (the emulator for minutes, as the owner too; real
  Steam UNKNOWN), so a game with no new sign of life for 20 s is gone: a guest loses the place, the owner closes the room for everyone. A room
  whose owner's last sign is 20 s old is not listed and cannot be entered. The longest stall of a running game in the logs is 8.7 s.
- Member limit = the room's size plus the closed games Steam still counts (`SetLobbyMemberLimit`), so Steam itself refuses one player too many. Not trusted alone (the emulated Steam
  lets them in, 2026-12-14): the owner's mod gives no more places than the size, and a mod that finds every place taken leaves.

## 5. From Create to the next match

1. **Create.** Refused with the reason when: not at the Roundtable, searching in the queue, in a room, in a Seamless Co-op party.
2. **Waiting.** The owner's mod keeps `teams` right as people come and go. New players go to the team with fewer people.
3. **Start.** Checks: at least two teams have somebody, and everyone is back from the last match ("Waiting for Samuel to come back from the match"). Then `state=start:...`, the lobby closes to newcomers, and all mod screens close.
4. **Meeting and ready.** As the queue after "match found" (MATCHMAKING.md): the owner's game makes the match lobby, guests open its join link,
   all meet at the owner's Roundtable. 2 s after a game sees everybody it says `here`; once its player pressed Ready, `go`. All at `go` (or
   `here`, after Force start): the owner's game writes `arena_start`, each game marks itself ready in the game's party, the
   expedition loads. "Everyone is here" is said only when every game said `here`. When all are in the match lobby and somebody has not said it
   for 25 s, that game's connection is stuck (seen 2026-12-14): the owner's game leaves the party, waits 3 s and makes a new one.
5. **Match.** The room lobby stays held in the background. `[HYPOTHESIS: nothing in the match touches it; today the queue lobby is left when
   the expedition loads]`
6. **Back at the Roundtable.** Every game stays in the room and in the party. The next Start goes on in that party: the owner's game publishes it
   again, and a game already in it opens no join link. The game departs again from the same party `[VERIFIED: two instances 2026-12-14, three
   matches in a row, no "Team disbanded"]`. The owner's mod counts one round more and writes
   `state=waiting`, opens the lobby again (and the list, if public), and the room screen can be opened.

In the Arena the team picks the spawn: Team A takes spawn A, Team B spawn B. In the queue the host is always A.

## 6. When something goes wrong

| Case | What happens |
|---|---|
| A guest leaves, while waiting | Their place frees up, toast |
| A guest's game closes, at any time | The same within 20 s. Reopened, they can enter again |
| Same, during the departure | The start is cancelled (the queue's 3 s rule), everyone leaves the match lobby, the room is back to waiting: "The match did not start" |
| Same, during the match | The match's own rules decide; the room goes on without them |
| Somebody loads the expedition slowly | The host waits for them as long as their game is heard (MATCHMAKING §5) |
| The owner leaves, or their game closes | Every mod sees another Steam owner than `host`, or no sign of life of the owner for 20 s, and leaves: "The owner left: the room is closed". In a match, the match goes on and this is said back at the Roundtable |
| Somebody is in the match lobby but their game does not see everybody | A new party after 25 s, up to 120 s in all (§5.4) |
| The players do not meet in 120 s, or the match does not load in 120 s | Back to waiting: "The match did not start", the owner can start again |
| Somebody takes long to be ready | No limit: the owner forces the start or cancels |
| The owner cancels | "The owner cancelled the match"; everyone stays in the room |
| A guest leaves the room while the others get ready | 3 s later the start is off; the room goes on without them |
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
Mod/Models/CustomRoom.cs          the room as one photo per tick: players, teams, mode. No Steam in it
Mod/Models/RoomTeams.cs           who is in which team, and who may move
Mod/Modules/CustomRoomModule.cs   the rules of §1, §5, §6: create, enter, grant teams, start, close
Mod/Modules/MatchmakingModule.cs  + StartFromRoom: the queue's own start, with the room's lobby in the queue lobby's place, and Ready. Not split into a
                                  file of its own as first designed: the working queue changes less this way
Mod/Modules/CustomRoomMenu.cs     the screens; reads CustomRoom, calls CustomRoomModule
Mod/Modules/MatchTeams.cs         in the match: teammate or rival. Every rule of a match asks here
Mod/Modules/ArenaRoundModule.cs   rounds between two teams of any size
Mod/Modules/ArenaSpectateModule.cs   out of a round: watch a teammate (events: Tools/Events/ArenaEvents.cs)
Tools/Dialogues/RoundtableShortcuts.cs, Shared/ModFlags.cs   the Custom Matches row and the flag it sets
```

- Console commands, for the stages with no screen: `room_create public|private`, `room_list`, `room_join <n | lobby id>`, `room_status`,
  `room_team`, `room_mode`, `room_split`, `room_size`, `room_invite [steam id]`, `room_access public|private`, `room_move <n> <A | B | C>`, `room_remove <n>`, `room_start`, then `room_ready`,
  `room_force`, `room_cancel`; `room_leave`.
- The queue's start code was touched, so one Arena queue match is played again with the test (§10).

## 8. Built and next

Built together (Leonardo, 2026-12-14: the whole thing with its screens, not stage by stage): room, invites, Start for Arena 1v1, table row, all
screens, public list.

Second part, same day: Ready at the table, Force start, Cancel match, Battle Royale in the room, and the queue's missing automatic ready
(MATCHMAKING §3, C# note).

Third part, same day: room sizes, Solo / Duo / Trio, the screen for each, and the team rules in both modes (§1a). The Arena's rules are the ones
Leonardo played in a 2v2 on four instances on 2026-11-25. Samuel works on Duo / Trio for the queue: `MatchTeams` is where its teams plug in.

## 9. Unknown, and where it gets answered

- Whether a guest's game goes back to its own Roundtable when the owner cancels or the guest leaves the room: the test of §10 (the game's
  leave function does nothing on a guest, §2).
- Whether a pressed row's flag stays in the game of who pressed it: **yes** `[VERIFIED: two instances 2026-12-14, the guest's Ready was seen only by the guest's game]`.
- Whether Seamless Co-op leaves its own Steam lobbies when a player quits to the main menu in a match: the log line "Steam lobbies this game is still in".
- Which Nightlord and map variation an expedition without a card gets: it loads `[VERIFIED: same test]`, the rest is UNKNOWN.
- What a forced start does to a player with the equipment menu open: the test of §10.
- A match with three players or more: **yes** `[VERIFIED: three instances 2026-12-14, Arena 2x1 and Battle Royale Solo]`. The next match in the same room
  hung, and a closed game stayed in the room (testing-log 2026-12-14, fifth part): both changed since, not seen in the game yet (§10c).
- Whether the main menu is noticed now (MEMORY_MAP §34): the log lines `[MAIN-MENU]`.
- What lies 120 m beside the Arena, where a beaten player is put before they are hidden (the same distance worked in the old arena map).

## 10. Test (two PCs, real Steam, Leonardo L + Samuel S)

The first version passed on 2026-12-14 (testing-log). Before this one: 345 checks with simulated games, where the session exists only once
everybody is ready, as in the real logs: the code before this change never starts there, this one does.

Both need the same DLL **and** the same game data (the table's rows are in it). No console.

### 10a. The room and the table

On one PC: `Source/Nightclash.Mod/Launch2Instances.bat` (two games with emulated Steam accounts `nro1` and `nro2`) runs every step below.
Only Steam's own invite window and the join link stay for real Steam.

| # | Who | Do | Expect |
|---|---|---|---|
| 1 | Both | Commence on the Arena card, then touch nothing | The match loads with no other click. **Main question 1** |
| 2 | L | Back at the Roundtable: Custom Matches, Create public room. S enters by Browse rooms | No Ready in the room screen |
| 3 | L | Start match | Both meet at L's Roundtable: "Everyone is here: press Ready at the table" |
| 4 | S | Table: the first row is Ready, press it | L sees "Samuel is ready (1/2)"; L's own row still says Ready. **Main question 2** |
| 5 | L | Table, Ready | The match loads |
| 6 | Both | After the match, same room: L starts again. S opens Loadouts, Edit current equipment and stays in it; L presses Force start | The match loads at once, with no countdown. **Main question 3** |
| 7 | L | After the match: start again, then Cancel match | Both are told; S is back at the own Roundtable; the room is still open |
| 8 | L | Mode: Battle Royale, start, both Ready | A Battle Royale loads |

### 10b. Teams, on one PC with four games (Leonardo)

`Source\Nightclash.Mod\Launch2Instances.bat 4` (3 also works). Close what uses memory first: the script prints the free RAM.

| # | Do | Expect |
|---|---|---|
| 1 | Game 1: Custom Matches, Create public room. Press Room size, Mode and Teams through all their values | One box or list at a time, the right one for each; sizes 2 to 6 |
| 2 | Arena, size 4. Games 2, 3, 4 enter by Browse rooms | 2 and 2, no "Open" left |
| 3 | Start, Ready on all four | All four in the Arena, teammates side by side, not marked as rivals |
| 4 | Take one player out | Their screen goes to the teammate; clicks switch when there are two; the round goes on |
| 5 | Take the other one out | Round over in all four; everyone back, free and visible in the next round |
| 6 | Same room: one player changes team (1x3), play a round | Ends only when the three are out |
| 7 | Same room: Battle Royale, Duo, start | Two teams of two, or 2 / 1 / 1 as the screen showed; teammate revives; last team wins |

### 10c. Many matches in one room, closed games (three games, Leonardo)

| # | Do | Expect |
|---|---|---|
| 1 | Game 1 makes a public room of 3; 2 and 3 enter. Arena, all Ready, play it to the end | Back in the room |
| 2 | Same room: Battle Royale Solo, start, then Force start | Loads at once |
| 3 | End it, same room: Arena again | Loads. Nobody left the room in between. **Main question** |
| 4 | Game 3: quit to the main menu | Out of the room at once for the others |
| 5 | Game 3 loads again and enters the room; then close the window of game 3 | Out of the room within 20 s |
| 6 | Close the window of game 1 (the owner) | Game 2 is out within 20 s, "The owner left: the room is closed"; the room is not in the list |

Every game's log is needed (`nightclash-*.log`, newest, next to the DLL).
