# ESDLang (esdtool)

> These are the steps we used for **version 0.5.1**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://github.com/thefifthmatt/ESDLang

`Nightclash.Tools` uses its `esdtool.exe` to change the NPC dialogues (.esd), such as the loadout menu.

## Install
1. Open [version 0.5.1](https://github.com/thefifthmatt/ESDLang/releases/tag/v0.5.1) and download `esdtool-v0.5.1.zip`.
2. Unpack it so that this file exists: `Z:\Tools\ESDLang-0.5.1\esdtool-v0.5.1\esdtool.exe`

If you use another folder, say where it is when you build the game data:
```powershell
dotnet run --project Source/Nightclash.Tools -- gamedata --esdtool "C:\Tools\esdtool\esdtool.exe"
```

## Check
You also need [Smithbox](smithbox.md) and the unpacked game files ([Nuxe](nuxe.md)). Then, from the repository's root folder:
```powershell
dotnet run --project Source/Nightclash.Tools -- gamedata
```
It creates `dist/csharp-gamedata`.

## Problems
- **"You must install or update .NET" when you open esdtool yourself:** it was made for .NET 6. Our tool already handles this. To run it by hand on .NET 10, do this first in the same terminal:
```powershell
$env:DOTNET_ROLL_FORWARD = "LatestMajor"
```
