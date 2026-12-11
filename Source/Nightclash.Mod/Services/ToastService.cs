using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Services;

/// <summary>
/// A line of our own text as one of the game's toasts (the messages at the bottom right).
/// The game shows a toast from a UserDispLogParam row, whose first field is the text id. For one toast we write the line over
/// one of our placeholder texts (Nightclash.Tools ToastTexts, '_' runs in CL_MenuText_dlc01), point row 6120 at it, call the
/// game's toast function on the game thread, then put the row back. Row 6120 is "Ally is showing location".
///
/// Where the toast is shown from: the toast is UI, so it runs inside the menu system's own update. The game's only call of that
/// update (Offsets.CallSites.FeUpdate) is pointed at OnFeUpdate, which shows the next waiting line and then runs the update.
/// Shown from the per-frame instance update (GameThreadService) instead, every killfeed toast hitched the game (2026-12-11).
/// The tables (row, placeholders) are found on the mod thread, so the game thread only writes the text and calls the game.
/// </summary>
public static unsafe class ToastService
{
    /// <summary>
    /// Our placeholder texts (they must match Nightclash.Tools ToastTexts): one per toast that can be on screen at once,
    /// because the game may read a text until its toast is gone.
    /// </summary>
    const int FirstTextId = 99100110;
    const int TextCount = 8;
    const int TextUnits = 120; // UTF-16 units of a placeholder, the terminator included

    /// <summary>
    /// The row the toast is shown from, and the text ids of rows 6100 / 6120 on game 1.03.3 (they find the param).
    /// </summary>
    const uint ToastRow = 6120;
    const uint KnownRow = 6100;
    const int KnownRowText = 337740;
    const int ToastRowText = 337750;

    /// <summary>
    /// Two toasts at least this far apart, so they stack instead of one replacing the other.
    /// </summary>
    const long GapMs = 400;

    /// <summary>
    /// A line waits this long at most for the tables (the params load after the title screen); then it is dropped.
    /// </summary>
    const long GiveUpMs = 60_000;

    /// <summary>
    /// While the tables are not found, the search runs again this often.
    /// </summary>
    const long FindEveryMs = 1_000;

    /// <summary>
    /// First bytes of the toast function on game 1.03.3: a patched game would move it.
    /// </summary>
    static readonly byte[] ShowToastSignature = [0x48, 0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89];

    static readonly ConcurrentQueue<(string Line, long QueuedMs)> Lines = new();
    static nint gameBase;
    static bool hooked;
    static delegate* unmanaged<nint, float, nint, nint, nint> originalFeUpdate;
    static long lastShownMs;
    static int nextText;
    static long lastFindMs;
    static string lastFindError = "";

    // Found once on the mod thread, then kept (the tables never move while the game runs). Read by the game thread.
    static volatile nint[]? texts;
    static nint toastRow;

    /// <summary>
    /// Startup: checks the toast function and hooks the menu update's call. Throws when the game does not match (no toasts).
    /// </summary>
    public static void Init(nint exeBase)
    {
        if (hooked)
            return;
        for (int index = 0; index < ShowToastSignature.Length; index++)
            if (GameMemory.Read<byte>(exeBase + Offsets.GameFunctions.ShowToast + index) != ShowToastSignature[index])
                throw new InvalidOperationException("the toast function does not match this game build");

        gameBase = exeBase;
        nint callee = exeBase + Offsets.GameFunctions.FeUpdate;
        originalFeUpdate = (delegate* unmanaged<nint, float, nint, nint, nint>)callee;
        CallSitePatcher.Redirect(exeBase, exeBase + Offsets.CallSites.FeUpdate, callee,
            (nint)(delegate* unmanaged<nint, float, nint, nint, nint>)&OnFeUpdate);
        hooked = true;
        Log.Info($"[TOAST] hooked the menu update's call at exe+0x{Offsets.CallSites.FeUpdate:X}: toasts are shown from the menu system's update");
    }

    /// <summary>
    /// Any thread. The line is shown within a few frames (after the earlier ones).
    /// </summary>
    public static void Show(string line)
    {
        Lines.Enqueue((line, Environment.TickCount64));
        Log.Info($"[TOAST] {line}");
    }

