## External Dependencies
- ME3
- MSVC (Visual Studio SDK) - Make sure your PATHs are working $env:Path += ";C:\Program Files (x86)\Microsoft Visual Studio\Installer"
- Nightreign Seamless Coop

## Saved loadout development

The C# mod uses the existing Sparring Grounds dialogue and message bundles. Build `dist/gamedata` using the game-data instructions in `BUILDING.md`, then run `Source/Nightclash.Mod/PrepareLoadoutData.ps1`. The VS Code launch task and `Launch.bat` prepare these assets automatically. The Visual Studio launch profile requires the preparation script to be run before launching.

The mod reads and writes `%LOCALAPPDATA%/NightreignPvP/loadouts.toml`. The current implementation targets Nightreign 1.03.3.0.

## Resources
- .vscode\launch.json: Launch options to start Client, Server or the Mod solutions. (Needs developer to manually set the game file path)
- .vscode\tasks.json: Tasks to assign on launch options (e.g Mod needs task to build and trigger me3-loader.toml file so it can starts the mode)
