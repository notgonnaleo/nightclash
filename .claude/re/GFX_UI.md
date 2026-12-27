# The game's own UI files (Scaleform GFx) and how we edit them

**Owner of:** everything about editing the game's menus and HUD as files: the format, the tool (JPEXS), the workflow, what loads, what
is verified, and what is still missing for live values (a number that changes in a match). Started 2026-11-07 (Leonardo's question
after the K/D scoreboard: "can JPEXS give us a more professional UI?"). Tags: `[VERIFIED: how]`, `[SOURCE]`, `[HYPOTHESIS]`, `UNKNOWN`.
Uses: [SCOREBOARD.md](../SCOREBOARD.md) §8b (why), TASKS SB-5.

## 1. Verdict (2026-11-07)

- **Changing the look of a menu or the HUD, and adding a new static element: viable, verified, no human needed.** A text field we
  added to the HUD file showed in the game (§4). Everything runs from the command line (`ffdec-cli.exe` + a Python script); nobody has
  to click in JPEXS.
- **A new element whose value changes during the match (a live kill counter): not solved yet.** The game fills every HUD element from
  its C++ code, by name; it knows nothing about an element we add, so nothing writes into it (§5). That part is reverse engineering
  with an unknown cost; §6 is the plan.

## 2. What the files are `[VERIFIED: directory listing and JPEXS dumps of game 1.03.3]`

