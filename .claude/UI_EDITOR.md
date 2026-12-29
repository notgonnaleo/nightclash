# The UI editor (definition)

**Status: approved by Leonardo on 2026-12-27. Stage 1 is done. Stage 2 works at the Roundtable and still needs one match (§7). Stage 3 is done. Stage 4 is done. Stage 5 works at the Roundtable; a changed 3, 2, 1 still needs one Arena round (§7).**
**Owner of:** the drag-and-drop editor for menus, HUD and animated texts: the file format, the parts, the stages, what is still open.
How to make UI today, without the editor: [UI_GUIDE.md](UI_GUIDE.md). Facts about the game's files: [re/GFX_UI.md](re/GFX_UI.md).

## 1. Goal

Make and change everything the player sees on the screen (menus, HUD, big animated texts) by dragging pieces, not by writing numbers in C#.

- **Who uses it:** Leonardo first. Anyone with the repo and the unpacked game can.
- **Claude can help:** a screen is a text file that Leonardo changes in the editor and Claude changes by hand.
- **Not its job:** behavior. When a screen opens, what a button does and which name a text shows stay in C#.

## 2. How it works

```
editor (browser)  <-->  JSON in the repo  -->  .gfx in Build/gamedata  -->  game
     drag, save           what we commit         written on F5              the mod opens and fills it
```

The JSON is the project, as in a video editor; the `.gfx` is the exported video. Nobody edits the `.gfx`, and it never goes to git.

| Part | Does | Made by |
|---|---|---|
| `Andre.SoulsFormats` (Smithbox 3.0) | reads and writes `.gfx` files | Smithbox |
| `Nightclash.Gfx` | turns our JSON into `.gfx`, and a game screen into something the editor can draw | us |
| `Nightclash.Editor` | the page and the small local server that opens and saves our screens | us |
| `Nightclash.Tools` | builds the game data on F5, from the JSON | exists |
| `Nightclash.Mod` | opens the screen and fills its texts and icons by name | exists |

## 3. Folders

```
Source/
  Nightclash.Shared/UI/
    Screens/        screens of ours             scoreboard.json, room.json, animation-test.json
    Banners/        big animated texts          countdown.json, round-score.json
    GameChanges/    changes to a game screen    match-clock.json, save-icon.json, status-scoreboard.json, loadout-summary.json
    Models/         the format in C#, one file per model
    Names/          written by the build: the names of the pieces as C# constants
  Nightclash.Gfx/
    Models/         the size of a texture, a piece found in a game file
    Reading/        a game screen into pieces, for the editor
    Writing/        our JSON into a game file: screens, changes, banners
    Files/          our JSON files (where they are, reading, writing them always in the same form) and the unpacked game's screens
    Checks/         what stops the build: two pieces with one name, a texture that does not exist
  Nightclash.Tools/GameData/UiFiles.cs    reads every JSON on F5, writes the `.gfx` files and Names/
  Nightclash.Editor/
    Program.cs
    Endpoints/      open, make and save a screen; read one of the game's
    Repositories/   the screen files, the game's screens, the sizes of the textures
    wwwroot/
      index.html
      shared/       undo, fields, questions: what a future map editor would use too
      screens/      the UI editor itself
```

- **HUD has no folder of its own.** A text on the HUD is a piece added to a game screen (`01_000_fe`), the same thing as moving the save icon.
- **`Nightclash.Gfx` only knows files.** It has no page, takes no textures out of the game and does nothing with the game running. The name is the game's file extension.
- **Smithbox stays out of the mod.** Only `Nightclash.Gfx` uses it, and only the editor and the tools use `Nightclash.Gfx`.
- **The mod reads the screens too.** The files of `Screens/` are inside its dll, so it knows every piece's name and place.
- **One editor project.** Map or character editors would be new folders in it, created when they start. First see if Smithbox or DSAnimStudio already does the job.

## 4. The format

Positions are pixels of the 1920x1080 stage. A frame is 1/30 of a second, and the first one is 0. In `pieces`, what comes later is in front.
A word the format does not have stops the build, so a typo is seen at once.

### Three kinds of file

| `kind` | What it is | Its own fields |
|---|---|---|
| `screen` | a screen of ours | `file`; `rows`, where the buttons go |
| `change` | only the difference to a game screen | `file`; `original`; `change`, pieces that move; `add`, new pieces |
| `banner` | a big text, in the place of one the game never plays | `file`; `original`; `replaces`; `frames` |

