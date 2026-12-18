using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's toasts (the messages at the bottom right). A toast is a row of the game's toast table (UserDispLogParam) whose
/// first field is the id of the text it shows; a negative id makes the game skip that toast.
///
/// Our own lines (ShowToast): we write the line over one of our placeholder texts (Nightclash.Tools ToastTexts, '_' runs in
/// CL_MenuText_dlc01), point row 6120 ("Ally is showing location") at it, call the game's toast function on the game thread,
/// then put the row back. The toast is UI, so it is shown from inside the menu system's own update: the game's only call of that
/// update (Offsets.CallSites.FeUpdate) is pointed at OnFeUpdate, which shows the next waiting line and then runs the update.
/// Shown from the per-frame instance update (GameThread) instead, every killfeed toast hitched the game (2026-12-11).
/// The placeholders and the row are found on the mod thread, so the game thread only writes the text and calls the game.
/// </summary>
public static unsafe class ToastRepository
{
    /// <summary>
    /// A text id the game shows nothing for (UpdateToastShown, FindToastTexts).
    /// </summary>
    private const int NoText = -1;

    /// <summary>
    /// The row our own lines are shown from ("Ally is showing location"), and its own text in game 1.03.3.
    /// </summary>
    private const uint OwnLineRow = 6120;
    private const int OwnLineRowText = 337750;

    /// <summary>
    /// Our placeholder texts (they must match Nightclash.Tools ToastTexts): one per toast that can be on screen at once, because
    /// the game may read a text until its toast is gone.
    /// </summary>
    private const int FirstTextId = 99100110;
    private const int TextCount = 8;

    private static int toastTableIndex = -1; // -1 = not found yet

    private static readonly ConcurrentQueue<(string Line, long QueuedMs)> Lines = new();
    private static bool hooked;
    private static delegate* unmanaged<nint, float, nint, nint, nint> originalFeUpdate;
    private static long lastShownMs;
    private static int nextText;
    private static long lastFindMs;
    private static string lastFindError = "";

    // Found once on the mod thread, then kept (the tables never move while the game runs). Read by the game thread.
    private static volatile nint[]? texts;
    private static nint ownLineRow;

    /// <summary>
    /// Turns one of the game's toasts off (its row points at no text) or back on (its own text, `vanillaTextId`). A row that holds
    /// any other text is left alone (something else changed it). False when the toast table or the row is not there.
    /// </summary>
    public static bool UpdateToastShown(uint toastRow, int vanillaTextId, bool shown)
    {
        nint row = GetToastRowAddress(toastRow);
        if (row == 0)
            return false;

        int text = GameMemory.Read<int>(row + Offsets.ToastRow.TextId);
        if (text == vanillaTextId || text == NoText)
            GameMemory.Write(row + Offsets.ToastRow.TextId, shown ? vanillaTextId : NoText);
        return true;
    }

