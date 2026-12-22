# JPEXS FFDec

> These are the steps we used for **version 26.4.0**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://github.com/jindrapetrik/jpexs-decompiler

Opens the game's menus and HUD (.gfx files, a kind of Flash). The build does not need it.

## Install
1. Install Java if you do not have it: https://www.oracle.com/java/technologies/downloads/
2. Open [version 26.4.0](https://github.com/jindrapetrik/jpexs-decompiler/releases/tag/version26.4.0) and download `ffdec_26.4.0.zip`.
3. Unpack it into any folder outside the game's.

## Check
```powershell
java -version
```
We use Java 25.

## Use
Work on a **copy** of the file, taken from the `menu` folder of the unpacked game ([Nuxe](nuxe.md)).

- **To look:** open the `.gfx` in `ffdec.exe`. The pictures of the game can show in red, because they are in other files.
- **To change:** turn it into a text file, edit it, and turn it back:
```powershell
.\ffdec-cli.exe -swf2xml 02_070_status.gfx status.xml
.\ffdec-cli.exe -xml2swf status.xml 02_070_status.gfx
```

To change a menu of the mod, do not edit it by hand: our menus are made in code, in `Source/Nightclash.Tools/GameData`. What we know about these files is in [GFX_UI.md](../../.claude/re/GFX_UI.md).

## Problems
- **It does not open:** Java is missing.
