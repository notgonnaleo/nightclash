# Smithbox

> These are the steps we used for **version 2.2.6**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://github.com/vawser/Smithbox

`Nightclash.Tools` uses the libraries inside it to build our game data. The program itself is also a good param, map and text editor.

**Use version 2.2.6.** We did not test the newer ones, and only this one's writer gave us a `regulation.bin` that the game loads.

## Install
1. Open [version 2.2.6](https://github.com/vawser/Smithbox/releases/tag/2.2.6) and download `Smithbox_2_2_6_2026_09_20_b.zip`.
2. Unpack it into `Z:\Tools\Smithbox-2.2.6`, the folder the project looks for.

If you use another folder, create `Source/Nightclash.Tools/Nightclash.Tools.csproj.user` with it (git ignores this file):
```xml
<Project>
  <PropertyGroup>
    <SmithboxDir>C:\Tools\Smithbox-2.2.6</SmithboxDir>
  </PropertyGroup>
</Project>
```

## Check
```powershell
dotnet build Source/Nightclash.Tools
```

## Problems
- **`SoulsFormats` could not be found:** the folder is wrong. `Andre.SoulsFormats.dll` must be directly inside it.
