using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's own typing box (the one of the multiplayer password), opened on top of one of its windows: keyboard, Steam's
/// keyboard for a pad, and the game's word filter are the game's (re/GFX_UI.md §11). Everything here must run inside the
/// window's own update.
/// </summary>
internal static unsafe class TextInputRepository
{
    /// <summary>
    /// The layout file the box needs in memory before OpenTypingBox (LayoutRepository).
    /// </summary>
    public const string TypingBoxLayout = "02_990_TextInput";

    /// <summary>
    /// How many characters the box accepts, as the game makes it.
    /// </summary>
    public const int MaxTypedLength = 16;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Position(int X, int Y);

    private static nint callbackTarget; // what the box calls when the player confirms, made once and never freed: the game may hold it longer than the box lives
    private static char* startText; // the text the box opens with, kept for the game
    private static string? typed; // game thread: the last confirmed text, until TakeTypedText

    /// <summary>
    /// The game functions the typing box is opened with are the ones of game 1.03.3. False (and the log says which one) when
    /// not: then no box may be opened.
    /// </summary>
    public static bool HasKnownGameFunctions()
    {
        (int Function, byte[] FirstBytes)[] signatures =
        [
            (Offsets.GameFunctions.CreateTextInput, [0xE9, 0xEC, 0xC4, 0x24, 0x05]),
            (Offsets.GameFunctions.QueueWindowJob, [0xE9, 0xF0, 0xA2, 0xC4, 0xFF]),
            (Offsets.GameFunctions.IsWindowQueueEmpty, [0x48, 0x83, 0x79, 0x30, 0x00, 0x75, 0x09, 0x48, 0x83, 0x39, 0x00, 0x75, 0x03, 0xB0, 0x01, 0xC3]),
        ];

        foreach ((int function, byte[] firstBytes) in signatures)
            for (int index = 0; index < firstBytes.Length; index++)
                if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != firstBytes[index])
                {
                    Log.Error($"[SCREEN] exe+0x{function:X} does not match game 1.03.3: no typing box opens");
                    return false;
                }
        return true;
    }

    /// <summary>
    /// Whether nothing runs on top of the window: no typing box, no question of the game.
    /// </summary>
    public static bool IsWindowIdle(nint window) =>
        ((delegate* unmanaged<nint, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.IsWindowQueueEmpty))(window + Offsets.MenuWindow.JobQueue) != 0;

    /// <summary>
    /// Opens the box with `text` in it and its top left corner at that pixel of the 1920x1080 screen. The window takes no input
    /// until the box is gone (IsWindowIdle); then TakeTypedText has the answer. False (and the log says why) when the game did
    /// not make the box.
    /// </summary>
    public static bool OpenTypingBox(nint window, string text, int x, int y)
    {
        const int CallbackSize = 0x40, CallbackTarget = 0x38; // a C++ std::function: 0x40 bytes, the last 8 point at what it runs

        if (callbackTarget == 0)
            CreateCallbackTarget();
        int length = Math.Min(text.Length, MaxTypedLength);
        text.AsSpan(0, length).CopyTo(new Span<char>(startText, MaxTypedLength));
        startText[length] = '\0';

        byte* callback = stackalloc byte[CallbackSize];
        new Span<byte>(callback, CallbackSize).Clear();
        *(nint*)(callback + CallbackTarget) = callbackTarget;
        Position position = new(x, y);
        typed = null;

        nint job = 0;
        ((delegate* unmanaged<nint*, nint, char*, Position*, byte*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.CreateTextInput))(
            &job, window + Offsets.MenuWindow.Components, startText, &position, callback);
        if (job == 0)
        {
            Log.Error("[SCREEN] the game did not make the typing box");
            return false;
        }

        ((delegate* unmanaged<nint, nint*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.QueueWindowJob))(window + Offsets.MenuWindow.JobQueue, &job); // it takes our reference
        return true;
    }

    /// <summary>
    /// What was typed in the box that just closed. Null when the player cancelled or left it empty.
    /// </summary>
    public static string? TakeTypedText()
    {
        string? text = typed;
        typed = null;
        return text;
    }

    /// <summary>
    /// The object behind a std::function is a table of six functions: copy, move, run, type, delete, get. Ours holds nothing, so
    /// one object serves every copy.
    /// </summary>
    private static void CreateCallbackTarget()
    {
        startText = (char*)NativeMemory.AllocZeroed(MaxTypedLength + 1, sizeof(char));
        nint* table = (nint*)NativeMemory.Alloc(6, (nuint)sizeof(nint));
        table[0] = table[1] = (nint)(delegate* unmanaged<nint, nint, nint>)&ReturnSelf;
        table[2] = (nint)(delegate* unmanaged<nint, nint*, void>)&OnTyped;
        table[3] = table[5] = (nint)(delegate* unmanaged<nint, nint>)&ReturnNothing;
        table[4] = (nint)(delegate* unmanaged<nint, byte, void>)&KeepObject;
        nint* made = (nint*)NativeMemory.AllocZeroed(2, (nuint)sizeof(nint));
        made[0] = (nint)table;
        callbackTarget = (nint)made;
    }

    /// <summary>
    /// Copy and move: every copy is the same object.
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint ReturnSelf(nint self, nint where) => self;

    /// <summary>
    /// Type and get: nothing to answer.
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint ReturnNothing(nint self) => 0;

    /// <summary>
    /// Delete: the object is never freed (the game may still hold it).
    /// </summary>
    [UnmanagedCallersOnly]
    private static void KeepObject(nint self, byte free) { }

    /// <summary>
    /// GAME THREAD, when the player confirms. The text is a pointer to characters, or null and then the game's string object.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void OnTyped(nint self, nint* text)
    {
        char* units = (char*)(text[0] != 0 ? text[0] : text[2]);
        if (units is null)
            return;

        int length = 0;
        while (length < MaxTypedLength && units[length] != '\0')
            length++;
        typed = new string(units, 0, length);
    }
}
