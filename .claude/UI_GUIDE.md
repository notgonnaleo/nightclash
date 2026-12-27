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
| **The drawing:** pieces, places, textures, names | when the game data is built (F5 does it) | `Nightclash.Shared` describes it, `Nightclash.Tools` writes the `.gfx` into `Build/gamedata/menu` |
| **The content:** texts, icons, what is hidden | while the game runs | `Nightclash.Mod` decides it, `Nightclash.GameApi` writes it in the game |

The name of a piece is what joins the two.

## 2. Which one do I need?

| I want | Use | Example to copy |
|---|---|---|
| Only a list of options | `Menu`, no drawing at all | `CustomRoomMenu` |
| A screen with my own look | `Screen` with a `ScreenLayout` (§4) | the scoreboard |
| Something always visible in combat | a text field added to the HUD (§5) | the match clock |
| A big text that shows and goes away | a banner (§6) | the Arena's 3, 2, 1 |

## 3. Pick the pieces: the gallery

```powershell
dotnet run --project Source/Nightclash.Tools -- uigallery
```

It writes `Build/ui-gallery/index.html` in a few seconds; open it in the browser. It has every texture that is always in memory, with its size. Run it again only after a game patch or a new screen of ours.

- **Find by look:** the groups at the top. Change the color behind the pictures: a white glow does not show on a light one.
- **Find by screen:** pick a screen of the game in the list to see what it is made of. `05_100_result` is the Result; ours are `99_...`. What each file is: [re/UI_CATALOG.md](re/UI_CATALOG.md).
- **Use it:** click the picture and copy the line of code. `new MenuTexture(...)` goes in a layout (§4); `new Icon(...)` goes in a picture, from the mod.

The pictures are the game's: `Build/` is not in git, and the gallery must not be sent to anyone.

What the game uses for each thing:

| For | Texture |
|---|---|
| The whole screen's blue background | `MENU_Cmn_bg_01` |
| The glow behind a title | `MENU_In_Title_00` |
| A line between parts | `MENU_In_Line_02` |
| A soft dark panel | a `BoxShape` (it is `MENU_In_bg_05`, already prepared), or `MENU_In_bg_00`, which fades to the right |
| The selected row | `MENU_In_Cursor_09` |
| A player's color | `MENU_FE_PlayerCollar_01` blue, `_02` green, `_03` red |

## 4. A new screen

**1. Describe it** in `Source/Nightclash.Shared/ScreenLayouts.cs`, above `All`, and add it to `All`. Positions are X, Y, width and height:

```csharp
public static readonly ScreenLayout Duel = new("99_002_duel",
    Boxes: [new("Panel", 610, 290, 700, 400)],
    Pictures: [new("Hero", 700, 420, 120, 120)],
    Texts:
    [
        new("Title", 660, 320, 600, 56, 40, 0xFFE6C874, TextAlign.Center), // 40 = the letters' size
        new("Rival", 850, 455, 420, 44, 30),
    ])
{
    Textures = [new("Line", 660, 385, 600, 20, new MenuTexture("MENU_In_Line_02", 3680, 192))],
    Rows = new RowsPlace(715, 600), // where the buttons go; without it, they stay in the game's side menu
};
```

**2. Fill it and open it** in the mod:

```csharp
var screen = new Screen(ScreenLayouts.Duel, "DUEL") { new Button("Accept", AcceptDuel), new Button("Refuse") };
screen.Label("Title").Text = "DUEL";
screen.Label("Rival").Text = "Samuel";
screen.Picture("Hero").Icon = Icon.HeroPortrait(Hero.Wylder);
screen.Open();
```

**3. Press F5** and look at it in the game. The log says `[SCREEN] "DUEL" is on the screen with layout 99_002_duel`.

Rules:

- **Names** have only letters and digits, and no two are the same in a layout. The file name is lower case and starts with `99_`.
- **What is in front:** boxes, then textures, then pictures, then texts. In each list, the last one is in front.
- **To move a piece while the screen is open:** `screen.Find("name").MoveTo(x, y)`.
- **Animated texts** go in the layout's `Animations`. With `PlaysByItself` the game repeats it from the moment the screen opens; without it, `screen.Animation("name").Play()` plays it once. Example: `ScreenLayouts.AnimationTest`.
- **A text's color does not change.** For two colors, put two texts in the same place and leave one empty ("Victory" and "Defeat").
- **A text's height** is at least its size x 1.2 + 4, or it is cut.
- **A texture's size** in `new MenuTexture(...)` is the gallery's, always. The size on the screen is the shape's own. A frame stretched too much gets ugly corners.
- **`Opacity`** (0 to 1) makes a texture lighter. Its color cannot be changed.
- **Icons of the DLC** (the Scholar, the Undertaker) are not always in memory: the picture stays hidden.

The scoreboard is the full example: `ScreenLayouts.GetScoreboard` (the drawing) and `ScoreboardMenu` (the content). It has one more part, `ResultScreenHost`, which gives the screen to the game in the place of its Result; other screens do not need it.

## 5. A text on the combat screen

The combat screen (the HUD) is one file of the game, `01_000_fe`. We add empty text fields to it, and the mod writes in them.

1. **The fields:** `HudTimerLayout` (Shared) has their names, places, sizes and colors.
2. **The drawing:** `HudTimerPatch` (Tools) adds them to the game's file, each with a black halo so it reads over a bright scene.
3. **The writing:** `HudTimerRepository` (GameApi) writes them right after the game updates its HUD, only when something changed.
4. **The rule:** `HudTimerModule` (Mod) decides what to show and when.

To change the clock, change the fields in 1. A new thing on the HUD needs its own fields, a model with its content and a module; today `HudTimerPatch` and `HudTimerRepository` know only the clock, so they must be opened to more fields first.

Check that the place is free: the game puts runes, its notices and the save icon at the top right.

## 6. A big centre-screen text

"YOU DIED" and "DAY 1" are **banners**: small animations in `01_002_fe_notice`. The game shows one when an event asks for a row of its banner table. For a text of the game's own, an event with `ShowBanner(Banner.X)` is enough. For an animation of ours, as in the 3, 2, 1:

1. **The animation:** `ArenaBannersPatch` (Tools) draws it over one that the game never plays. Free ones: re/GFX_UI.md §12.
2. **The texts:** `ArenaCountdownTexts` (Tools) adds "ROUND 1" and the others to the game's texts, each with an id.
3. **The event:** `ArenaEvents.Countdown` (Tools) shows the banner and plays the sounds when a flag turns on.
4. **The rule:** `ArenaRoundModule` (Mod) points a banner row at our animation (`BannerRepository.UpdateBanner`) and turns the flag on.

## 7. When it goes wrong

| What you see | Look at |
|---|---|
| The screen closes at once, the log says `closed without a window` | The layout was not loaded: is it in `ScreenLayouts.All`? Was the game data built (`Build/gamedata/menu/99_...gfx`)? |
| Error `has no part "..."` | The name in the mod is not the one in the layout |
| `is not a valid part name` when building the game data | A name with a space, `_` or another sign |
| A picture does not show | The icon is not in the gallery, or `Icon` was never set |
| A texture does not show | The name in `MenuTexture`: compare it with the gallery. Then the order: something may be in front |
| `... is not the one of game 1.03.3` | The unpacked game is another version |
