# Code guidelines (C#)

The rules for all the code in this repository: design pattern, where code goes, naming and style.
For more about the part you are working on, see that project's own documentation (e.g. SERVER.md, LAUNCHER.md).

## Design

- We use the repository pattern and object-oriented code. Simple models and a clear data access layer make every other layer easier to manage.

## Where code goes (GameApi and Mod)

1. **GameApi = what the game can do.** Reading and changing the game, calling its functions, its hooks. No rule of our mod.
2. **Mod = our rules.** When, for whom and why something happens is decided in a Mod service or module. Mod words (kills,
   loadouts, rivals...) never go on a GameApi model.
3. **Repositories hold the methods.** Named `GetX` (read) and `UpdateX` (change), or a name that says what happens in the game
   (`ShowToast`, `DropItems`, `StartHawkRide`).
4. **A split, when a game-thread hook needs a rule.** The hook must answer the game in that same call, so the repository holds
   the hook and the Mod gives it the rule as a callback or a value it keeps up to date (`DownedRepository` + `ReviveGuardService`,
   `SideMenuRepository` + `SideMenuTitleService`).
5. **Addresses live in `Game/Offsets.cs`**, each with a comment naming the game version and the MEMORY_MAP / GFX_UI section.

## Where code goes (Web)

The site only shows things. Every access to the database is in Nightclash.Server.

| Folder | What goes there |
|---|---|
| `Factories/` | The calls to our API, one class per subject (`PlayerFactory`, `StatsFactory`) |
| `Components/` | Pieces of page used in more than one place |
| `Pages/` | The pages; the admin's are in `Pages/Admin/` |
| `Layout/` | What goes around the pages, such as the admin's sidebar |

Everything in this project reaches the player's browser: no secrets, and hiding a page protects nothing. The API checks the admin on
every route.

## Models

6. **Models are data only:** properties, no methods. A computed property (`TotalSeconds => ...`) is fine.
7. **Always the traditional form:** a property per field, `{ get; init; }` (with `required` when there is no sensible default),
   each with its own `/// <summary>`. **Never the inline form** (`record Foo(int A, int B)`), also not for records or private
   helper types.

   ```csharp
   public readonly record struct ClockTime
   {
       /// <summary>
       /// The hour, 7 to 23.
       /// </summary>
       public required int Hour { get; init; }
       ...
   }
   ```

8. **`class` by default.** A `record` only when values are compared (a list compared with the last one, a dictionary key); a
   `struct` only when it must not allocate (asked on the game thread every frame) or the game reads / writes it in place
   (with `[StructLayout(LayoutKind.Sequential)]`, fields in the game's order).
9. **One file per model class**, in `Models/`.
10. **No `nint` visible to the Mod.** A game address stays `internal` (`Character.Address`).

## Methods

11. **Null or false instead of exceptions.** A read that fails gives null, a change that fails gives false, and the log says
    why. Only startup install methods throw (ModThread catches it and turns that one feature off).
12. **Game functions run on the game thread** (`GameThread.Enqueue`, or inside a hook) and are checked first by their first bytes
    (`HasKnownGameFunctions`). Methods that must run there say `GAME THREAD` in their summary.
13. **A hook never throws** into the game's code, never takes a lock and allocates as little as it can.

## Naming and comments

14. **Names say what happens in the game.** No vague names (`Apply`, `Set`, `Capture`, `Handle`, `Process`).
15. **One word per thing, the one the code already uses.** The weapons in the hands plus the items in the quick-item slots are a
    **loadout** (`Loadout`), never a "kit", also for the starting one or the one given in the Arena (`startingLoadout`,
    `GiveArenaLoadout`). What sort of thing something is, is its **type**, never its "kind": the SQL column `type`, the JSON
    field `type`, the C# enum `<Thing>Type` and property `Type` (`combat_events.type`, `CombatEventType`). An old `Kind` is
    renamed when its file is touched.
16. **Comments use game terms, not memory terms:** "the toast's text", not "the u32 at +0x0".
17. **Constants live inside the function that uses them.** Only a constant shared by several functions stays at class level,
    with a comment.
18. **Write `private` explicitly** on private members.
19. **English only** in code, comments and docs. No mention of the old Rust code.

## Code style

20. **Plain null checks.** Write `x != null` or `x is not null` and read the value into a variable first. No property patterns (`x is { } y`,
    `x is { Flag: false }`) and no tuple assignments (`(a, b) = (1, 2)`): one plain assignment per line. Use them only when they are
    really needed, when the plain form cannot do it.
21. **`if` and `else` always in the traditional form:** braces on their own lines, even around a single line.
22. **No useless whitespace:** one space between words, no extra spaces to line up columns (in C# and in SQL).

## Settings (server, tools, bot, web app)

23. **Settings come from user secrets locally and env vars in Dokploy, not from `appsettings*.json`**, also when they are not secret
    (a folder, a limit): an env var changes without a commit or a new build. `Blobs:Directory` in code is `Blobs__Directory` in
    Dokploy. A missing needed setting fails with a message that names it. `appsettings.json` only keeps what really belongs there
    (framework defaults such as `Logging` and `AllowedHosts`).
    Server, Tools and Bot share one user secrets file (`UserSecretsId` = `nightclash`): set a value once and all of them read it.

## Files on the player's PC (launcher)

24. **What the launcher saves goes to `%LOCALAPPDATA%\Nightclash`.** In code: `Environment.SpecialFolder.LocalApplicationData`.

    | Folder | Use it for | Why |
    |---|---|---|
    | `%LOCALAPPDATA%` (Local) | our settings, the sign-in, caches | no admin needed, survives a reinstall, belongs to one Windows user on one PC |
    | `%APPDATA%` (Roaming) | nothing of ours; the game keeps its saves there | company networks can copy it to other PCs, where our folders and sign-in are wrong |
    | `Program Files`, the launcher's own folder | only the program itself | can need admin, and an update or reinstall can wipe it |
    | The game's folder | only the mod's files | an update or reinstall can wipe it |

    A secret there (a token) is encrypted with DPAPI (`ProtectedData`, `CurrentUser`), in its own file, never in a settings file.
    What each file is: `Source/Nightclash.Launcher/LAUNCHER.md`.
