# How to make UI with the game's own pieces

**Owner of:** the steps to add a screen, a text on the combat screen or a big centre-screen text, and how to pick the game's textures for them.
The facts behind it (file format, addresses, what was verified) are in [re/GFX_UI.md](re/GFX_UI.md).

## 1. The idea in one minute

- Every screen of the game is a **layout file** (`menu/*.gfx`, a format that comes from Flash). It says which piece goes where, on a stage of 1920x1080 pixels.
- The pictures are not in it. The layout only has the **name of a texture**, such as `MENU_Cmn_bg_01`, and the game finds it in its texture files. So we use the game's art without copying it.
- A piece the game changes has a **name**. The game's code looks for the name and writes a text, puts an icon or hides it. Our mod calls the same functions.

So everything we add has two halves:

| Half | When | Where |
|---|---|---|
| **The drawing:** pieces, places, textures, names | when the game data is built (F5 does it) | a JSON file in `Nightclash.Shared/UI` describes it, `Nightclash.Gfx` makes the `.gfx` in `Build/gamedata/menu` |
| **The content:** texts, icons, what is hidden | while the game runs | `Nightclash.Mod` decides it, `Nightclash.GameApi` writes it in the game |

The name of a piece is what joins the two. What can be written in the JSON: [UI_EDITOR.md](UI_EDITOR.md) §4.

## 2. Which one do I need?

| I want | Use | Example to copy |
|---|---|---|
| Only a list of options | `Menu`, no drawing at all | `CustomRoomMenu` |
| A screen with my own look | `Screen` with a file in `UI/Screens` (§4) | the scoreboard |
| Something always visible in combat | a text field added to the HUD (§5) | the match clock |
| A big text that shows and goes away | a banner (§6) | the Arena's 3, 2, 1 |

## 3. Pick the pieces: the gallery

```powershell
dotnet run --project Source/Nightclash.Tools -- uigallery
```

It writes `Build/ui-gallery/index.html` in a few seconds; open it in the browser. The editor uses the same folder. It has every texture that is always in memory, with its size. Run it again only after a game patch or a new screen of ours.

- **Find by look:** the groups at the top. Change the color behind the pictures: a white glow does not show on a light one.
- **Find by screen:** pick a screen of the game in the list to see what it is made of. `05_100_result` is the Result; ours are `99_...`. What each file is: [re/UI_CATALOG.md](re/UI_CATALOG.md).
- **Use it:** click the picture and copy. A `texture` piece goes in a JSON file (§4), at the texture's own size; `new Icon(...)` goes in a picture, from the mod.

The pictures are the game's: `Build/` is not in git, and the gallery must not be sent to anyone.

What the game uses for each thing:

| For | Texture |
|---|---|
| The whole screen's blue background | `MENU_Cmn_bg_01` |
| The glow behind a title | `MENU_In_Title_00` |
| A line between parts | `MENU_In_Line_02` |
| A soft dark panel | a `box` piece (it is `MENU_In_bg_05`, already prepared), or `MENU_In_bg_00`, which fades to the right |
| The selected row | `MENU_In_Cursor_09` |
| A player's color | `MENU_FE_PlayerCollar_01` blue, `_02` green, `_03` red |

## 4. A new screen

**1. Draw it** in the editor ([UI_EDITOR.md](UI_EDITOR.md) §5): "New screen", drag the pieces in, save. It writes the file and the names as C# constants (`UI/Names/DuelNames.cs`, commit both).

```powershell
dotnet run -c Release --project Source/Nightclash.Editor
```

Give a name to every piece the mod fills, moves or hides. To see it before there is any code: F5, then `screen_show duel` in the console.

The file, `Source/Nightclash.Shared/UI/Screens/duel.json`, can also be written by hand:

```json
{
  "kind": "screen",
  "file": "99_003_duel",
  "rows": { "x": 715, "y": 600 },
  "pieces": [
    { "type": "box", "name": "Panel", "x": 610, "y": 290, "width": 700, "height": 400 },
    { "type": "texture", "name": "Line", "texture": "MENU_In_Line_02", "x": 660, "y": 385, "width": 600, "height": 20 },
    { "type": "picture", "name": "Hero", "x": 700, "y": 420, "width": 120, "height": 120 },
    { "type": "text", "name": "Title", "x": 660, "y": 320, "width": 600, "height": 56, "size": 40, "color": "#E6C874", "align": "center" },
    { "type": "text", "name": "Rival", "x": 850, "y": 455, "width": 420, "height": 44, "size": 30 }
  ]
}
```

`rows` is where the buttons go; without it, they stay in the game's side menu.

Written by hand, the names come with the game data: `dotnet run --project Source/Nightclash.Tools -- gamedata`.

