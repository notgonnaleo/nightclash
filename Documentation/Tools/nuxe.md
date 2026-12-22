# Nuxe

> These are the steps we used for **version 1.2.1**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://github.com/JKAnderson/Nuxe

Takes the original files out of the game's big archives. `Nightclash.Tools` builds our game data from them.

**Only use Unpack.** Never use **Patch**, which changes the game's exe, or **Restore**, which deletes files. And never unpack inside the game's folder.

## Install
1. Open [version 1.2.1](https://github.com/JKAnderson/Nuxe/releases/tag/v1.2.1) and download `Nuxe.1.2.1.zip`.
2. Unpack it into any folder outside the game's, such as `Z:\Tools\Nuxe-1.2.1`.

## Unpack the game
The game must be on version 1.03.3. The archives alone have about 21 GB, so leave plenty of free space for the files that come out.

1. Put the archives in a folder of their own. This makes hard links, a second name for the same file, so they take no extra space. Change the two paths first, and keep both on the **same drive**:
```powershell
$game = "Z:\SteamLibrary\steamapps\common\ELDEN RING NIGHTREIGN\Game"
$unpacked = "Z:\Tools\nr-unpacked\1.03.3"
New-Item -ItemType Directory -Force $unpacked | Out-Null
Get-ChildItem $game -File | Where-Object Name -match '^(data\d|dlc01)\.(bhd|bdt)$' | ForEach-Object { New-Item -ItemType HardLink -Path "$unpacked\$($_.Name)" -Target $_.FullName }
Copy-Item "$game\regulation.bin" $unpacked
```
2. Open `Nuxe.exe` and go to the **Advanced** tab.
3. Choose the game type **Elden Ring Nightreign** and the `$unpacked` folder, **not** the game's.
4. Click **Unpack** and wait for it to finish.

Never edit the `.bhd` and `.bdt` files in that folder: they are the game's own files.

## Check
The folder must now have `event`, `map`, `menu`, `msg`, `script` and `regulation.bin`, among others.

If you used another folder, say where it is when you build the game data:
```powershell
dotnet run --project Source/Nightclash.Tools -- gamedata --unpacked "D:\nr-unpacked\1.03.3"
```

## Problems
- **The hard link fails:** the two folders are on different drives. Use a folder on the game's drive, or copy the archives instead.
- **"is not the pinned game 1.03.3 file":** your game is on another version.
- **Never commit or share the unpacked files.** They belong to FromSoftware.