    /// <summary>
    /// Main loop, every tick: finds the tables once (reads only), and drops lines that waited too long for them.
    /// </summary>
    public static void Update(nint exeBase)
    {
        if (!hooked || texts is not null || Lines.IsEmpty)
            return;

        long now = Environment.TickCount64;
        if (now - lastFindMs < FindEveryMs)
            return;
        lastFindMs = now;
        try
        {
            FindTables(exeBase);
        }
        catch (Exception error)
        {
            if (error.Message != lastFindError)
                Log.Error($"[TOAST] tables not found yet: {error.Message}");
            lastFindError = error.Message;
            while (texts is null && Lines.TryPeek(out var first) && now - first.QueuedMs > GiveUpMs && Lines.TryDequeue(out var dropped))
                Log.Error($"[TOAST] no toast table found; line dropped: {dropped.Line}");
        }
    }

    /// <summary>
    /// GAME THREAD, once a frame (the menu system's update): the next waiting line, then the update with its own arguments.
    /// The callee's second argument is the float in xmm1, so rdx is not passed on (the callee does not read it).
    /// </summary>
    [UnmanagedCallersOnly]
    static nint OnFeUpdate(nint feManager, float deltaTime, nint argument3, nint argument4)
    {
        if (texts is not null && !Lines.IsEmpty)
        {
            long now = Environment.TickCount64;
            if (now - lastShownMs >= GapMs && Lines.TryDequeue(out var next))
            {
                lastShownMs = now;
                ShowNow(next.Line);
            }
        }
        return originalFeUpdate(feManager, deltaTime, argument3, argument4);
    }

    /// <summary>
    /// GAME THREAD (the toast function allocates from the calling thread's heap). Never throws.
    /// </summary>
    static void ShowNow(string line)
    {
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
                throw new InvalidOperationException("the placeholder text cannot be written");

            int savedTextId = GameMemory.Read<int>(toastRow + Offsets.ToastRow.TextId);
            int savedIcon = GameMemory.Read<int>(toastRow + Offsets.ToastRow.IconId);
            GameMemory.Write(toastRow + Offsets.ToastRow.TextId, FirstTextId + index);
            GameMemory.Write(toastRow + Offsets.ToastRow.IconId, 0);
            try
            {
                var showToast = (delegate* unmanaged<uint, nint, byte, uint, nint, byte*, nint>)(gameBase + Offsets.GameFunctions.ShowToast);
                byte* unused = stackalloc byte[16];
                showToast(ToastRow, 0, 0, 0, 0, unused);
            }
            finally
            {
                GameMemory.Write(toastRow + Offsets.ToastRow.TextId, savedTextId);
                GameMemory.Write(toastRow + Offsets.ToastRow.IconId, savedIcon);
            }
        }
        catch (Exception error)
        {
            Log.Error($"[TOAST] not shown: {error.Message}: {line}");
        }
    }

    /// <summary>
    /// Mod thread: finds our placeholder texts and the toast row once.
    /// </summary>
    static void FindTables(nint exeBase)
    {
        int paramIndex = ParamRepository.FindParamIndex(exeBase, KnownRow, KnownRowText);
        nint row = paramIndex < 0 ? 0 : ParamRepository.GetRow(exeBase, paramIndex, ToastRow);
        if (row == 0 || GameMemory.Read<int>(row + Offsets.ToastRow.TextId) is not ToastRowText and not -1) // -1: RivalHudModule turned that toast off
            throw new InvalidOperationException($"toast row {ToastRow} not found");

        var found = new nint[TextCount];
        for (int index = 0; index < TextCount; index++)
        {
            nint text = TextRepository.FindText(exeBase, FirstTextId + index);
            if (text == 0 || GameMemory.Read<char>(text) != '_')
                throw new InvalidOperationException($"placeholder text {FirstTextId + index} not found");
            found[index] = text;
        }

        toastRow = row;
        texts = found;
        Log.Info($"[TOAST] ready: toast row in param {paramIndex}, {TextCount} placeholder texts found");
    }
}
