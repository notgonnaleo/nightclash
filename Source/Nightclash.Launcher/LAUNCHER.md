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

## Files on the player's PC
The launcher keeps its own files in `%LOCALAPPDATA%\Nightclash`:
- `session.dat`: the Steam sign-in's token, so the player does not sign in every time.
    - Encrypted by Windows (DPAPI) for that Windows user: the file is useless on another PC. A program running as the same user can still read it.
    - The database only stores the token's SHA-256 (`player_sessions`), good for 90 days.
    - Removed on SIGN OUT, which also deletes the session on the server, or when the server answers that the token is not valid any more.
- `launcher.json`: the launcher's settings (e.g The game folder chosen by hand, the animated background on or off). Not encrypted, so never put a secret in it.

The saves are the game's own, in `%APPDATA%\Nightreign\<Steam ID>`:
- `NR0000.co2`: the mod's save, the only one the launcher changes. Always with the game closed.
- `NR0000.co2.nightclash.bak`: the save before the last change, only one is kept. No button for it: a fuller save manager can come later.
- `NR0000.sl2`: the normal game's save. The launcher only reads it, to import it. Never write to it.
- The all-unlocked save is not ours, so it does not come with the launcher: the player downloads it from its Nexus Mods page and chooses the file. The launcher reads the save inside the `.rar` with the `tar.exe` of Windows. The setup uses it as the first save; the Saves page adds its first character to a free slot.
- The Steam account is the last one that signed in to Steam on the PC, not the launcher's sign-in: saves work without our server.

In the game's folder, the mod lives in `Game\NightreignPvP`. Uninstalling deletes that folder, with the mod's logs, and nothing else.

The mod's own folder is `%LOCALAPPDATA%\NightreignPvP`. The launcher only reads it:
- `loadouts.json`: the saved loadouts, one list of up to 10 for all of the player's characters. It holds ids, not names.
- The names come from `Assets/item-names.json`, made from the game's files by `dotnet run --project Source/Nightclash.Tools -- itemnames`. Run it again when a game patch adds weapons, skills, spells or items; until then a new one shows as "Unknown (id)".
