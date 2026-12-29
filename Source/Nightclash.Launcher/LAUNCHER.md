# Nightclash Launcher Specs
- Current iteration acceptance criteria and requirements

## Features
- Login with Steam which generates a token access that we uses to authenticate the communication with Nightclash.Server
- Mod install through wizard steps
- Setup step to choose the save: a copy of the Steam save, or an all-unlocked one the player downloads from Nexus Mods
- Steam gamesave import into Nightclash (copies Steam save file to a .sl2 save file for the mod)
- Save manager (e.g Update character name, Import new saves manually, Review the current characters/saves loaded in the game)
- Loadout manager (e.g For now only display the loadouts created and shared between characters)
- Mod version manager (e.g Players that has beta access can use the dropdown to select the beta version instead of the latest)
- Settings page to setup the launcher (e.g Disable animated background, Check installation paths, Uninstall the mod and launcher..)
- Near-realtime player counter
- Patch notes tab at the main page
- Launcher tells the mod state (e.g Ready to play, Files with error, Game not found, Setup not done and so on)

## Architecture
- Nightclash.Launcher is the Avalonia Desktop app, Consumes Nightclash.Server through API communication and uses shared models at the Nightclash.Shared library.
- Same CODE-GUIDELINES.md at the repository root is applicable here.
- The core design rule of the project is Repository pattern and object oriented programming (Models and Repository first).
- Folder structure is basically: 
    - /Pages: The launcher frontend
    - /Repositories: Reads and changes what is on the PC (the game folder, the mod files, later the saves). Services call them, pages never do.
    - /Services: External services (if any), right now pretty sure the only one will be NightclashApiService and stuff that mixes repository access to read .json or PC files
    - /Models: Models only used at the Nightclash.Launcher.sln. `Models/Mod` are links to the files of Nightclash.Mod, not copies: what the mod writes in `loadouts.json`.
    - /Controls: For now only the backdrop settings.
    - /Components: if ever needed (?)
* Any other new folder is welcome as long documented why and what it solves, Alot of existing work that lives on .Mod, .Shared or .Server can and should be re-used on this layer aswell to reduce code duplicity.
- Simplicity is key, Do not over-engineering things or bruteforce what can be simply solved by design choices.

## Sign-in
- The player signs in with Steam before anything else: without it there is only the sign-in page.
- It happens once per PC. SIGN OUT, or a sign-in our server does not accept any more, brings the page back.
- When our server is down, a player who already signed in still gets in and plays. A new player has to wait for it.
- A build without the API's address has no sign-in page.

## Versions
- The version list only shows to a player with beta access (`players.has_beta_access`), who picks the newest stable or the newest beta. The server decides: it sends the beta to nobody else.
- Everybody else always gets the newest stable: the button says UPDATE when there is a newer one, and there is nothing to choose.
- When our API does not answer, a beta tester keeps the installed beta until a newer stable comes out.
- The launcher tells the server which version a signed-in player has installed (`PATCH /v1/auth/me`), every time the home page loads: on opening, after an install and after a sign-in.
- Going back from a beta to v0.4.x deletes `Game\Nightclash`: only one of the two stays installed.
- The releases up to v0.4.x can be installed and played too. They live in `Game\NightreignPvP` instead of `Game\Nightclash`, their dll is `nrpvp.dll` instead of `Nightclash.Mod.dll`, and their version is in `VERSION.txt`.
- Installing a version that lives in `Game\Nightclash`, beta or stable, brings the old loadouts (`OldModRepository`), once `Game\Nightclash` is in place: `loadouts.json` of the old folder is copied, or `loadouts.toml` when there is none. A stable then leaves the old version behind: `Game\NightreignPvP`, `Game\nrpvp_launcher.exe` and `%LOCALAPPDATA%\NightreignPvP` are deleted. A beta deletes nothing. When the loadouts cannot be read, nothing is deleted and the player is told. A player who already has a new `loadouts.json` keeps it.

## The launcher's own updates
- On opening, and after a sign-in, the launcher asks our server for its newest version (`GET /v1/launcher/releases`). When there is one for this player it downloads it, checks its SHA-256, changes its own exe and opens again. The player clicks nothing.
- Settings has "Launcher version: Stable / Beta", only for a player with beta access. Until they choose, it is the sort they downloaded.
    - Beta: the newest of all. A stable that comes out after the last beta counts as newer, and the next beta still arrives.
    - Stable: only stable versions. Choosing it on a beta goes back to the newest stable, even an older one. While there is no stable, the launcher stays as it is.
- An exe cannot replace itself while it runs: a copy of the launcher (`installer.exe`, in `%LOCALAPPDATA%\Nightclash\update`) waits for it to close, puts the new one in its place, with the same file name, and opens it.
- When something goes wrong (no server, damaged download, no permission to write in the folder, a new exe that Windows does not open) the player keeps the launcher they had. It tries again the next time it opens. Only a change asked for in Settings shows why it failed.
- A launcher that was just updated does not look for an update again until the next start, so it can never update in a loop.
- A beta comes from our server, a stable from our GitHub release `launcher-v<version>`: never from a link in the server's answer.
- A development build (`0.0.0-dev`, F5) never updates itself. Launchers up to `1.0.0-beta.1` cannot either: they are replaced by hand.

