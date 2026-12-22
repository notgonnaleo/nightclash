# DarkScript3

> These are the steps we used for **version 3.6.3**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://github.com/AinTunez/DarkScript3

Shows the game's event scripts (.emevd) as readable code: what happens on the map, when and why. The build does not need it.

## Install
1. Open [version 3.6.3](https://github.com/AinTunez/DarkScript3/releases/tag/3.6.3) and download `Darkscript3_6_3.zip`.
2. Unpack it into any folder outside the game's.
3. Install the two .NET 6 runtimes its author asks for: [Desktop](https://aka.ms/dotnet/6.0/windowsdesktop-runtime-win-x64.exe) and [ASP.NET](https://aka.ms/dotnet/6.0/aspnetcore-runtime-win-x64.exe).

## Use
1. Copy a script from the `event` folder of the unpacked game ([Nuxe](nuxe.md)), for example `common.emevd.dcx`.
2. Open the copy in `DarkScript3.exe` and choose **Nightreign** if it asks for the game.
3. The [list of Nightreign's instructions](https://soulsmods.github.io/emedf/nr-emedf.html) explains what each line does.

To change an event of the mod, do not edit it here: our events are written in code, in `Source/Nightclash.Tools/Events`.

## Problems
- **It does not open, or asks for .NET:** one of the two runtimes of step 3 is missing. The .NET 10 SDK does not replace them.