`original` is the SHA-256 of the game's file: with another one the build stops, because a game patch may have moved everything.
A `banner` can only replace `TextEffect_100`, `TextEffect_6` and `TextEffect_9`, all three taken: a new one needs the place where another
clip's script stops it (re/GFX_UI.md §12).

### Pieces

| `type` | What it is | Its own fields |
|---|---|---|
| `texture` | a texture of the game | `texture`, `opacity` |
| `picture` | a place for an icon the mod chooses | |
| `text` | a text | `size`, `color`, `align`, `halo`; `text` or `sample` |
| `box` | the soft dark panel | |
| `fill` | one plain color, such as the black behind the score between rounds | `color`, `opacity` |
| `group` | pieces that go together | `pieces`, `repeat`, `exceptions` |

All have `name`, `x`, `y`, `width`, `height`, `rotation`; `x` and `y` are the top left corner. The name is how the mod finds the piece; one the mod never touches needs none.

- **`halo`** is the black shade around a text: `{ "blur": 6, "strength": 4 }` on the HUD, `{ "blur": 10, "strength": 2 }` for big texts.
- **`rotation`** is in degrees, to the right, around the middle; a text turns around the middle of its first line. `x` and `y` stay the corner it has before it is turned. A repeated group cannot be turned.
- **`box`** is only for screens of ours. A group has no size of its own.

- **`text`** is fixed and goes into the game. **`sample`** shows only in the editor, for a text the mod writes ("Samuel", "1:24").
- **`hidden`** also counts only in the editor, for pieces in the same place, such as "Victory" and "Defeat".

### Example: a repeated row

The scoreboard draws its row once and repeats it:

```json
{
  "type": "group", "name": "Row", "x": 240, "y": 246,
  "repeat": { "count": 6, "y": 94 },
  "exceptions": [ { "copy": 0, "piece": "Place", "color": "#E6C874" } ],
  "pieces": [
    { "type": "picture", "name": "Hero", "x": 104, "y": 2, "width": 82, "height": 82 },
    { "type": "text", "name": "Place", "x": 36, "y": 17, "width": 60, "height": 54, "size": 36, "color": "#A9B3C3", "align": "center" }
  ]
}
```

- **`repeat`**: 6 copies, each 94 pixels lower. Changing one changes all.
- The mod moves or hides a copy whole, such as for the gap between two teams.
- **`exceptions`**: what is different in one copy, here the winner's place in gold.
- The mod sees the group and the piece as a path: `Row0/Hero`. A place inside a group counts from the group's corner.

### Example: a change in a game screen

```json
{ "kind": "change", "file": "01_002_fe_saveicon", "original": "A5AC4EF8...", "change": [ { "piece": "AutoSaveIcon", "y": 182 } ] }
```

- A piece inside others is a path, as the game writes it: `ItemList/ItemList/Item_0_0/Level`. One without a name is its depth: `[18]`.
- A change can set `x`, `y`, `scaleX` and `scaleY`, or `"hidden": true`. What it does not say stays as the game has it.
- `hidden` in a change hides the piece **in the game** (it becomes transparent in every frame). A piece that cuts others (a mask) cannot be hidden.
- `x` and `y` are the piece's own corner or middle, as the game has it, inside the piece it is in. For a piece that moves, they are its place at rest: its whole way moves with it.
- A piece the game uses in several places is one: a change to `Item_0_0/Cursor` counts for every row.
- `add` can say `"parent"`, the piece the new ones go in, as the kills and deaths in each player's row of the Status page.
- Several files can change the same screen. Two that change the same thing of the same piece stop the build.

### Example: an animation

```json
{ "type": "text", "text": "3", "x": 0, "y": 205, "width": 1920, "height": 600, "size": 400, "color": "#F4EEDD", "align": "center",
  "halo": { "blur": 10, "strength": 2 },
  "animate": {
    "scale":   [ { "frame": -1, "value": 1.5 }, { "frame": 5, "value": 1, "ease": "out" } ],
    "opacity": [ { "frame": -1, "value": 0 }, { "frame": 5, "value": 1 }, { "frame": 24, "value": 1 }, { "frame": 30, "value": 0 } ]
  } }
```

