using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's own name-entry box opened on its own (no window under it), as the character-name field opens it: keyboard,
/// Steam's keyboard for a pad, and the game's word filter are the game's.
/// </summary>
public static unsafe class NameEntryRepository
{
    /// <summary>
    /// GAME THREAD. Opens the game's own name-entry box on its own (no window under it), as the character-name field opens it,
    /// with `initialText` in it and room for `maxLength` characters. The task ends once the box is gone: with what was typed (as
    /// typed, not trimmed), or null when the player cancelled; it has already ended with null when the game made no box (the log
    /// says so). Null when the game's menu controller is not there.
    /// </summary>
    public static Task<string?>? OpenNameEntryBox(string initialText, int maxLength)
    {
        const int CharacterNameOptions = 6; // the input options of the character-name field
        const int StockFieldX = 735, StockFieldY = 510; // where the game's 450 px field sits on the 1920x1080 screen
        const long MovieLayer = 0x10000000B; // layer and mode of the request, as the character-name field asks

        nint manager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MenuManager);
        nint controller = manager == 0 ? 0 : GameMemory.Read<nint>(manager + Offsets.MenuManager.Controller);
        if (controller == 0)
        {
            Log.Error("[TEXT-INPUT] no name-entry box: the game's menu controller is not there");
            return null;
        }

        var request = new NameEntryRequest(maxLength);
        nint exeBase = GameMemory.ExeBase;
        Span<byte> config = stackalloc byte[Offsets.NameEntryConfig.Size];
        config.Clear();
        Span<nint> text = stackalloc nint[8];
        text.Clear();
        Span<nint> callback = stackalloc nint[8];
        callback.Clear();

        fixed (byte* settings = config)
        fixed (nint* menuText = text, menuCallback = callback)
        fixed (char* initial = initialText)
        {
            ((delegate* unmanaged<byte*, nint>)(exeBase + Offsets.GameFunctions.InitNameEntryConfig))(settings);
            try
            {
                ((delegate* unmanaged<byte*, char*, nuint, void>)(exeBase + Offsets.GameFunctions.SetNameEntryConfigText))(settings, initial, (nuint)initialText.Length);
                *(int*)(settings + Offsets.NameEntryConfig.MaxLength) = maxLength;
                *(int*)(settings + Offsets.NameEntryConfig.InputOptions) = CharacterNameOptions;
                *(int*)(settings + Offsets.NameEntryConfig.MaxLengthAgain) = maxLength;
                *(int*)(settings + Offsets.NameEntryConfig.X) = StockFieldX;
                *(int*)(settings + Offsets.NameEntryConfig.Y) = StockFieldY;

                char empty = '\0';
                ((delegate* unmanaged<nint*, nint, char*, nint>)(exeBase + Offsets.GameFunctions.InitMenuString))(menuText + 1, *(nint*)(settings + Offsets.NameEntryConfig.FirstField), &empty);
                menuText[7] = -1;

                request.Hold();
                menuCallback[0] = NameEntryCallbackTable;
                menuCallback[1] = request.Pointer;
                menuCallback[7] = (nint)menuCallback;
                try
                {
                    // The game copies this pointer into the box's job, which outlives this call.
                    menuText[0] = request.InitialText(initialText);

                    nint* movie = stackalloc nint[2];
                    movie[0] = unchecked((nint)MovieLayer);
                    movie[1] = exeBase + Offsets.Executable.NameEntryMovie;
                    nint job = 0;
                    ((delegate* unmanaged<nint*, nint, byte*, nint*, nint*, nint*, nint>)(exeBase + Offsets.GameFunctions.CreateNameEntry))(
                        &job, controller + Offsets.MenuController.NameEntryContext, settings, movie, menuText, menuCallback);
                    if (job == 0)
                    {
                        Log.Error("[TEXT-INPUT] no name-entry box: the game did not make it");
                        return request.Typed; // the finally below lets the callback go, which ends it with null
                    }

                    nint menu = 0, parent = 0;
                    ((delegate* unmanaged<nint, nint*, nint*, nint*, nint>)(exeBase + Offsets.GameFunctions.PushMenuJob))(controller, &menu, &parent, &job);
                    if (menu != 0 && ((delegate* unmanaged<nint, int>)(exeBase + Offsets.GameFunctions.DecrementReference))(menu + 8) == 1)
                        ((delegate* unmanaged<nint, void>)(**(nint**)menu))(menu);
                    return request.Typed;
                }
                finally
                {
                    // The game normally takes the callback over; when it did not, ours is let go here.
                    if (menuCallback[7] != 0)
                        request.Release();
                }
            }
            finally
            {
                ((delegate* unmanaged<byte*, void>)(exeBase + Offsets.GameFunctions.DestroyNameEntryConfig))(settings);
            }
        }
    }

    /// <summary>
    /// The functions behind the name-entry box's std::function: copy, move, run (the player confirmed), delete. Made once.
    /// </summary>
    private static readonly nint NameEntryCallbackTable = CreateNameEntryCallbackTable();

    private static nint CreateNameEntryCallbackTable()
    {
        nint* table = (nint*)NativeMemory.AllocZeroed(6, (nuint)sizeof(nint));
        table[0] = table[1] = (nint)(delegate* unmanaged<nint*, nint*, nint*>)&CopyNameEntryCallback;
        table[2] = (nint)(delegate* unmanaged<nint*, char**, void>)&OnNameConfirmed;
        table[4] = (nint)(delegate* unmanaged<nint*, byte, void>)&DeleteNameEntryCallback;
        return (nint)table;
    }

    [UnmanagedCallersOnly]
    private static nint* CopyNameEntryCallback(nint* source, nint* destination)
    {
        NameEntryRequest.From(source[1]).Hold();
        destination[0] = source[0];
        destination[1] = source[1];
        return destination;
    }

    /// <summary>
    /// GAME THREAD, when the player confirms a name.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void OnNameConfirmed(nint* callback, char** text)
    {
        if (text == null || *text == null)
            return;
        NameEntryRequest.From(callback[1]).Confirm(*text);
    }

    [UnmanagedCallersOnly]
    private static void DeleteNameEntryCallback(nint* callback, byte _) => NameEntryRequest.From(callback[1]).Release();

    /// <summary>
    /// One open name-entry box. The game keeps copies of its callback and lets each go; the last one to go ends the task.
    /// </summary>
    private sealed class NameEntryRequest(int maxLength)
    {
        private readonly TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private GCHandle handle;
        private nint initialText;
        private int copies;
        private string? confirmed;

        public Task<string?> Typed => completion.Task;

        public nint Pointer => GCHandle.ToIntPtr(handle);

        public static NameEntryRequest From(nint pointer) => (NameEntryRequest)GCHandle.FromIntPtr(pointer).Target!;

        /// <summary>
        /// One more copy of the callback; the first one keeps this request alive for the game.
        /// </summary>
        public void Hold()
        {
            if (Interlocked.Increment(ref copies) == 1)
                handle = GCHandle.Alloc(this);
        }

        public nint InitialText(string text) => initialText = Marshal.StringToHGlobalUni(text);

        public void Confirm(char* text)
        {
            int length = 0;
            while (length <= maxLength && text[length] != '\0')
                length++;
            confirmed = new string(text, 0, length);
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref copies) != 0)
                return;

            if (initialText != 0)
                Marshal.FreeHGlobal(initialText);
            handle.Free();
            completion.TrySetResult(confirmed);
        }
    }
}