## Logs
- The launcher sends the mod's logs to our server by itself (`POST /v1/logs`), in beta and stable, with no way to turn it off. The sign-in page and Settings tell the player.
- It happens when the game closes, when the launcher opens, and after a sign-in. While the player is in the game the launcher waits in the system tray. When the game closes it sends the log and closes too.
- A click on the tray icon opens the launcher. While the game is open, X puts it back in the tray, and Exit in the icon's menu really closes it: that log goes the next time the launcher opens. A launcher the player has open when the game closes stays open.
- With two launchers open only one sends, so no log goes twice.
- One zip per log, the oldest first. `launcher.json` keeps how far it got (`LogsSentUntil`), so a log goes only once.
- With no server or no internet they wait for the next time, up to 7 days. Nothing is sent while the game is open: it still writes in its log.
- A log over 64 MB is refused by the server and skipped (the biggest we had was 24 MB: 1.1 MB zipped).
- To find a player's logs on the server: one folder per player, `logs/<Steam ID>/<date>_<time>_<code>.zip`. The date is when the log was written, in UTC (3 hours ahead of Brazil). They are deleted after 30 days.

## Crashes of the launcher
- An error that closes the launcher is saved in `%LOCALAPPDATA%\Nightclash\crashes`: the launcher's version, the time, the Windows version and the error. The player's Windows name is taken out of the paths.
- The next time the launcher opens it goes to the same folder as the player's logs, with `crash` in the name (`<date>_<time>_crash_<code>.zip`), and is deleted from the PC.
- A launcher that breaks before it reaches our server never sends it: ask the player for the files of that folder.
- It says in which method it broke, not the line: the `.pdb` does not go to the players.

## PLAY
PLAY is on when the setup has nothing left to install and the game is closed. It starts the game with the me3 that comes in the mod's zip (`Me3Repository`), never through Steam or `start_protected_game.exe`:
- The launcher writes `nightclash.me3.toml` in the mod's folder on every start: Seamless Co-op first, then the mod, then the game data. The official servers stay blocked, which is me3's default.
- Then it runs `me3.exe launch -g nightreign -e <nightreign.exe> -p <that file>`.
- me3 stays open as long as the game does. Still open after 8 seconds: the game is starting and the launcher goes to the system tray. Stopped with an error before that: the launcher stays open and says so.
- It does not start, and says why, when the game is already running, when a file is missing, or when `save_file_extension` in Seamless Co-op's `nrsc_settings.ini` is `sl2`: the game would write over the Steam save.
- me3 keeps a log of every start in `%LOCALAPPDATA%\garyttierney\me3\data\logs`.

## Files on the player's PC
The launcher keeps its own files in `%LOCALAPPDATA%\Nightclash`:
- `session.dat`: the Steam sign-in's token, so the player does not sign in every time.
    - Encrypted by Windows (DPAPI) for that Windows user: the file is useless on another PC. A program running as the same user can still read it.
    - The database only stores the token's SHA-256 (`player_sessions`), good for 90 days.
    - Removed on SIGN OUT, which also deletes the session on the server, or when the server answers that the token is not valid any more.
- `launcher.json`: the launcher's settings (e.g The game folder chosen by hand, the animated background on or off, stable or beta launcher, up to when the logs were sent). Not encrypted, so never put a secret in it.
- `crashes`: why the launcher closed by mistake, until it is sent.
- `update`: the new launcher while it is being installed. Deleted once it is open.

The saves are the game's own, in `%APPDATA%\Nightreign\<Steam ID>`:
- `NR0000.co2`: the mod's save, the only one the launcher changes. Always with the game closed.
- `NR0000.co2.nightclash.bak`: the save before the last change, only one is kept. No button for it: a fuller save manager can come later.
- `NR0000.sl2`: the normal game's save. The launcher only reads it, to import it. Never write to it.
- The all-unlocked save is not ours, so it does not come with the launcher: the player downloads it from its Nexus Mods page and chooses the file. The launcher reads the save inside the `.rar` with the `tar.exe` of Windows. The setup uses it as the first save; the Saves page adds its first character to a free slot.
- The Steam account is the last one that signed in to Steam on the PC, not the launcher's sign-in: saves work without our server.

In the game's folder, the mod lives in `Game\Nightclash` (`Game\NightreignPvP` up to v0.4.x). Uninstalling deletes that folder, with the mod's logs, and nothing else.

The mod keeps its own files in `%LOCALAPPDATA%\Nightclash` too. The launcher only reads them, except when it brings the loadouts of a release up to v0.4.x:
- `loadouts.json`: the saved loadouts, one list of up to 10 for all of the player's characters. It holds ids, not names.
- The names come from `Assets/item-names.json`, made from the game's files by `dotnet run --project Source/Nightclash.Tools -- itemnames`. Run it again when a game patch adds weapons, skills, spells or items; until then a new one shows as "Unknown (id)".
