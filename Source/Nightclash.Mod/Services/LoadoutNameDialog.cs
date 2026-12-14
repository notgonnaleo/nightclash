using System.Runtime.InteropServices;
using Nightclash.Mod.Game;
using Nightclash.Mod.Repositories;
using Nightclash.Shared;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Services;

/// <summary>Opens Nightreign's Scaleform text input on the game thread (1.03.3).</summary>
internal sealed unsafe class LoadoutNameDialog
{
    const int MenuManagerSlot = 0x3C149D8;
    const int CreateTextInputJob = 0x85A0E0;
    const int PushMenuJob = 0x850CA0;
    const int InitializeInput = 0xFA24C0;
    const int DestroyInput = 0xFA2500;
    const int AssignInput = 0x107ED0;
    const int InitializeMenuString = 0x110C20;
    const int DecrementReference = 0x214EB90;
    const int TextInputMovie = 0x2C435A0;

    // The game keeps copies of an inline std::function<void(wchar_t const*)>.
    static readonly nint CallbackVtable = CreateCallbackVtable();
    readonly TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    GCHandle handle;
    nint inputSeed;
    int references;
    string? acceptedName;

    internal Task<string?> Result => completion.Task;

    internal LoadoutNameDialog(nint exeBase, string? initialName) =>
        GameThreadService.Enqueue(() => Open(exeBase, initialName));

    internal void Cancel() => completion.TrySetResult(null);

    void Open(nint exeBase, string? initialName)
    {
        if (completion.Task.IsCompleted)
            return;

        try
        {
            if (!EventFlagRepository.IsOn(exeBase, GameFlags.Loadout.NameRequestActive))
            {
                Cancel();
                return;
            }

            nint manager = GameMemory.Read<nint>(exeBase + MenuManagerSlot);
            nint controller = manager == 0 ? 0 : GameMemory.Read<nint>(manager + 0xA0);
            if (controller == 0)
                throw new InvalidOperationException("The game menu controller is unavailable.");

            Show(exeBase, controller, initialName);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }

    void Show(nint exeBase, nint controller, string? initialName)
    {
        Span<byte> input = stackalloc byte[0x78];
        input.Clear();
        Span<nint> text = stackalloc nint[8];
        text.Clear();
        Span<nint> callback = stackalloc nint[8];
        callback.Clear();

        fixed (byte* config = input)
        fixed (nint* nativeText = text, nativeCallback = callback)
        fixed (char* initial = initialName ?? "")
        {
            ((delegate* unmanaged<byte*, nint>)(exeBase + InitializeInput))(config);
            try
            {
                ((delegate* unmanaged<byte*, char*, nuint, void>)(exeBase + AssignInput))
                    (config, initial, (nuint)(initialName?.Length ?? 0));
                *(int*)(config + 0x60) = LoadoutMenuText.MaxNameLength;
                *(int*)(config + 0x68) = 6; // The same input options as the character-name field.
                *(int*)(config + 0x6C) = LoadoutMenuText.MaxNameLength;

                // The stock 450px field takes its top-left position on the 1920 × 1080 stage.
                *(int*)(config + 0x70) = 735;
                *(int*)(config + 0x74) = 510;

                char empty = '\0';
                ((delegate* unmanaged<nint*, nint, char*, nint>)(exeBase + InitializeMenuString))
                    (nativeText + 1, *(nint*)config, &empty);
                nativeText[7] = -1;

                handle = GCHandle.Alloc(this);
                references = 1;
                nativeCallback[0] = CallbackVtable;
                nativeCallback[1] = GCHandle.ToIntPtr(handle);
                nativeCallback[7] = (nint)nativeCallback;
                try
                {
                    // The factory copies this pointer into the asynchronous menu job.
                    inputSeed = Marshal.StringToHGlobalUni(initialName ?? "");
                    nativeText[0] = inputSeed;

                    // Native request: layer, mode, and movie name.
                    nint* movie = stackalloc nint[2];
                    movie[0] = unchecked((nint)0x10000000B);
                    movie[1] = exeBase + TextInputMovie;
                    nint job = 0;
                    ((delegate* unmanaged<nint*, nint, byte*, nint*, nint*, nint*, nint>)(exeBase + CreateTextInputJob))
                        (&job, controller + 0x10, config, movie, nativeText, nativeCallback);
                    if (job == 0)
                        throw new InvalidOperationException("The game could not create the text input.");

                    nint menu = 0, parent = 0;
                    ((delegate* unmanaged<nint, nint*, nint*, nint*, nint>)(exeBase + PushMenuJob))
                        (controller, &menu, &parent, &job);
                    if (menu != 0 &&
                        ((delegate* unmanaged<nint, int>)(exeBase + DecrementReference))(menu + 8) == 1)
                        ((delegate* unmanaged<nint, void>)(**(nint**)menu))(menu);
                    ToastService.Show("Enter a loadout name. Enter to confirm, Esc to cancel.");
                }
                finally
                {
                    // The factory normally consumes its input callback.
                    if (nativeCallback[7] != 0)
                        Release();
                }
            }
            finally
            {
                ((delegate* unmanaged<byte*, void>)(exeBase + DestroyInput))(config);
            }
        }
    }

    static nint CreateCallbackVtable()
    {
        nint* table = (nint*)NativeMemory.AllocZeroed(6, (nuint)sizeof(nint));
        table[0] = table[1] = (nint)(delegate* unmanaged<nint*, nint*, nint*>)&Copy;
        table[2] = (nint)(delegate* unmanaged<nint*, char**, void>)&Accept;
        table[4] = (nint)(delegate* unmanaged<nint*, byte, void>)&Destroy;
        return (nint)table;
    }

    static LoadoutNameDialog Request(nint* callback) =>
        (LoadoutNameDialog)GCHandle.FromIntPtr(callback[1]).Target!;

    [UnmanagedCallersOnly]
    static nint* Copy(nint* source, nint* destination)
    {
        Interlocked.Increment(ref Request(source).references);
        destination[0] = source[0];
        destination[1] = source[1];
        return destination;
    }

    [UnmanagedCallersOnly]
    static void Accept(nint* callback, char** text)
    {
        var request = Request(callback);
        try
        {
            if (text == null || *text == null || request.completion.Task.IsCompleted)
                return;

            int length = 0;
            while (length <= LoadoutMenuText.MaxNameLength && (*text)[length] != '\0')
                length++;
            string name = new string(*text, 0, length).Trim();
            if (!LoadoutMenuText.IsValidName(name))
                throw new InvalidDataException("Enter a loadout name without < or >.");

            request.acceptedName = name;
        }
        catch (Exception exception)
        {
            request.completion.TrySetException(exception);
        }
    }

    [UnmanagedCallersOnly]
    static void Destroy(nint* callback, byte _) => Request(callback).Release();

    void Release()
    {
        if (Interlocked.Decrement(ref references) != 0)
            return;

        Marshal.FreeHGlobal(inputSeed);
        handle.Free();
        completion.TrySetResult(acceptedName);
    }
}