- Each value has marks in time, and the build works out the frames between two marks.
- `x`, `y`, `scale`, `rotation`, `opacity` and `color` can have marks. A piece without `animate` stands still.
- `rotation` in `animate` goes on top of the piece's own.
- `color` in `animate` takes the place of the color of a text or a `fill`. On anything else it is a colored glass: `#FFFFFF` = as it is.
- In a banner a group can move, but not one piece inside it: the game would play that one by itself, over and over. On a screen of the game (`change`) every animation plays over and over.
- `x` and `y` in `animate` are how far the piece is from its place. `scale` grows from its middle; a text from the middle of its first line.
- On a screen, `"repeats": true` makes the game play it over and over from the start. Without it, the mod plays it once (`screen.Animation(name).Play()`).
- `ease`: nothing = steady, `out` = slows down at the end, `in` = starts slowly, `hold` = jumps.
- A mark may be before frame 0: the piece is then already on its way when it shows.

### Names in C#

On F5 the build also writes the names as constants (`Names/ScoreboardNames.cs`); for a repeated group they are methods, `GetRowHero(copy)`. A test checks that they are the ones of the JSON. A piece renamed in the editor and not in the mod is then an error when compiling, not a hole on the screen.

## 5. The editor

```powershell
dotnet run -c Release --project Source/Nightclash.Editor
```

In VSCode, F5 on "Nightclash.Editor" does the same, in a window of its own.
It starts the server and opens the browser; Ctrl+C or closing its window stops it. `-c Release` matters: a program that is open keeps its files locked, and the tests build the Debug ones.
The textures and the game's letters come from the gallery, so run `uigallery` once before ([UI_GUIDE.md](UI_GUIDE.md) §3). The letters need JPEXS; without it, the browser shows others.
The game's screens are read from the unpacked game, `Z:\Tools\nr-unpacked\1.03.3`; for another folder, add `-- --unpacked <folder>`.

```
+-----------+------------------------------+-------------+
| screens   |                              | properties  |
| pieces    |     the 1920x1080 stage      | of the      |
| textures  |                              | piece       |
+-----------+------------------------------+-------------+
| timeline                                               |
+--------------------------------------------------------+
```

- **Stage:** drag, resize, snap to other pieces, zoom, select several, arrow keys for one pixel.
- **Left:** the list of pieces (order, hide, lock), and the gallery of textures to drag in.
- **Right:** the numbers, color, text and sample of the selected piece.
- **Bottom:** the timeline. It opens by itself for a file with something that moves; the button "Timeline" shows or hides it.
- **Always:** undo and redo, and save with Ctrl+S. It never saves by itself.
- **A file changed outside** (Claude, git) shows by itself when nothing here is unsaved. If something is, saving asks which one stays.
- **Rotating:** the round handle above the selected piece, or the number at the right. A turned piece is resized with the numbers.
- **See it in the game:** save, F5, and `screen_show <name>` in the console opens any screen with its examples, also one the mod does not use yet.

The timeline:

- **A row for each piece that moves,** with a bar from its first mark to the last one. Drag the bar to move the whole animation in time.
- **The selected piece shows its six values.** Writing a number makes a mark at the frame that shows; the diamond next to it puts a mark in or takes it out; double click on the line puts one there.
- **A mark** is dragged to another frame. Click it to choose how the value gets there, or press Delete to take it out.
- **While the timeline is open, the stage shows one frame.** Dragging a piece that has marks for its place changes the mark of that frame; without them, the piece's own place. With the timeline closed, every piece stands in its own place.
- **Keys:** P plays and pauses, comma and full stop go one frame, Home and End to the start and the end.
- **Banners** are in the list as "Big animated texts". There is no new one: both places we can use are taken (§4). A banner has 127 frames at most.
- **Only the picture changes.** The sounds of the 3, 2, 1 and the moment the players can move again are in the code (UI_GUIDE §6), so moving the marks does not move them.

A screen of the game:

