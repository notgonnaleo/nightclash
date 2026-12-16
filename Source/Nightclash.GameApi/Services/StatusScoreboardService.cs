using System.Runtime.InteropServices;
using System.Text;
using Nightclash.GameApi.Game;
using Nightclash.Shared;

namespace Nightclash.GameApi.Services;

/// <summary>
/// One player's line on the scoreboard. Handle = the character handle the game's Status page keeps for that row.
/// </summary>
public readonly record struct StatusScoreRow(ulong Handle, int Kills, int Deaths, string Note, bool IsRival);

/// <summary>
/// The K/D scoreboard in the pause menu's Status page (SCOREBOARD.md §10). In a match:
/// - each player row shows kills and deaths in the fields the game data added to the row's Level clip (StatusScoreboardLayout) and a
///   note under the name; the game's level and platform id are hidden. The game fills a row with RowFill (item, row view); that call
///   is pointed at RowFill here, which lets the game fill the row, then writes ours through the Level part the row view holds.
/// - the right panel and the equipment list never show a rival: the two lookups that pick whose stats they show answer with
///   the local player when the selected row is a rival.
/// Outside a match nothing changes (the added fields stay empty). The hooks run on the game thread while the page is open.
/// </summary>
public static unsafe class StatusScoreboardService
{
    sealed record Snapshot(bool Active, ulong LocalHandle, StatusScoreRow[] Rows);

    // Written by the main loop, read by the hooks: replaced whole, never changed in place.
    static volatile Snapshot snapshot = new(false, 0, []);

    static nint rowFill, findByHandle;
    static bool installTried;
    static int rowsFilled;
    static int rowCallsLogged; // diagnostics: the first rows the game fills in each match are logged

    /// <summary>More than the game's part object (0x60 bytes).</summary>
    const int PartBuffer = 0x100;

    // Parts of the Level clip: ours, then the game's level text and its "Lv." label. ASCII, zero-terminated: the game takes the
    // path as a format string.
    static readonly byte[][] PartPaths = [.. new[]
    {
        StatusScoreboardLayout.KillsValue, StatusScoreboardLayout.KillsLabel, StatusScoreboardLayout.DeathsValue,
        StatusScoreboardLayout.DeathsLabel, StatusScoreboardLayout.Note, "Value_1", "Text_0",
    }.Select(name => Encoding.ASCII.GetBytes(name + '\0'))];
    const int Kills = 0, KillsLabel = 1, Deaths = 2, DeathsLabel = 3, Note = 4, LevelValue = 5, LevelLabel = 6;

    /// <summary>
    /// Main loop, once. A part that fails is logged and left vanilla.
    /// </summary>
    public static void Install()
    {
        if (installTried)
            return;
        installTried = true;

        Repositories.WindowPartRepository.EnsureGameFunctions();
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
    /// Main loop: the scoreboard as it is now, or inactive (outside a match).
    /// </summary>
    public static void Publish(bool active, ulong localHandle, StatusScoreRow[] rows)
    {
        Snapshot current = snapshot;
        if (current.Active == active && current.LocalHandle == localHandle && current.Rows.AsSpan().SequenceEqual(rows))
            return;
        snapshot = new Snapshot(active, localHandle, rows);
        if (current.Active != active)
            rowCallsLogged = 0;
        if (current.Active != active || !current.Rows.Select(row => row.Handle).SequenceEqual(rows.Select(row => row.Handle)))
            Log.Info($"[SCOREBOARD] Status page scoreboard {(active ? "on" : "off")}: local 0x{localHandle:X}, players " +
                     string.Join(", ", rows.Select(row => $"0x{row.Handle:X}{(row.IsRival ? " rival" : "")}")));
    }

    public static string Describe()
    {
        Snapshot current = snapshot;
        return $"Status page: {(current.Active ? "on" : "off")}, {rowsFilled} row(s) filled with scores; " +
               string.Join(", ", current.Rows.Select(row => $"0x{row.Handle:X} {row.Kills}/{row.Deaths}{(row.IsRival ? " rival" : "")}{(row.Note.Length > 0 ? $" ({row.Note})" : "")}"));
    }

    static StatusScoreRow? RowOf(Snapshot current, ulong handle)
    {
        foreach (StatusScoreRow row in current.Rows)
            if (row.Handle == handle)
                return row;
        return null;
    }

    [UnmanagedCallersOnly]
    static nint FillRow(nint item, nint rowView)
    {
        nint result = ((delegate* unmanaged<nint, nint, nint>)rowFill)(item, rowView);
        try
        {
            Snapshot current = snapshot;
            if (!current.Active)
                return result;
            ulong handle = *(ulong*)(item + Offsets.StatusPage.ItemHandle);
            StatusScoreRow? found = RowOf(current, handle);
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

    static void WriteRow(nint rowView, StatusScoreRow row)
    {
        nint level = rowView + Offsets.StatusPage.RowLevel + Offsets.StatusPage.ComponentPart;
        byte* parts = stackalloc byte[PartBuffer * PartPaths.Length];
        new Span<byte>(parts, PartBuffer * PartPaths.Length).Clear();
        var find = (delegate* unmanaged<nint, byte*, byte*, byte*>)(GameMemory.ExeBase + Offsets.GameFunctions.FindWindowPart);
        for (int index = 0; index < PartPaths.Length; index++)
            fixed (byte* path = PartPaths[index])
                find(level, parts + index * PartBuffer, path);

        SetText(parts + Kills * PartBuffer, row.Kills.ToString());
        SetText(parts + KillsLabel * PartBuffer, row.Kills == 1 ? "kill" : "kills");
        SetText(parts + Deaths * PartBuffer, row.Deaths.ToString());
        SetText(parts + DeathsLabel * PartBuffer, row.Deaths == 1 ? "death" : "deaths");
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
    /// The detail panel's and the equipment list's lookup: a rival is answered with the local player.
    /// </summary>
    [UnmanagedCallersOnly]
    static nint FindShownCharacter(nint worldCharacters, ulong* handle)
    {
        var find = (delegate* unmanaged<nint, ulong*, nint>)findByHandle;
        Snapshot current = snapshot;
        ulong local = current.LocalHandle;
        if (current.Active && local != 0 && RowOf(current, *handle) is { IsRival: true })
            return find(worldCharacters, &local);
        return find(worldCharacters, handle);
    }

    static void SetText(byte* part, string text)
    {
        fixed (char* line = text)
            ((delegate* unmanaged<byte*, char*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartText))(part + Offsets.WindowPart.TextTarget, line);
    }

    static void SetVisible(byte* part, bool visible) =>
        ((delegate* unmanaged<byte*, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.SetPartVisible))(part, visible ? (byte)1 : (byte)0);
}
