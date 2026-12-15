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
    /// The layout file the box needs in memory before Open (LayoutRepository).
    /// </summary>
    public const string Layout = "02_990_TextInput";

    /// <summary>
    /// What the box accepts, as the game makes it.
    /// </summary>
    public const int MaxLength = 16;

    /// <summary>
    /// A C++ std::function: 0x40 bytes, the last 8 point at what it runs.
    /// </summary>
    const int CallbackSize = 0x40, CallbackTarget = 0x38;

    static readonly (int Function, byte[] FirstBytes)[] Signatures =
    [
        (Offsets.GameFunctions.CreateTextInput, [0xE9, 0xEC, 0xC4, 0x24, 0x05]),
        (Offsets.GameFunctions.QueueWindowJob, [0xE9, 0xF0, 0xA2, 0xC4, 0xFF]),
        (Offsets.GameFunctions.IsWindowQueueEmpty, [0x48, 0x83, 0x79, 0x30, 0x00, 0x75, 0x09, 0x48, 0x83, 0x39, 0x00, 0x75, 0x03, 0xB0, 0x01, 0xC3]),
    ];

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Position(int X, int Y);

    static nint target; // what the callback points at, made once and never freed: the game may hold it longer than the box lives
    static char* startText;
    static string? typed; // game thread

    /// <summary>
    /// Throws when the functions are not the ones of game 1.03.3.
    /// </summary>
    public static void EnsureGameFunctions() => MenuRepository.Ensure(Signatures);

    /// <summary>
    /// Whether nothing runs on top of the window: no typing box, no question.
    /// </summary>
    public static bool IsIdle(nint window) =>
        ((delegate* unmanaged<nint, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.IsWindowQueueEmpty))(window + Offsets.MenuWindow.JobQueue) != 0;

    /// <summary>
    /// Opens the box with its top left corner at that pixel of the 1920x1080 stage. The window takes no input until it is gone
    /// (IsIdle); then TakeText has the answer.
    /// </summary>
    public static void Open(nint window, string text, int x, int y)
    {
        if (target == 0)
            MakeTarget();
        int length = Math.Min(text.Length, MaxLength);
        text.AsSpan(0, length).CopyTo(new Span<char>(startText, MaxLength));
        startText[length] = '\0';

        byte* callback = stackalloc byte[CallbackSize];
        new Span<byte>(callback, CallbackSize).Clear();
        *(nint*)(callback + CallbackTarget) = target;
        Position position = new(x, y);
        typed = null;

        nint job = 0;
        ((delegate* unmanaged<nint*, nint, char*, Position*, byte*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.CreateTextInput))(
            &job, window + Offsets.MenuWindow.Components, startText, &position, callback);
        if (job == 0)
            throw new InvalidOperationException("the game did not make the typing box");
        ((delegate* unmanaged<nint, nint*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.QueueWindowJob))(window + Offsets.MenuWindow.JobQueue, &job); // it takes our reference
    }

    /// <summary>
    /// What was typed in the box that just closed. Null when the player cancelled or left it empty.
    /// </summary>
    public static string? TakeText()
    {
        string? text = typed;
        typed = null;
        return text;
    }

    /// <summary>
    /// The object behind a std::function is a table of six functions: copy, move, run, type, delete, get. Ours holds nothing, so
    /// one object serves every copy.
    /// </summary>
    static void MakeTarget()
    {
        startText = (char*)NativeMemory.AllocZeroed(MaxLength + 1, sizeof(char));
        nint* table = (nint*)NativeMemory.Alloc(6, (nuint)sizeof(nint));
        table[0] = table[1] = (nint)(delegate* unmanaged<nint, nint, nint>)&Same;
        table[2] = (nint)(delegate* unmanaged<nint, nint*, void>)&OnTyped;
        table[3] = table[5] = (nint)(delegate* unmanaged<nint, nint>)&Nothing;
        table[4] = (nint)(delegate* unmanaged<nint, byte, void>)&Keep;
        nint* made = (nint*)NativeMemory.AllocZeroed(2, (nuint)sizeof(nint));
        made[0] = (nint)table;
        target = (nint)made;
    }

    [UnmanagedCallersOnly]
    static nint Same(nint self, nint where) => self;

    [UnmanagedCallersOnly]
    static nint Nothing(nint self) => 0;

    [UnmanagedCallersOnly]
    static void Keep(nint self, byte free) { }

    /// <summary>
    /// GAME THREAD, when the player confirms. The text is a pointer to characters, or null and then the game's string object.
    /// </summary>
    [UnmanagedCallersOnly]
    static void OnTyped(nint self, nint* text)
    {
        char* units = (char*)(text[0] != 0 ? text[0] : text[2]);
        if (units is null)
            return;
        int length = 0;
        while (length < MaxLength && units[length] != '\0')
            length++;
        typed = new string(units, 0, length);
    }
}
