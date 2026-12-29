# Seamless Co-op

> These are the steps we used for **version 1.1.3**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://www.nexusmods.com/eldenringnightreign/mods/3

The co-op mod by LukeYui that Nightclash runs on. It is not ours: never change its files or send them to other people.

## Install
1. Open the page above, sign in to Nexus Mods, go to **Files** and download the main file.
2. Unpack it into the game's `Game` folder, the one that holds `nightreign.exe`.

The Nightclash launcher can also do step 2: its setup finds the zip in your Downloads folder.

## Check
These files must exist:
- `Game\SeamlessCoop\nrsc.dll`
- `Game\SeamlessCoop\nrsc_settings.ini`

To know if it is the version we test with, run this inside the `Game` folder:
```powershell
(Get-FileHash SeamlessCoop\nrsc.dll).Hash
(Get-Item nightreign.exe).VersionInfo.FileVersion
```
- `nrsc.dll` 1.1.3: `243EEC929A97B71E1E2E3B4215778B89C37D629436B8DD5403E830593D3CE24E`
- `nightreign.exe` of the game's version 1.03.3: `1.3.3.0`

## Problems
- **Another version of the game or of Seamless Co-op:** the mod reads fixed places in the game's memory, so another version can crash or do nothing. Everyone in a match needs the same versions.
- **Your characters are not there:** Seamless Co-op uses its own save, `NR0000.co2`. The launcher can import your Steam save.