- **"Game's screens..."** lists all 106, with a search. A file of ours is made only at the first save, which asks its name. Our changes are in the list at the top.
- **What it shows:** our pieces, and below them the game's own as a tree, with a search by name, texture or text. Each piece shows as it rests, after it has faded in.
- **Two ways to hide.** The eye in the list hides a piece only here, to see what is behind it, and this PC remembers it. Delete, or "Hide it in the game", goes into the file.
- **What starts hidden here:** on the HUD, pieces the game shows only at times (the other players' tags, the boss bars); on all, the plain green and pink blocks that mark where the mouse clicks.
- **Going in:** double click goes into a piece, Esc comes out, Ctrl+click takes the smallest piece there. "Show only this" puts the rest away.
- **"+ Text inside"** adds a text that goes with a piece of the game. A piece used in several places changes in all of them, and the panel says so.
- **Some pieces cannot be changed,** and the panel says so: the pictures of a frame-by-frame animation, which the file gives no way to point at.

Rules:

- The server answers only this PC (127.0.0.1) and writes only inside `Nightclash.Shared/UI`.
- **JavaScript only draws and drags.** Reading, checking, saving and everything about `.gfx` is C#.
- Plain JavaScript files, no npm and no build step, no libraries: the stage is ordinary HTML elements. The timeline will be ours too: the ready one we found has had no release since 2024.
- The game's textures come from the gallery's folder in `Build/`, outside git.
- What the server checks before saving: names (a capital letter first, then letters, digits and `_`; no two the same), textures that exist, text boxes too low for their letters. For a change it builds the game's file with all our changes to it, so what the F5 would stop at is not saved.

**The picture is close to the game, not equal.** The letters and the glow can differ a little. In the game's screens, gradients show as one color, and blend modes and stretched frames are simpler; the texts are the examples in the file (`99`, Japanese), because the game writes the real ones. The last check is always in the game.

## 6. Why these choices

| Choice | Instead of | Because |
|---|---|---|
| JSON | C# | an editor cannot safely rewrite C# |
| JSON | the `.gfx` itself | it is binary, bad in git, and would put the game's files in the repo |
| Our editor | Smithbox 3.0's own | it moves and recolors what exists; we found no way in it to add pieces, and no timeline to edit `[SOURCE: its code, 2026-12-27]` |
| Our editor | Adobe Animate | paid, gets no new features, does not know the game's pieces |
| Web page | Avalonia or Raylib | more is ready: handles to drag and resize, and 3D for later editors |
| Plain HTML for the stage | Konva, the library planned at first | the browser already draws pictures and the game's letters, and wraps and cuts texts, so there was nothing left for it to do |
| Smithbox's library | JPEXS | see §7; JPEXS stays only for a second opinion |

Our repo and Smithbox have the same license (GPL 3), so using its code is fine.

## 7. What is proven

| Claim | Evidence |
|---|---|
| Smithbox's library writes back all 106 screens of the game and our 9 files byte by byte, in about 1 s | `[VERIFIED: test program, Smithbox 3.0.0, 2026-12-27]` |
| Moving one piece of `05_100_result` changes only that piece, of 4505 parts | `[VERIFIED: same]` |
| It can write a new animated screen from a JSON | `[VERIFIED: 3 pieces, 30 frames, drawn with JPEXS]` |
| The files made from the JSON show the same as the ones before: room, match clock, Status page, save icon, both banners in all their 125 frames (same pieces, order, colors and texts, places within 0.05 pixel) | `[VERIFIED: test program that draws both files frame by frame, 2026-12-27]` |
| The scoreboard too, with each row in its three possible places; only the side menu's background differs, off the screen in both | `[VERIFIED: same, one frame]` |
| In the animation test screen the moving text is up to half a pixel away: the old code rounded | `[VERIFIED: same]` |
| The JSON inside the mod can be read in a native build | `[VERIFIED: small native program with Nightclash.GameApi, 2026-12-27]` |
| The room, the scoreboard and the animation test work in the game; a whole row of the scoreboard moves and hides as one | `[VERIFIED: in game, testing-log/2026-12-27-screens-from-json.md]` |
| Saving a screen as it is changes no letter of its file, for all 8 | `[VERIFIED: unit test]` |
| A new screen made with the mouse becomes a file of the game, and the others stay the same | `[VERIFIED: in the browser, then the game data, 2026-12-27]` |
| Leonardo makes a new screen in the editor, with a text and a texture, and it becomes a file of the game | `[VERIFIED: leotest, 2026-12-27]` |
| A screen made in the editor works in the game | `[VERIFIED: in game, testing-log/2026-12-27-ui-editor.md]` |
| Every named piece of the game's 106 screens can be moved, stretched and hidden: 8567 pieces, read back with the right place, size and visibility | `[VERIFIED: test program, 2026-12-27]` |
| In the editor, the match clock is dragged over the real HUD, and the game's pieces are moved, resized and hidden | `[VERIFIED: in the browser, 2026-12-27]` |
| A game screen changed in the editor (one piece moved, one hidden, a text inside another) becomes a file of the game with only that different | `[VERIFIED: the pause menu, both files compared frame by frame, 2026-12-27]` |
| The same in the game: the tabs of the pause menu, dragged to the bottom, are there | `[VERIFIED: in game, testing-log/2026-12-27-ui-editor-game-screens.md]` |
| A frame in the editor is the frame of the game's file: place, size, turn, color and opacity, for a text, a group and a color, in 10 frames | `[VERIFIED: the numbers of both compared, at most 0.03 pixel away, 2026-12-27]` |
| The 3, 2, 1 is opened, changed with the mouse and saved | `[VERIFIED: in the browser, 2026-12-27]` |
| An animation changed in the timeline works in the game: a text that turns, in the color of its mark | `[VERIFIED: in game, testing-log/2026-12-27-ui-editor-timeline.md]` |
| A color that changes from one mark to the next, and a changed 3, 2, 1, seen in the game | not tested yet; the second needs an Arena round |
| The match clock, the save icon, the Status page and the two banners work in the game | not tested yet: needs a match |
| JPEXS is no base: 4 of 4 screens came back slightly different, and the HUD took 26 s to read | `[VERIFIED: ffdec 26.4.0]` |
| JPEXS is no preview: it does not draw a picture placed straight on the stage | `[VERIFIED: same]` |
| An animation of ours plays in a banner | `[VERIFIED: in game, the Arena countdown]` |
| An animation of ours plays inside a `Screen` | `[VERIFIED: in game, testing-log/2026-12-27-screen-animations.md]` |
| The mod can start an animation when it wants (someone dies, a point is scored) | `[VERIFIED: same]` |
| The mod can move a piece while the game runs | `[VERIFIED: same]` |
| Smithbox 3.0 builds the same game data as 2.2.6: all 32 files and the walkable grid of the island | `[VERIFIED: compared byte by byte, 2026-12-27]` |

## 8. Stages

Each one is useful by itself, so we can stop after any of them.

**1. Animation test in the game (done 2026-12-27).** A test screen with one animation that plays when it opens and one the mod starts with a button.
Done = Leonardo sees both. If only the first works, the timeline is for animations that play by themselves, and the rest of the plan stays the same.

**2. The base (written 2026-12-27; a match in the game is still to be tested).** Smithbox 3.0, `Nightclash.Gfx`, the format, and what exists today turned into JSON: room, scoreboard, match clock, Status page, save icon, the two banners.
Done = the new files have the same pieces, places, colors and frames as today's (the scoreboard's rows once each, moved by the mod), checked by a test, and one match in the game looks the same.
The five patch classes that repeated the `.gfx` code are gone.

