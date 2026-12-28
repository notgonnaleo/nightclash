# Smithbox

> These are the steps we used for **version 3.0.0**, checked on 2026-12-27.
> If something here does not match what you see, follow the official page instead: https://github.com/vawser/Smithbox

`Nightclash.Tools` and `Nightclash.Gfx` use the libraries inside it to build our game data. The program itself is also a good param, map and text editor.

**Use version 3.0.0.** The older ones keep their libraries in other folders and under other names.

## Install
1. Open [version 3.0.0](https://github.com/vawser/Smithbox/releases/tag/3.0.0) and download `Smithbox-3.0.0.zip`.
2. Unpack it into `Z:\Tools\Smithbox-3.0.0`, the folder the project looks for.

The build also takes one file from the game's own folder, `oo2core_9_win64.dll`, which Smithbox no longer brings.

The two folders are in `Source/Directory.Build.props`. If yours are others, do not change that file: create environment variables with the same names, then open the terminal or Visual Studio again.
```powershell
[Environment]::SetEnvironmentVariable("SmithboxDir", "C:\Tools\Smithbox-3.0.0", "User")
```
```powershell
[Environment]::SetEnvironmentVariable("NightreignDir", "C:\Games\ELDEN RING NIGHTREIGN\Game", "User")
```

If you had version 2.2.6 with its folder in `Source/Nightclash.Tools/Nightclash.Tools.csproj.user`, delete the `SmithboxDir` line there.

## Check
```powershell
dotnet build Source/Nightclash.Tools
```

## Problems
- **`SoulsFormats` could not be found:** the folder is wrong. `Andre.SoulsFormats.dll` must be in `Libs` inside it.