    /// <summary>
    /// Startup: checks the toast function and hooks the menu update's call. Throws when the game does not match (no toasts).
    /// </summary>
    public static void InstallToastHook()
    {
        byte[] showToastSignature = [0x48, 0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89]; // first bytes on game 1.03.3: a patched game would move it

        if (hooked)
            return;
        for (int index = 0; index < showToastSignature.Length; index++)
            if (GameMemory.Read<byte>(GameMemory.ExeBase + Offsets.GameFunctions.ShowToast + index) != showToastSignature[index])
                throw new InvalidOperationException("the toast function does not match this game build");

        nint callee = GameMemory.ExeBase + Offsets.GameFunctions.FeUpdate;
        originalFeUpdate = (delegate* unmanaged<nint, float, nint, nint, nint>)callee;
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.FeUpdate, callee,
            (nint)(delegate* unmanaged<nint, float, nint, nint, nint>)&OnFeUpdate);
        hooked = true;
        Log.Info($"[TOAST] hooked the menu update's call at exe+0x{Offsets.CallSites.FeUpdate:X}: toasts are shown from the menu system's update");
    }

    /// <summary>
    /// Any thread. Shows our own line as a toast within a few frames (after the earlier ones).
    /// </summary>
    public static void ShowToast(string line)
    {
        Lines.Enqueue((line, Environment.TickCount64));
        Log.Info($"[TOAST] {line}");
    }

    /// <summary>
    /// Main loop, every tick: finds the placeholders and the row once (reads only), and drops lines that waited too long for them.
    /// </summary>
    public static void UpdateWaitingToasts()
    {
        const long GiveUpMs = 60_000; // a line waits this long at most (the params load after the title screen); then it is dropped
        const long FindEveryMs = 1_000; // while they are not found, the search runs again this often

        if (!hooked || texts is not null || Lines.IsEmpty)
            return;

        long now = Environment.TickCount64;
        if (now - lastFindMs < FindEveryMs)
            return;
        lastFindMs = now;

        string? error;
        try
        {
            error = FindToastTexts();
        }
        catch (InvalidOperationException readError)
        {
            error = readError.Message; // a read of the game's memory failed while it loads
        }

        if (error is not null)
        {
            if (error != lastFindError)
                Log.Error($"[TOAST] tables not found yet: {error}");
            lastFindError = error;
            while (texts is null && Lines.TryPeek(out var first) && now - first.QueuedMs > GiveUpMs && Lines.TryDequeue(out var dropped))
                Log.Error($"[TOAST] no toast table found; line dropped: {dropped.Line}");
        }
    }

    /// <summary>
    /// Where a row of the toast table is, 0 when the table or the row is not there. The table is found by a row whose text is
    /// known (row 6100 shows text 337740 in game 1.03.3), and kept once found.
    /// </summary>
    internal static nint GetToastRowAddress(uint toastRow)
    {
        const uint KnownRow = 6100;
        const int KnownRowText = 337740;

        if (toastTableIndex < 0)
            toastTableIndex = ParamRepository.FindParamIndex(KnownRow, KnownRowText);
        return toastTableIndex < 0 ? 0 : ParamRepository.GetRowAddress(toastTableIndex, toastRow);
    }

    /// <summary>
    /// Mod thread: finds our placeholder texts and the row our lines are shown from. Null when found, else why not.
    /// </summary>
    private static string? FindToastTexts()
    {
        nint row = GetToastRowAddress(OwnLineRow);
        if (row == 0 || GameMemory.Read<int>(row + Offsets.ToastRow.TextId) is not OwnLineRowText and not NoText) // NoText: RivalHudModule turned that toast off
            return $"toast row {OwnLineRow} not found";

        var found = new nint[TextCount];
        for (int index = 0; index < TextCount; index++)
        {
            nint text = TextRepository.GetTextAddress(FirstTextId + index);
            if (text == 0 || GameMemory.Read<char>(text) != '_')
                return $"placeholder text {FirstTextId + index} not found";
            found[index] = text;
        }

        ownLineRow = row;
        texts = found;
        Log.Info($"[TOAST] ready: toast row in param {toastTableIndex}, {TextCount} placeholder texts found");
        return null;
    }

    /// <summary>
    /// GAME THREAD, once a frame (the menu system's update): the next waiting line, then the update with its own arguments.
    /// The callee's second argument is the float in xmm1, so rdx is not passed on (the callee does not read it).
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint OnFeUpdate(nint feManager, float deltaTime, nint argument3, nint argument4)
    {
        const long GapMs = 400; // two toasts at least this far apart, so they stack instead of one replacing the other

        if (texts is not null && !Lines.IsEmpty)
        {
            long now = Environment.TickCount64;
            if (now - lastShownMs >= GapMs && Lines.TryDequeue(out var next))
            {
                lastShownMs = now;
                ShowLineNow(next.Line);
            }
        }
        return originalFeUpdate(feManager, deltaTime, argument3, argument4);
    }

    /// <summary>
    /// GAME THREAD (the toast function allocates from the calling thread's heap). Never throws: a line that cannot be shown is
    /// logged.
    /// </summary>
    private static void ShowLineNow(string line)
    {
        const int TextUnits = 120; // UTF-16 units of a placeholder, the terminator included

        try
        {
            nint[] found = texts!;
            int index = nextText;
            nextText = (nextText + 1) % TextCount;

            // The line, cut to fit the placeholder, then its terminator: one write.
            int length = Math.Min(line.Length, TextUnits - 1);
            Span<char> units = stackalloc char[TextUnits];
            line.AsSpan(0, length).CopyTo(units);
            units[length] = '\0';
            if (!GameMemory.TryWriteBytes(found[index], MemoryMarshal.AsBytes(units[..(length + 1)])))
            {
                Log.Error($"[TOAST] not shown: the placeholder text cannot be written: {line}");
                return;
            }

            int savedTextId = GameMemory.Read<int>(ownLineRow + Offsets.ToastRow.TextId);
            int savedIcon = GameMemory.Read<int>(ownLineRow + Offsets.ToastRow.IconId);
            GameMemory.Write(ownLineRow + Offsets.ToastRow.TextId, FirstTextId + index);
            GameMemory.Write(ownLineRow + Offsets.ToastRow.IconId, 0);
            try
            {
                var showToast = (delegate* unmanaged<uint, nint, byte, uint, nint, byte*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.ShowToast);
                byte* unused = stackalloc byte[16];
                showToast(OwnLineRow, 0, 0, 0, 0, unused);
            }
            finally
            {
                GameMemory.Write(ownLineRow + Offsets.ToastRow.TextId, savedTextId);
                GameMemory.Write(ownLineRow + Offsets.ToastRow.IconId, savedIcon);
            }
        }
        catch (Exception error)
        {
            Log.Error($"[TOAST] not shown: {error.Message}: {line}");
        }
    }
}
