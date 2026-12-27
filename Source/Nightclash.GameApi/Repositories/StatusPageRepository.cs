using System.Runtime.InteropServices;
using System.Text;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using Nightclash.Shared.UI.Names;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The pause menu's Status page (SCOREBOARD.md §10). While the Mod's rows are on:
/// - each player row shows the Mod's texts in the fields the game data added to the row's Level clip (UI/GameChanges/status-scoreboard.json) and
///   a note under the name; the game's level and platform id are hidden. The game fills a row with RowFill (item, row view); that
///   call is pointed at FillRow here, which lets the game fill the row, then writes ours through the Level part the row view holds.
/// - the right panel and the equipment list never show a row marked HideDetails: the two lookups that pick whose stats they show
///   answer with the local player for it.
/// While off nothing changes (the added fields stay empty). The hooks run on the game thread while the page is open.
/// </summary>
public static unsafe class StatusPageRepository
{
    private sealed record Shown(bool Active, ulong LocalHandle, StatusPageRow[] Rows);

    // Written by the main loop, read by the hooks: replaced whole, never changed in place.
    private static volatile Shown shown = new(false, 0, []);

    private static nint rowFill, findByHandle;
    private static bool installTried;
    private static int rowsFilled;
    private static int rowCallsLogged; // diagnostics: the first rows the game fills in each match are logged

    /// <summary>
    /// Room for the game's part object (0x60 bytes) while we hold it (WriteRow).
    /// </summary>
    private const int PartBuffer = 0x100;

    // Parts of the Level clip: ours, then the game's level text and its "Lv." label. ASCII, zero-terminated: the game takes the
    // path as a format string.
    private static readonly byte[][] PartPaths = [.. new[]
    {
        StatusScoreboardNames.NcKills, StatusScoreboardNames.NcKillsLabel, StatusScoreboardNames.NcDeaths,
        StatusScoreboardNames.NcDeathsLabel, StatusScoreboardNames.NcNote, "Value_1", "Text_0",
    }.Select(name => Encoding.ASCII.GetBytes(name + '\0'))];
    private const int Kills = 0, KillsLabel = 1, Deaths = 2, DeathsLabel = 3, Note = 4, LevelValue = 5, LevelLabel = 6; // indexes in PartPaths

    /// <summary>
    /// Main loop, once. A part that fails is logged and left vanilla. Throws when the game's part functions do not match.
    /// </summary>
    public static void InstallStatusPageHooks()
    {
        if (installTried)
            return;
        installTried = true;

        if (!WindowPartRepository.HasKnownGameFunctions())
            throw new InvalidOperationException("the window part functions do not match game 1.03.3");
        rowFill = GameMemory.ExeBase + Offsets.StatusPage.RowFill;
        findByHandle = GameMemory.ExeBase + Offsets.GameFunctions.FindCharacterByHandle;

        (string Name, int Site, nint Callee, nint Hook)[] sites =
        [
            ("rows", Offsets.StatusPage.RowFillCall, rowFill, (nint)(delegate* unmanaged<nint, nint, nint>)&FillRow),
            ("detail panel", Offsets.StatusPage.DetailFindCharacter, findByHandle, (nint)(delegate* unmanaged<nint, ulong*, nint>)&FindShownCharacter),
            ("equipment list", Offsets.StatusPage.EquipListFindCharacter, findByHandle, (nint)(delegate* unmanaged<nint, ulong*, nint>)&FindShownCharacter),
        ];
        foreach ((string name, int site, nint callee, nint hook) in sites)
        {
            try
            {
                CallSitePatcher.Redirect(GameMemory.ExeBase + site, callee, hook);
                Log.Info($"[SCOREBOARD] Status page {name} hooked at exe+0x{site:X}");
            }
            catch (Exception error)
            {
                Log.Error($"[SCOREBOARD] Status page {name} NOT hooked: {error.Message}");
            }
        }
    }

    /// <summary>
    /// Main loop: the rows to show now, or off (`active` false: the page stays the game's).
    /// </summary>
    public static void UpdateStatusRows(bool active, ulong localHandle, StatusPageRow[] rows)
    {
        Shown current = shown;
        if (current.Active == active && current.LocalHandle == localHandle && current.Rows.AsSpan().SequenceEqual(rows))
            return;
        shown = new Shown(active, localHandle, rows);
        if (current.Active != active)
            rowCallsLogged = 0;
        if (current.Active != active || !current.Rows.Select(row => row.Handle).SequenceEqual(rows.Select(row => row.Handle)))
            Log.Info($"[SCOREBOARD] Status page scoreboard {(active ? "on" : "off")}: local 0x{localHandle:X}, players " +
                     string.Join(", ", rows.Select(row => $"0x{row.Handle:X}{(row.HideDetails ? " rival" : "")}")));
    }