**3. The editor for screens (done 2026-12-27).** Everything of §5 without the timeline, rotation and the game's screens.
Done = Leonardo makes a new screen from nothing and sees it in the game without writing a position.

**4. HUD and the game's screens (done 2026-12-27).** Open any of the 106, move or hide its pieces, add ours. The editor shows every piece of the file, also the ones the game shows only at times, so it needs hiding and searching.
Done = the match clock moves by dragging it over the real HUD.

**5. Timeline (written 2026-12-27; the 3, 2, 1 is still to be seen in a round).** Marks, rotation, color, easing, play and pause, banners.
Done = the 3, 2, 1 is changed in the editor and plays in the game.

**Later, not planned:**

- See a change with the game open. `gfx-reloader` (MIT) does it for Elden Ring; Nightreign would need its own addresses.
- Masks, blend modes and filters other than the halo. The game's own are kept, but cannot be edited.
- Map, character and cutscene editors, maybe driving Smithbox from our page.

## 9. Limits

- At most 20 buttons in a screen, in one column, as today.
- The mod can move, show and hide a piece while the game runs, but not turn it. Its color changes only in an animation.
- Only textures that are always in memory. A picture of our own in the middle of a screen is possible in the format of the file, but is not in the plan.
- After a game patch, `change` and `banner` files stop the build until someone checks them, as the patches do today.

## 10. Decided (Leonardo, 2026-12-27)

1. The HUD comes before the timeline.
2. The first version of the editor does what §5 says.
3. Stage 2 replaces all the C# layouts at once, so there is one way only.
