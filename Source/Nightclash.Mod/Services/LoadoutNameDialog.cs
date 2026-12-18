using Nightclash.Shared;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Services;

/// <summary>
/// Asks the player for a loadout's name in the game's own name-entry box (NameEntryRepository), while our dialogue still asks
/// for it (GameFlags.Loadout.NameRequestActive). Result ends with the name (trimmed), null when the player cancelled, or an error
/// when the name is not a valid loadout name or the box did not open.
/// </summary>
public sealed class LoadoutNameDialog
{
    private readonly TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<string?> Result => completion.Task;

    public LoadoutNameDialog(string? initialName) =>
        GameThread.Enqueue(() => Open(initialName));

    public void Cancel() => completion.TrySetResult(null);

    /// <summary>
    /// GAME THREAD.
    /// </summary>
    private void Open(string? initialName)
    {
        if (completion.Task.IsCompleted)
            return;

        try
        {
            if (EventFlagRepository.IsFlagOn(GameFlags.Loadout.NameRequestActive) != true)
            {
                Cancel();
                return;
            }

            if (NameEntryRepository.OpenNameEntryBox(initialName ?? "", LoadoutMenuText.MaxNameLength) is not { } typing)
                throw new InvalidOperationException("The game menu controller is unavailable.");

            if (!typing.IsCompleted) // already ended = the game made no box
                ToastRepository.ShowToast("Enter a loadout name. Enter to confirm, Esc to cancel.");
            typing.ContinueWith(done => Finish(done.Result), TaskContinuationOptions.ExecuteSynchronously);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }

    private void Finish(string? typed)
    {
        if (typed is null)
        {
            completion.TrySetResult(null);
            return;
        }

        string name = typed.Trim();
        if (!LoadoutMenuText.IsValidName(name))
            completion.TrySetException(new InvalidDataException("Enter a loadout name without < or >."));
        else
            completion.TrySetResult(name);
    }
}