    /// <summary>
    /// What the page shows now, for the console.
    /// </summary>
    public static string Describe()
    {
        Shown current = shown;
        return $"Status page: {(current.Active ? "on" : "off")}, {rowsFilled} row(s) filled with scores; " +
               string.Join(", ", current.Rows.Select(row => $"0x{row.Handle:X} {row.KillsText}/{row.DeathsText}{(row.HideDetails ? " rival" : "")}{(row.Note.Length > 0 ? $" ({row.Note})" : "")}"));
    }

    private static StatusPageRow? RowOf(Shown current, ulong handle)
    {
        foreach (StatusPageRow row in current.Rows)
            if (row.Handle == handle)
                return row;
        return null;
    }

    [UnmanagedCallersOnly]
    private static nint FillRow(nint item, nint rowView)
    {
        nint result = ((delegate* unmanaged<nint, nint, nint>)rowFill)(item, rowView);
        try
        {
            Shown current = shown;
            if (!current.Active)
                return result;
            ulong handle = *(ulong*)(item + Offsets.StatusPage.ItemHandle);
            StatusPageRow? found = RowOf(current, handle);
            if (rowCallsLogged < 12)
            {
                rowCallsLogged++;
                Log.Info($"[SCOREBOARD] the game fills a Status row: handle 0x{handle:X}, {(found is null ? "no score for it" : "scored")}");
            }
            if (found is { } row)
                WriteRow(rowView, row);
        }
        catch (Exception)
        {
            // never into the game's code
        }
        return result;
    }

    private static void WriteRow(nint rowView, StatusPageRow row)
    {
        nint level = rowView + Offsets.StatusPage.RowLevel + Offsets.StatusPage.ComponentPart;
        byte* parts = stackalloc byte[PartBuffer * PartPaths.Length];
        new Span<byte>(parts, PartBuffer * PartPaths.Length).Clear();
        var find = (delegate* unmanaged<nint, byte*, byte*, byte*>)(GameMemory.ExeBase + Offsets.GameFunctions.FindWindowPart);
        for (int index = 0; index < PartPaths.Length; index++)
            fixed (byte* path = PartPaths[index])
                find(level, parts + index * PartBuffer, path);

        SetText(parts + Kills * PartBuffer, row.KillsText);
        SetText(parts + KillsLabel * PartBuffer, row.KillsLabel);
        SetText(parts + Deaths * PartBuffer, row.DeathsText);
        SetText(parts + DeathsLabel * PartBuffer, row.DeathsLabel);
        SetText(parts + Note * PartBuffer, row.Note);
        SetVisible(parts + LevelValue * PartBuffer, false);
        SetVisible(parts + LevelLabel * PartBuffer, false);
        SetVisible((byte*)(rowView + Offsets.StatusPage.RowPlatformId + Offsets.StatusPage.ComponentPart), false);

        var release = (delegate* unmanaged<byte*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ReleaseWindowPart);
        for (int index = 0; index < PartPaths.Length; index++)
            release(parts + index * PartBuffer + Offsets.WindowPart.Value);
        rowsFilled++;
    }

    /// <summary>
    /// The detail panel's and the equipment list's lookup: a row marked HideDetails is answered with the local player.
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint FindShownCharacter(nint worldCharacters, ulong* handle)
    {
        var find = (delegate* unmanaged<nint, ulong*, nint>)findByHandle;
        Shown current = shown;
        ulong local = current.LocalHandle;
        if (current.Active && local != 0 && RowOf(current, *handle) is { HideDetails: true })
            return find(worldCharacters, &local);
        return find(worldCharacters, handle);
    }

    private static void SetText(byte* part, string text)
    {
        fixed (char* line = text)
            ((delegate* unmanaged<byte*, char*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartText))(part + Offsets.WindowPart.TextTarget, line);
    }

    private static void SetVisible(byte* part, bool visible) =>
        ((delegate* unmanaged<byte*, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartVisible))(part, visible ? (byte)1 : (byte)0);
}
