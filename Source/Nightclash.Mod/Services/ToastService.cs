using System.Collections.Concurrent;
using Nightclash.Mod.Game;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Services;

/// <summary>
/// A line of our own text as one of the game's toasts (the messages at the bottom right).
/// The game shows a toast from a UserDispLogParam row, whose first field is the text id. For one toast we write the line over
/// one of our placeholder texts (Nightclash.Tools ToastTexts, '_' runs in CL_MenuText_dlc01), point row 6120 at it, call the
/// game's toast function on the game thread, then put the row back. Row 6120 is "Ally is showing location".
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
    /// First bytes of the toast function on game 1.03.3: a patched game would move it.
    /// </summary>
    static readonly byte[] ShowToastSignature = [0x48, 0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89];

    static readonly ConcurrentQueue<string> Lines = new();
    static long lastShownMs;
    static int nextText;

    // Found once on the game thread, then kept (the tables never move while the game runs).
    static nint[]? texts;
    static nint toastRow;

    /// <summary>
    /// Any thread. The line is shown within a few frames (after the earlier ones).
    /// </summary>
    public static void Show(string line)
    {
        Lines.Enqueue(line);
        Log.Info($"[TOAST] {line}");
    }

    /// <summary>
    /// Main loop, every tick: hands the next line to the game thread, at most one every GapMs.
    /// </summary>
    public static void Update(nint exeBase)
    {
        long now = Environment.TickCount64;
        if (Lines.IsEmpty || now - lastShownMs < GapMs || !Lines.TryDequeue(out string? line))
            return;

        lastShownMs = now;
        GameThreadService.Enqueue(() => ShowNow(exeBase, line));
    }

    /// <summary>
    /// GAME THREAD (the toast function allocates from the calling thread's heap).
    /// </summary>
    static void ShowNow(nint exeBase, string line)
    {
        try
        {
            FindTables(exeBase);
            nint text = texts![nextText];
            nextText = (nextText + 1) % TextCount;

            // The line, cut to fit the placeholder, then its terminator.
            string cut = line.Length < TextUnits ? line : line[..(TextUnits - 1)];
            for (int index = 0; index < cut.Length; index++)
                GameMemory.Write(text + index * 2, cut[index]);
            GameMemory.Write(text + cut.Length * 2, '\0');

            int textId = FirstTextId + Array.IndexOf(texts, text);
            int savedTextId = GameMemory.Read<int>(toastRow + Offsets.ToastRow.TextId);
            int savedIcon = GameMemory.Read<int>(toastRow + Offsets.ToastRow.IconId);
            GameMemory.Write(toastRow + Offsets.ToastRow.TextId, textId);
            GameMemory.Write(toastRow + Offsets.ToastRow.IconId, 0);
            try
            {
                var showToast = (delegate* unmanaged<uint, nint, byte, uint, nint, byte*, nint>)(exeBase + Offsets.GameFunctions.ShowToast);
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
    /// Finds our placeholder texts and the toast row once, and checks the toast function is where we expect it.
    /// </summary>
    static void FindTables(nint exeBase)
    {
        if (texts is not null)
            return;

        for (int index = 0; index < ShowToastSignature.Length; index++)
            if (GameMemory.Read<byte>(exeBase + Offsets.GameFunctions.ShowToast + index) != ShowToastSignature[index])
                throw new InvalidOperationException("the toast function does not match this game build");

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
