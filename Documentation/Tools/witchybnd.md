# WitchyBND

> These are the steps we used for **version 3.0.1.0**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://github.com/ividyon/WitchyBND

Opens the game's file bundles (.dcx, .msgbnd...) so you can look inside, and packs them again. The build does not need it.

## Install
1. Open the [releases](https://github.com/ividyon/WitchyBND/releases) and download the newest `win-x64.zip`. We use 3.0.1.0, which was not in that list on 2026-12-22 (3.0.0.1 was the newest).
2. Unpack it into any folder outside the game's.

## Use
Work on a **copy** of the file, taken from the unpacked game ([Nuxe](nuxe.md)).

1. Drag the file onto `WitchyBND.exe`. It creates a folder with the content, for example `menu_dlc01-msgbnd-dcx`.
2. Look at the files or change them.
3. Drag the folder onto `WitchyBND.exe` to pack it again.

In a terminal, `-p` skips the questions:
```powershell
.\WitchyBND.exe -p "C:\work\menu_dlc01.msgbnd.dcx"
```

## Problems
- **Do not use it to pack `regulation.bin`.** It can read it, but the game does not load the one it writes. Use [Smithbox](smithbox.md).
