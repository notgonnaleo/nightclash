<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/flame-dark.svg">
    <img src="Rust/docs/brand/flame-light.svg" alt="Flame icon" width="140">
  </picture>
</p>

# NIGHTCLASH

A PvP mod for **ELDEN RING NIGHTREIGN** with two modes: **Battle Royale**, where players land on Limveld as rivals, fight each other
and the map's enemies, and the last player or team standing wins; and **Arena**, a best-of-three duel in Heolstor's arena. Players
queue from the game's own expedition menu.

## External Dependencies
- ME3
- MSVC (Visual Studio SDK) - Make sure your PATHs are working $env:Path += ";C:\Program Files (x86)\Microsoft Visual Studio\Installer"
- Nightreign Seamless Coop

## Saved loadout development

The C# mod loads the me3 package `dist/csharp-gamedata`, built by `dotnet run --project Source/Nightclash.Tools -- gamedata`. It holds the Arena's event scripts and the saved-loadout menu (its texts and the Sparring Equipment dialogue), made from the game's unpacked files (default `Z:\Tools\nr-unpacked\1.03.3`, or `--unpacked <folder>`) with SoulsFormats from a Smithbox install (default `Z:\Tools\Smithbox-2.2.6`, or `-p:SmithboxDir=<folder>`) and ESDLang 0.5.1's esdtool for the dialogue (default `Z:\Tools\ESDLang-0.5.1\esdtool-v0.5.1\esdtool.exe`, or `--esdtool <path>`; it runs on any installed .NET, no .NET 6 needed). `Launch.bat`, `Launch2Instances.bat` and the VS Code "Prepare Game Data" task run it. The Visual Studio launch profile requires running it before launching. To see what a param holds before editing it, `dotnet run --project Source/Nightclash.Tools -- param <ParamName>` prints its rows from the original `regulation.bin` (e.g. `param NightBossMenuParam`).

The mod reads and writes `%LOCALAPPDATA%/NightreignPvP/loadouts.json`. The current implementation targets Nightreign 1.03.3.0.

## Resources
- .vscode\launch.json: Launch options to start Client, Server or the Mod solutions. (Needs developer to manually set the game file path)
- .vscode\tasks.json: Tasks to assign on launch options (e.g Mod needs task to build and trigger me3-loader.toml file so it can starts the mode)
