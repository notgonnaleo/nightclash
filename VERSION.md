# Versions

How we number the versions of Nightclash: the mod first, then the launcher, the API and the rest.

## The number

`MAJOR.MINOR.PATCH`, with `-beta.N` at the end when it is a beta.

| Part | Goes up when | Example |
|---|---|---|
| **Patch** | Only bug fixes or balance changes | `0.5.0` → `0.5.1` |
| **Minor** | Something new for the player: a mode, a screen, a rule | `0.5.1` → `0.6.0` |
| **Major** | A big milestone that we choose | `0.9.0` → `1.0.0` |
| **`-beta.N`** | A test of the next version | `0.6.0-beta.1`, `0.6.0-beta.2` → `0.6.0` |

## Rules

- A beta has the number of the stable version it will become.

- A release with both fixes and something new is a minor.
- When a part goes up, the parts after it go back to 0.
- A published number is never used again. If a version has a bug, a new version comes out.
- Every published version has a git tag on its commit: `v0.5.0-beta.1`.
- Matchmaking only brings together players on the same version. Every new version, even a patch, makes everyone update, so put fixes
  together instead of releasing each one.

## Where we are

- The old mod stopped at `0.4.7`. `0.4.8` is the same mod, only to bring the new launcher. The C# mod starts at `0.5.0-beta.1`.
- `1.0.0` is for when the C# mod is the official one, with Battle Royale and Arena stable in real matches.

## Where versions are recorded

Every published version of the mod is a row of the `releases` table in our database: number, channel (stable or beta), date, patch
notes, the zip's hash and size, and the Seamless Co-op version it was tested with. The launcher gets all of it from the API.

- **The patch notes live in the database.** `PATCH_NOTES.txt` is only the draft of the next version: publishing copies it to the row's `notes` field.
  To fix a note after that, change the row, not the file.
- The notes are plain text, one note per line.
- The zip is not in the database: a beta's is on our server's disk, a stable's is on GitHub. The row says where.
- Rows are never deleted, so the table is the history of every version. Only the 3 newest betas keep their zip.

## What has a number

| Part | Number | Why |
|---|---|---|
| **Mod** | `0.5.0-beta.1` | The one the player picks in the launcher. Everything above is about it |
| **Launcher** | Its own, starting at `1.0.0` | It changes at a different pace, and one launcher installs every version of the mod |
| **API** | Only the `/v1` in its address | There is only one running. The commit of the deploy says which code it is |
| **Discord bot** | None | The same as the API |
| **Database** | None | Its changes are listed by date in [SERVER.md](Source/Nightclash.Server/SERVER.md) |
| **Lab and Tools** | None | Only we use them, straight from the code |

### Launcher

- `MAJOR.MINOR.PATCH`, going up by the same table as the mod, with its own betas: `1.0.0-beta.1`. A launcher that breaks stops everybody
  from playing, so a few players test it first.
- To build one: `build launcher` ([RELEASE.md](.claude/RELEASE.md) §0).
- Its git tag has another name, so it never mixes with the mod's: `launcher-v1.0.0`.
- A new mod version does not need a new launcher version, and the other way around.

### API

An old mod or launcher keeps calling the API until the player updates, so a change must never break them:

- **Adding** a route or an optional field: fine, it stays in `/v1`.
- **Removing or changing** something already in use: make the new route in `/v2`, and keep the one in `/v1` until nobody uses it.

## Making a version

1. The number: `--beta` and `--stable` work it out from the `releases` table.
   - During a beta: `0.5.0-beta.1` → `0.5.0-beta.2`, and `--stable` makes it `0.5.0`.
   - After a stable: the next patch, `0.5.1-beta.1`. For a minor or a major, write the first number by hand: `build mod 0.6.0-beta.1`.
2. Write the patch notes in `Source/Nightclash.Mod/PATCH_NOTES.txt`: one note per line, in words for the player.
3. Commit, then build the files. In VS Code, use the profile **Nightclash.Tools: build mod beta**, or run:
   ```powershell
   dotnet run --project Source/Nightclash.Tools -- build mod --beta
   ```
   They go to `Releases/mod/<version>`. What each file is: [RELEASE.md](.claude/RELEASE.md) §0.
4. Test that zip.
5. Upload the beta: the API saves the zip and adds the row to `releases`. In VS Code, use the profile **Nightclash.Tools: upload mod beta**, or run:
   ```powershell
   dotnet run --project Source/Nightclash.Tools -- upload mod --beta
   ```
6. Tag the commit and push the tag:
   ```powershell
   git tag v0.5.0-beta.1
   git push origin v0.5.0-beta.1
   ```