- `Game\menu\*.gfx` in the unpacked game (`Z:\Tools\nr-unpacked\1.03.3\menu\`, 328 files): Scaleform GFx (SWF with a `GFX` header),
  **ActionScript 3** (`DoABC2`), stage 1920x1080, 30 fps. Images are external (`DefineExternalImage2` -> `.tga` names in the `.tpf`
  texture files); the font comes from `font.swf` (`ImportAssets2`), class `MenuFont_01`.
- One file per screen. The ones that matter here:

| File | What | Notes |
|---|---|---|
| `01_000_fe.gfx` (2.3 MB) | **The in-game HUD** ("front end"): `PlayerHUD`, `EnemyTag0..7`, `RemotePCTag0..5`, `BossList`, `LockOn`, `ItemPin`, `ActionGuide`... | 27 text fields, 339 scripts; root timeline has one frame |
| `01_930_keyguide.gfx` | A button bar (`KeyGuide` text field, `StatusBar`) | **Not** the pause menu's bar (§4) |
| `02_000_ingametop.gfx` | The pause menu's top | |
| `02_013_equip.gfx` | The pause menu's Equipment screen, **with its own `KeyGuide`** | every menu screen has its own key guide (50 files contain one) |
| `01_950_systemtoast.gfx` | The toasts (our killfeed) | |
| `05_100_result.gfx`, `05_110_reward.gfx` | The end-of-expedition result and reward screens | our scoreboard comes in the Result's place after a match (§11) |

- The scripts are timeline code only (`stop`, `gotoAndPlay` per frame); there are no functions the game calls. The game's C++ side
  finds elements by name and writes into them: the names are plain strings in `nightreign.exe` (`PlayerHUD`, `SoulLv`, `EnemyTag`,
  `KeyGuide`; `RemotePCTag%d` is built) `[VERIFIED: strings in the exe]`. The exe holds the Scaleform runtime (`Scaleform::Render::D3D12`,
  `ScaleformValue`, `ScaleformSwfPlayer`, `GFx_PlaceObject3Loader`...) `[VERIFIED: strings]`.

## 3. The tool

- **JPEXS Free Flash Decompiler 26.4.0** at `Z:\Tools\FFDJPEXS` (Leonardo downloaded it, 2026-11-07); needs Java (Java 25 is installed).
  `ffdec-cli.exe` is the command line, `ffdec.exe` the window (only for looking).
- It reads the game's GFx files (tags, scripts, text fields) and writes them back: **`-swf2xml` then `-xml2swf` gives a byte-identical
  file** (`01_930_keyguide.gfx`, header `GFX` kept) `[VERIFIED: cmp, 2026-11-07]`.

## 4. Workflow (verified end to end on 2026-11-07)

```powershell
$ff = 'Z:\Tools\FFDJPEXS\ffdec-cli.exe'
& $ff -swf2xml Z:\Tools\nr-unpacked\1.03.3\menu\01_000_fe.gfx fe.xml        # ~80 MB of XML for the HUD
& $ff -dumpSWF  Z:\Tools\nr-unpacked\1.03.3\menu\01_000_fe.gfx > fe.txt      # tag list with names (where is what)
& $ff -export script out Z:\Tools\nr-unpacked\1.03.3\menu\01_000_fe.gfx      # the AS3 scripts, to read
python tools\gfx\add_text_field.py fe.xml fe_mod.xml --id 713 --depth 900 --name NrpvpKills --text "KILLS 3" --x 1660 --y 100
& $ff -xml2swf fe_mod.xml 01_000_fe.gfx
# put it in the game-data package at menu\01_000_fe.gfx (dist\gamedata\menu\ for a dev test)
```

- **me3 loads a `.gfx` from our package**: its log reads `override=...\gamedata\menu\01_930_keyguide.gfx` (and `01_000_fe.gfx`)
  `[VERIFIED: me3.log of runs 1794073582 and 1794073742]`. No change to the me3 profile is needed: the package is already mounted.
- **A new text field on the HUD shows in the game**: "KILLS 3" in the game's font under the rune counter, top right
  `[VERIFIED: screenshot hud.png, run 1794073742-gfx-override-lab]`. Scenario `scenarios/gfx-override-lab.toml` (a lab: put the
  modified file in `dist\gamedata\menu\` first, remove it afterwards).
- The first try changed `01_930_keyguide.gfx` (red text, bar 100 px up) and nothing changed in the pause menu: that screen draws its
  own key guide from `02_013_equip.gfx` (TRAPS).
- The title background now has a build step (§8): `scripts\build-gamedata.ps1` generates it from the pinned game file and our image.
  Other future GFx edits should follow that pattern; never commit the game's `.gfx` itself.

## 5. Why a live value is the hard part

The HUD's numbers (HP, runes, level) are written by the game's C++ code into elements it knows by name. An element we add is never
touched by that code, so it keeps its initial text. Ways to make it live, cheapest first:

1. **Our DLL writes the text through the Scaleform runtime.** Find the HUD movie (the `GFx::Movie` / root `GFx::Value` the game uses
   for `01_000_fe.gfx`) and call the same value API the game uses (`GetMember("NrpvpKills")`, then set its text). Lead: the code that
   looks up `"SoulLv"` / `"PlayerHUD"` by name (string xrefs) holds the root value and the API calls. `[HYPOTHESIS: Scaleform 4 API
   shape]`. Cost UNKNOWN; budget one Opus session to find the root and one set-text call, stop and report if not found.
2. **Borrow a text the game already writes and that we can steer**, then show it in our element: the game writes some texts from
   pointers we can redirect (fromsoftware-rs `MenuString`: `proc_status_message`, tag `role_string`, SCOREBOARD §8b) or from FMG ids we
   rewrite at run time (verified for the blinking message). An AS3 `enterFrame` in our element could copy such a field's text. Fragile:
   the field must be one the game keeps updated while our counter should show.
3. Our element in a menu screen instead of the HUD (the pause menu, the result screen): same problem, only shown less often.

Route 1 is found (2026-12-26): where the HUD's scene is and when to write to it are in MEMORY_MAP §20 ("Writing our own text on the
HUD"). First user: the match clock (`HudTimerLayout`, `HudTimerPatch`, `HudTimerRepository`).

## 6. Plan (TASKS SB-5)

1. **GFX-1 (RE, Opus):** route 1 of §5: find the HUD's root value and how the game sets a text; prove it with a dev console command
   that sets `NrpvpKills` to any text in a running game (screenshot). Stop at the budget.
2. **GFX-2:** if GFX-1 works, the live counter: the patch in `build-gamedata.ps1` (from the pinned `01_000_fe.gfx` + `add_text_field.py`),
   the scoreboard writes LOCAL's numbers on a change; the pause-menu message can stay or go (Leonardo).
3. Later, same tools: a real results screen (edit `05_100_result.gfx` or add a page), the Battle Royale look of menus.

## 7. Human needed?

No, for everything above: the files are made and checked from the command line, and `nro` takes the screenshots. Leonardo only looks
at the result and decides the design (where the counter goes, how it looks).

## 8. Custom title background (2026-11-12)

`[VERIFIED: mod-only game launch, captured title screen, user confirmed "it worked"]`
`menu/05_000_title.gfx` is the title command menu. The supplied square image is stretched over its full 1920x1080 stage, behind
the original Continue / Load Game / New Game / System controls. Source image and preprocessed bitmap live in `gamedata/title/`.
The supplied `.png` filename actually held WebP; the original bytes are stored as `background.webp`.

`tools/gfx/title_background.py` embeds a lossless ARGB bitmap (`DefineBitsLossless2`) and a rectangular bitmap-filled shape
(`DefineShape3`). It inserts the background at root depth 1 and shifts the three existing root placements up one depth.
All original scripts, names, nested timelines and controls are preserved. Bitmap X/Y scaling differs intentionally, filling
the stage without letterboxing. Inline lossless bitmaps work in Nightreign's GFx runtime; a separate TPF is unnecessary.

The patcher verifies the source movie SHA-256 in `gamedata/title/background.json`, checks image/bitmap integrity and rejects
unexpected root operations or masks. `scripts/build-gamedata.ps1` runs it before copying the player package, so both developer
and player builds include the generated menu file. The vanilla game archives/executable are never patched.

To change the picture, run `python tools/gfx/prepare_title_bitmap.py IMAGE` (ffmpeg + ffprobe), then rebuild game data.
Regular builds use the committed bitmap and only need Python's standard library. The original game GFx stays out of git.
The installed test override is `Game/NightreignPvP/gamedata/menu/05_000_title.gfx`; removing that one file restores the stock menu.
Evidence and version hashes are recorded in `testing-log/2026-11-12-title-background.md`.

## 9. Own menu screens and buttons (MENU-0, closed 2026-12-13)

**Verdict: yes, with the game's own UI, no overlay** `[VERIFIED: in game 2026-12-13]`. The rows are the game's choice list opened from code
(MEMORY_MAP §33), the rest is our own layout file (§11). It needs neither `fscommand` nor `ExternalInterface`; what follows is the earlier lead.

The question: can a button **we** add to a menu run our code, so we can build our own screens instead of borrowing stock controls
(card MENU-0, in git, had the routes and the plan)? The look is solved (§4); the behaviour is not.

- **Leads in the exe** `[VERIFIED: RTTI / string search of nightreign.exe 1.3.3.0, 2026-12-01]`: RTTI `.?AVFSCommandHandler@GFx@Scaleform@@`
  and `.?AVActionControl@GFx@Scaleform@@`; the AS3 class strings `ExternalInterface::objectID` / `ExternalInterface::marshallExceptions`;
  `fscommand` once. No `FxDelegate`. So the Scaleform side of both channels is linked in.
- **Not known** `UNKNOWN`: whether the game sets an `FSCommandHandler` (or an ExternalInterface handler) on its movies, and whether any of
  the 328 shipped `.gfx` call `fscommand` / `ExternalInterface` (§2 says the scripts we read are timeline-only). MENU-0 step A1 answers both.
- **Other route** `[SOURCE: D:\Repos\RogueRing, docs/ARQUITECTURA.md, dll/harness/src/overlay.rs]`: RogueRing (an ELDEN RING mod, MIT)
  draws every screen of its own with hudhook (DX12) + imgui, styled with the game's extracted menu textures and fonts, and previews each
  screen without the game through a CPU rasterizer. Allowed for players (DECISIONS 2026-12-01); native GFx comes first, ImGui for what
  GFx cannot do.

## 10. The code side: how a screen is found, filled and opened (2026-12-13)

Answers §5 route 1 and part of §9. Everything here is `[VERIFIED: static, Ghidra, exe 1.3.3.0]` unless tagged. **Only the text call is used by the mod** (`SideMenuRepository`,
since 2026-12-10: it swaps the side menu's title for NIGHTCLASH while the game writes it; no test entry records the result); nothing else was called from our DLL yet. Every window class and every layout with its named parts: [UI_CATALOG.md](UI_CATALOG.md) (58 KB: search it, do not read it whole).

| What | Where | Notes |
|---|---|---|
| **Find a part by name** | `exe+0x792FA0(proxy, out, "A/B/C")` (a jump to `exe+0x5BAB423`); release with `exe+0xECAAE0(out+0x28)` | Path of instance names, also with a format (`"Frame%d"`). Returns a `CS::SceneObjProxy` (vtable `exe+0x2BE4990`, the Scaleform value at `+0x28`). Called all over as a thunk |
| **Write a text** | `exe+0x792C70(proxy+8, wchar*)` | Checks the value's type, then `exe+0xED1140` -> slot `+0x128` of the Scaleform object interface. Any UTF-16 text, no message id needed. Example: `LobbySelectDialog` (`exe+0x9E0560`) writes `"StatusTitle_0/Text_0"` |
| **Set an icon** | `exe+0x794E30(proxy, icon, bool)` | Looks for a child `IconImage` |
| **Show / hide** | `exe+0x777770(proxy, bool)` (a jump to `exe+0x85DE45`) | Checks the type (`exe+0xED1360`), so a part that does not exist is ignored; the text call does the same |
| **Open a screen** | `exe+0x810850(out, ctx, {id, L"01_950_SystemToast"}, factory)`, then `exe+0x80B770` | The layout goes by file name; the factory is a `std::function<MenuWindow*(SceneProxy&)>`. Smallest example: the toast, `exe+0x7B2F30` |
| **A choice list** | `CS::CommandSelectDialog` (constructor `exe+0x7EEDA0`, 0x2C50 bytes) | The rows are data: a vector of 0x110-byte entries (title text, a `std::function` that runs on select, predicates). `LobbySelectDialog::Create` (`exe+0x9E0BF0`) builds its rows in a loop: the best example to copy. The talk menus (our saved loadouts) are the same class with `03_063_TalkChoice` (`exe+0x859770`) |
| **Rows on screen** | parts named `Item_<row>_<column>`, each with `Cursor` and `Text_0` | Every list layout uses these names. `[HYPOTHESIS: GridControl binds cursor, pad and mouse by them, so a layout of ours that follows them works with the game's own input]` |
| **`fscommand` from a layout** | `CSScaleformFsCommandHandler` slot 1 = `exe+0xEB90D0` | The game has a handler and it is an **empty function** (`ret`): a place to receive our own buttons. Whether it is set on every movie is UNKNOWN |

Parts that fit a match room: a player row with `PlayerName`, `PlatformId`, `Level`, `HeroIcon`, `PlayerColorBar` (`02_070_status`, 3 rows),
`Ready` / `Selecting` states (`02_600_heroselect`), a list of 14 rows (`02_171_lobbyselect`), combo boxes and tabs (`02_200_matching`),
typing a text (`02_990_textinput`), message box (`01_010_messagebox`). The exe also names `02_210_GroupMembers` and `02_060_Kick`, whose files are not in the unpacked game.

**Simplest way in, used by `Nightclash.GameApi.UI.Menu`:** the dialogues' choice list, opened with plain integers: MEMORY_MAP §33. It replaces
(2) below (no C++ object of ours). Console: `menu_test`. `[VERIFIED: in game 2026-12-13, testing-log/2026-12-13-mod-menu.md]`

**Not proven, in the order to prove it:** (1) our DLL finds a part by name and writes it when **we** want, not only inside a call the game makes; (2) our DLL opens a `CommandSelectDialog`
with our own rows and gets the selection; (3) a layout file with a **new name** loads from our package and works with that class.
All calls on the game thread. Budget: if (2) is not working after one session, stop and report (ImGui is the fallback, DECISIONS 2026-12-01).

## 11. Our own screens: `Nightclash.GameApi.UI.Screen` (2026-12-13)

A `Screen` is a `Menu` (MEMORY_MAP §33: the game's rows, cursor, pad, sounds) opened with **our layout file**, plus texts and boxes the mod
writes. `[VERIFIED: static, Ghidra + capstone, exe 1.3.3.0]` and
`[VERIFIED: in game 2026-12-13, screenshot + log]`: boxes, texts and rows show, and the texts change while it is open (console: `screen_test`).

| What | Where | Notes |
|---|---|---|
| The window | `CS::CSEventListDialog` (vtable `exe+0x2C544C0`, 0x2D70 bytes), a `CommandSelectDialog` | Its scene (what parts are searched from) is at **`window+0x120`**; our parts are in the clip `Base` |
| Our layout instead of the game's | the call at `exe+0x7F06DA` -> `exe+0x810430(out, context, {i32, u8, wchar* file name}*, window factory)` | Every list window goes through it. The name is swapped only while `MenuRepository.OpenChoiceList` runs. The game **keeps the pointer** (`job+0x60`), so a name is never freed |
| When it is safe to write | the call at `exe+0x973729` -> `exe+0x7F1190(window, float seconds, arg)`, in this class's per-frame update (slot 15, `exe+0x973720`) | Inside the window's own update it cannot be gone |
| **Load it first** | `exe+0xEB87D0([exe+0x3C299C8], {i32 0xB, i32 0, wchar* name}*)` starts loading `menu/<name>.gfx`, once per name; `exe+0xEB8630(same)` = loaded | The game's file opener (`CSScaleformFileOpener`, `exe+0xEB8CA0`) reads **only** from the cache `GfxFileCap` fills (slot `exe+0x3C23B88`, lookup `exe+0xE2F540`), never from disk. The game asks for its own layouts this way (`exe+0x875E80`, `exe+0x875EF0`) |
| Short lists | `exe+0x865960` takes `03_070_UseWarpItem1` for one row, `03_071_UseWarpItem2` for two, `03_000_ShopTop` for the rest | A one-row menu closed by itself after 29 ms in the Roundtable `[VERIFIED: in game 2026-12-13]`, most likely because that file is not loaded there `[HYPOTHESIS]`. The mod always gives `03_000_ShopTop` to a plain `Menu`, and a one-row menu then stays open `[VERIFIED: in game 2026-12-13]` |
| A layout that does not load | `exe+0xEB7F50` returns 0 and the window's job ends (`exe+0x810CA1`) | So the menu closes instead of hanging `[VERIFIED: in game 2026-12-13, three times, 30 ms]`. The mod logs `closed without a window` |
| File path | `menu:/Win/%s.gfx`, then `menu:/%s.gfx` (`exe+0xEC7950`) | me3 serves a file with a name the game does not have `[VERIFIED: me3 log 2026-12-13, override=...99_000_room.gfx]` |

**Making a layout:** describe it in `Source/Nightclash.Shared/ScreenLayouts.cs` (boxes, pictures and texts, pixels of a 1920x1080 stage) and build the game data.
`ScreenLayoutPatch` writes `menu/<name>.gfx`: the game's `03_000_shoptop.gfx` with our shapes and text fields added to its `Base` clip, so they fade
with it. A box is a clip with one rectangle inside, as a picture is: only a clip or a text has a name the game can find, so only those can be
hidden (`Part.Visible`) `[HYPOTHESIS for the boxes: seen hidden in the game only for pictures]`. Checked with JPEXS: tags, names and the drawn boxes `[VERIFIED: ffdec dump and frame export]`. To see one without the game:
`ffdec-cli.exe -format frame:png -export frame <out folder> <file>` (no fonts, the game's images show red).

**The game's textures (2026-12-27):** a layout can show the game's own menu textures (`Textures`), stretched and see-through as asked. `ScreenLayoutPatch` writes a
`DefineExternalImage2` (tag 1009: character as u32, format 0x0D, width, height, name, file name, both with a length byte in front) and a clip around the image; the game finds it by
its name, so no texture is copied. Only the ones of `01_common` are always in memory. `[VERIFIED: the bytes match the game's own tags]`; seen in the game: not yet.
What the game's screens are made of: full background `MENU_Cmn_bg_01` (3840x2160, the Result's, from `05_101_result_bg`); glow behind a title `MENU_In_Title_00`; dusty line
`MENU_In_Line_02`; soft panels `MENU_In_bg_00`, `_05`, `_09`; a line above and below `MENU_In_bg_08`; lit corner of a player `MENU_FE_LevelMotif_01`; selected row
`MENU_In_Cursor_09` (filled), `_14` (frame); player colors `MENU_FE_PlayerCollar_01` blue, `_02` green, `_03` red. `[VERIFIED: placements in 05_10x and 02_070, textures cut from SB_Common / SB_In_Game / SB_FE]`

**Rows somewhere else (2026-12-27):** a layout can have its own place for the rows (`Rows`): then
`ScreenLayoutPatch` moves the clip `ItemList` there (490x52 a row, 54 apart), brings it and the key guide in front of our parts (depths 7 and 5 -> 10007 and 10005, ours start at 100),
centers the row's text field (character 12) and puts `BG` and `MenuTitle` off the screen. A part cannot be moved while the game runs, so a layout
whose rows change places has each of them at every place, and the mod hides the ones it does not use (`99_001_scoreboard`).
`[VERIFIED: in game 2026-12-27, two instances]`

### Changing rows, typing and icons (2026-12-13)

`[VERIFIED: static, Ghidra + capstone, exe 1.3.3.0]` for the addresses. `[VERIFIED: in game
2026-12-13, testing-log/2026-12-13-mod-menu.md, seventh and eighth runs]`: changing rows, buttons that stay open, icons, typing and getting the text. An
unsupported character comes back as `*`, after a message of the game. That cancelling gives no text is still `[HYPOTHESIS]` (static only).

| What | Where | Notes |
|---|---|---|
| A row's text | rows `window+0x17C8`..`+0x17D0`, 0x220 bytes each; **`row+0x10` = text pointer**, used before the string object at `row+0x18` when not null | We point it at the row's placeholder text, which never moves |
| Draw one row again | list grid `window+0xDE8`: cursor `+0xD4`, columns `+0xD8`, lines `+0xDC`. `exe+0x781B60(grid, cell*)` = the row a visible cell shows; `exe+0x781A60(grid, part* out, cell*)` = that cell; `exe+0x7EFC00(row, part*)` draws it and releases the part | The same pair the game runs when a row scrolls in (`exe+0x7F1CA0`) |
| A button that leaves the screen open | the call at `exe+0x7F0F7D` -> `exe+0x7F1CF0(window, row*, 1)`: runs the row's action and closes the window | Not calling it keeps the window. The other call of `0x7F1CF0` (`exe+0x7F1120`) is for the cursor only moving to a row. **Every list window comes through here, also the OK of the game's messages: compare the window first** `[VERIFIED: in game 2026-12-13, it blocked an OK]` |
| Typing box | `exe+0x874600(job** out, window+0x50, text, {i32 x, i32 y}*, std::function<void(MenuString const&)>*)`, then `exe+0x80D270(window+0x10, job**)` runs it on top of the window | The box of the multiplayer password (`exe+0x845130`): 16 characters (`job+0xC0`), the game's word filter, Steam's keyboard for a pad. Layout `02_990_TextInput`, loaded first. Cancel or empty = no callback |
| Is the box gone | `exe+0x80D250(window+0x10)` = nothing queued or running on the window | The window takes no input meanwhile (`exe+0x78E250`); how the job ended does not matter to the window |
| Our callback | MSVC `std::function`: 0x40 bytes, target pointer at `+0x38`; its table is copy, move, call, type, delete, get | One permanent object of ours whose copy and move return itself |
| An icon | `exe+0x794E30(part, icon*, 1)`: icon = 0x40 bytes, `+0x34` f32 0.1, `+0x38` u8 kind (0 item, 1 property, 2 status, 3 menu), `+0x3C` number -> texture `MENU_MenuIcon_%05d` | The part must be a **clip with one shape in it** (as `HeroIcon/Value_1/IconImage` in `02_070_status`); the game repaints the shape with the texture and keeps the size. No texture = the part is hidden |
| Which icons | common textures (`01_common`, 26 atlases): portraits 41000, 41010 .. 41070 (514x514) and round emblems 41600 .. 41670, in the order Wylder, Guardian, Ironeye, Duchess, Raider, Revenant, Recluse, Executor `[VERIFIED: textures unpacked and looked at]` | `HeroParam` row id = hero number, `+0x0C` = portrait, `+0x10` = emblem. Rows 9 and 10 (DLC, 41080 / 41090) are not in the common textures: where they are loaded is UNKNOWN |

**Not there yet:** a typing box longer than 16 characters (`02_992_TextInput3`, 18, is `exe+0x874C40`), the decide sound of a button that stays open (listen
for it in the test).


### In the Result's place (2026-12-27)

After an expedition the game builds a row of jobs in `exe+0xC29340` (`InGameStep`, "STEP_Result"): the Result, the rewards, the Depths of Night rating.
`[VERIFIED: static]` for the table; our window runs there `[VERIFIED: Arena, two instances, 2026-12-27]`.

| What | Where |
|---|---|
| Makes the Result job | `exe+0x878070(job** out, ComponentStack*)`: layout `05_100_result`, class `ResultDialog` (`exe+0xA50200`). Its only call is `exe+0xC299BE`; the stack is `InGameStep+0x3D038` |
| The same for a saved result | another path (`exe+0xA576C0`), so the result history is not touched |
| Makes a list window as a job | `exe+0x865960(request*, job** out, ComponentStack*)`, request = `{choice list*, i32 title id, u8 title table, u8 kind}`. `exe+0x86BB90` runs it through `exe+0x86CBB0` |
| Around the row of jobs | `exe+0x870620(10)` runs before it and `exe+0x8709F0` after: what they do is UNKNOWN |
| The background | the Result draws its own; behind our window the screen is black `[VERIFIED: screenshot, 2026-12-27]` |

`ResultScreenHost` points that one call at itself. With a screen of ours waiting it makes a list window there, else the game's Result. So the Result's
shortcuts (map zoom, equipment, footprints) do not exist behind ours. The window is not one of `ctrl` (MEMORY_MAP §33): `IsWindowOpen` says nothing about it.
The chosen row is still written to `ctrl+0x190`, and `ResultScreenHost` puts -1 back.

## 12. The big centre-screen texts, and two of our own (2026-12-25)

"YOU DIED", "DAY 1", "RIVAL FELLED"... are clips in `01_002_fe_notice.gfx`, named `TextEffect_<style>`. An event shows one with `2007[19]`
(row of `FeTextEffectParam`).

| What | How | Tag |
|---|---|---|
| Which clip a row plays | the row's first field as a signed 16-bit number, put in `"TextEffect_%d"` (`exe+0x9AA02B`) | `[VERIFIED: static]` |
| One after another | the byte at `+2` is the row's queue (0 to 3; `exe+0x8B49B0`, `0x8B4C30`): a banner waits for the one before it in the same queue. "YOU DIED", the "FELLED" ones and ours use 0, "DAY 1" (row 4099) uses 3, so it plays over ours | `[VERIFIED: static]` |
| The texts | up to three: the ids at `+0x04`, `+0x14` and `+0x18` of the row (`exe+0x9A9510`, `0x2B41A13`) go in the clip's `Text_0`, `Text_1` and `Text_2` (`exe+0x9AB400`), each a clip with a text field. They are read when the banner is asked for | `[VERIFIED: static]` |
| Under a black screen | not seen: the fade of `2004[77]` darkens the HUD and the banners as much as the scene (measured in 3 screenshots of a fade-in: 8 %, 26 % and 47 % of the light left on both) | `[VERIFIED: screenshots of the arena-getup runs]` |
| Playing | the clip waits on its empty first frame; the game plays it from the label `Normal`, `OneShot` or `FadeIn` (`exe+0x9AAC20`). The clip's own script stops it on its last frame: that number is in the file's script code, not in the clip | `[VERIFIED: static, ffdec]` |
| How long | 30 frames per second: DAY 1 / 2 / 3 5.3 s, YOU DIED 2.8 s, the FELLED ones 3 s, DEFEAT 6 s, row 3010's YOU DIED 10 s | `[VERIFIED: ffdec]` |
| The sound | the row's `+0x08`, a menu sound: event `Play_f<id, 9 digits>` in `sd/cs_main.bnk`, which is always loaded (all the rows' ids found there by hash). It starts with the banner (`exe+0x9AAC20`) | `[VERIFIED: static]` |
| A menu sound alone | event instruction `2010[2]` (entity 10000 = this game's player, type 2 = menu, id), as m10 event 1000009203 does | `[VERIFIED: event dump]` |
| Sounds with side effects | some also change the volume of the game's music or other sounds for a few seconds: 4500 ("Matchmaking complete"), 7201 ("DAY 1"), 8001, 400000000, 700000010 ("COMMENCE", mutes sound 7100 for 3 s), 800000000. Only play: 340, 2000, 2210, 2220, 8000, 35000, 35005, 35100, 600000000, 600000001, 700000011, 900000000, 900000020 | `[VERIFIED: static, the bank's actions]` |
| Clips no row plays | `TextEffect_100` and those with a number from 6 to 39 | `[VERIFIED: param dump of 1.03.3]` |

**Ours** (`ArenaBannersPatch`, 125 frames each; the stop frame is one signed byte, so 128 at most). For an Arena match the mod points a row of the
game at each one (`BannerRepository.UpdateBanner`) and gives the row back afterwards. `[VERIFIED: Arena, two instances, 2026-12-25]`.
- The countdown: in the place of `TextEffect_100` (stop frame byte at `0x2849F` of the original file), row 1080.
- The score between two rounds: in the place of `TextEffect_6` (byte at `0x28D10`), row 1070. It has a black background of its own, because of
  the line above: a stage-sized rectangle placed 3 times as big, since a shape's edge has at most 3276 pixels. The HUD is centred in 16:9 on a wide screen, and whether a banner is seen beside it is UNKNOWN: so nobody is moved until the
  game's black screen has replaced the score.

To preview a text: `ffdec-cli.exe -format font:ttf -export font <folder> <unpacked>\font\eu_std\font.gfx` gives the menus' font (Agmena); ffdec
itself draws nothing where a layout uses it.