**2. Fill it and open it** in the mod:

```csharp
var screen = new Screen(DuelNames.File, "DUEL") { new Button("Accept", AcceptDuel), new Button("Refuse") };
screen.Label(DuelNames.Title).Text = "DUEL";
screen.Label(DuelNames.Rival).Text = "Samuel";
screen.Picture(DuelNames.Hero).Icon = Icon.HeroPortrait(Hero.Wylder);
screen.Open();
```

**3. Press F5** and look at it in the game. The log says `[SCREEN] "DUEL" is on the screen with layout 99_003_duel`.

Rules:

- **Names** start with a capital letter and have only letters, digits and `_`, and no two are the same in a file or a group. `file` is lower case and starts with `99_` and a number no other screen has.
- **What is in front:** the last one in `pieces`.
- **To move a piece while the screen is open:** `screen.Find(name).MoveTo(x, y)`. `Find(name).X` and `.Y` are its place in the file.
- **Things that repeat** (a row per player) go in a `group` with `repeat`. The mod can move or hide a whole row: `screen.Find(ScoreboardNames.GetRow(2)).Visible = false`.
- **An animation** is an `animate` in the piece, made in the editor's timeline ([UI_EDITOR.md](UI_EDITOR.md) §5). With `"repeats": true` the game repeats it from the moment the screen opens; without it, `screen.Animation(name).Play()` plays it once. Example: `animation-test.json`.
- **A text's color does not change.** For two colors, put two texts in the same place and leave one empty ("Victory" and "Defeat").
- **A text's height** is at least its size x 1.14 + 4, or the build stops: the letters would be cut.
- **A texture** is stretched to the size in the file. A frame stretched too much gets ugly corners.
- **`opacity`** (0 to 1) makes a texture lighter. Its color cannot be changed.
- **Icons of the DLC** (the Scholar, the Undertaker) are not always in memory: the picture stays hidden.

The scoreboard is the full example: `scoreboard.json` (the drawing) and `ScoreboardMenu` (the content). It has one more part, `ResultScreenHost`, which gives the screen to the game in the place of its Result; other screens do not need it.

## 5. A text on the combat screen

The combat screen (the HUD) is one file of the game, `01_000_fe`. We add empty text fields to it, and the mod writes in them.

1. **The fields:** `UI/GameChanges/match-clock.json` has their names, places, sizes and colors, each with a black halo so it reads over a bright scene. The build adds them to the game's file.
2. **The writing:** `HudTimerRepository` (GameApi) writes them right after the game updates its HUD, only when something changed.
3. **The rule:** `HudTimerModule` (Mod) decides what to show and when.

To change the clock, open `match-clock` in the editor and drag it: the game's HUD is behind it ([UI_EDITOR.md](UI_EDITOR.md) §5). To move or hide a piece of the game's HUD, do it there too. A new thing on the HUD needs its own file in `UI/GameChanges` (several files can change the same screen of the game), a model with its content and a module; today `HudTimerRepository` writes only the clock, so it must be opened to more fields first.

Check that the place is free: the game puts runes, its notices and the save icon at the top right.

## 6. A big centre-screen text

"YOU DIED" and "DAY 1" are **banners**: small animations in `01_002_fe_notice`. The game shows one when an event asks for a row of its banner table. For a text of the game's own, an event with `ShowBanner(Banner.X)` is enough. For an animation of ours, as in the 3, 2, 1:

1. **The animation:** `UI/Banners/countdown.json`, changed in the editor's timeline ([UI_EDITOR.md](UI_EDITOR.md) §5), takes the place of one that the game never plays. Free ones: re/GFX_UI.md §12.
2. **The texts:** `ArenaCountdownTexts` (Tools) adds "ROUND 1" and the others to the game's texts, each with an id.
3. **The event:** `ArenaEvents.Countdown` (Tools) shows the banner and plays the sounds when a flag turns on.
4. **The rule:** `ArenaRoundModule` (Mod) points a banner row at our animation (`BannerRepository.UpdateBanner`) and turns the flag on.

## 7. When it goes wrong

| What you see | Look at |
|---|---|
| The screen closes at once, the log says `closed without a window` | The layout was not loaded: was the game data built (`Build/gamedata/menu/99_...gfx`)? |
| Error `has no part "..."` | The name in the mod is not the one in the file: use the constants of `UI/Names` |
| `gamedata failed: UI/...` | The message says the file, the piece and what is wrong with it |
| `the test TheNamesAreTheOnesOfTheFile` fails | The JSON changed and the game data was not built after it |
| A picture does not show | The icon is not in the gallery, or `Icon` was never set |
| A texture does not show | The order: something may be in front |
| `... is not the one our file was made for` | The unpacked game is another version |
