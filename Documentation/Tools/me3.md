# me3 (ModEngine 3)

> These are the steps we used for **version 0.11.0**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://github.com/garyttierney/me3 (user guide: https://me3.help/en)

Starts the game with Seamless Co-op, our dll and our game data. It changes no file of the game.

## Install
1. Open [version 0.11.0](https://github.com/garyttierney/me3/releases/tag/v0.11.0) and download `me3_installer.exe`.
2. Run it and open a new terminal. Restart VS Code too, or it will not find `me3`.

## Check
```powershell
me3 --version
```
It must answer `me3 0.11.0`.

## Use
me3 reads a profile, a small file that says what to load.

1. Copy `Source/Nightclash.Mod/Profiles/me3-loader.leo.toml` to `me3-loader.<your name>.toml`, in the same folder.
2. Change the path of `nrsc.dll` to the one in your game's folder. The other paths start from the profile's folder and can stay.
3. Build the mod ([Visual Studio Build Tools](visual-studio-build-tools.md)) and the game data ([Smithbox](smithbox.md), [ESDLang](esdlang.md), [Nuxe](nuxe.md)).
4. Open Steam, then start the game from the repository's root folder:
```powershell
me3 launch -g nightreign -p Source/Nightclash.Mod/Profiles/me3-loader.<your name>.toml
```

To use F5 in VS Code, change the profile's name in `.vscode/tasks.json` and `.vscode/launch.json` too.

## Problems
- **`me3` is not recognized:** open a new terminal. If it goes on, add me3's `bin` folder to the PATH.
- **The game opens without the mod:** you started it with Steam's Play button. Only me3 loads the mod.
- **Never start `start_protected_game.exe` with mods.** It turns the anti-cheat on.
