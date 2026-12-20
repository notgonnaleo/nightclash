using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The player's save file: which of its 10 character slots is loaded (GameMan, MEMORY_MAP §36).
/// </summary>
public static class SaveRepository
{
    /// <summary>
    /// The loaded character's save slot, 0 to 9. Null at the title screen (no character loaded) or when the game cannot be read.
    /// </summary>
    public static int? GetSaveSlot()
    {
        nint gameMan = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.GameMan);
        if (gameMan == 0)
        {
            return null;
        }

        int slot = GameMemory.Read<int>(gameMan + Offsets.GameMan.SaveSlot);
        if (slot < 0 || slot > 9)
        {
            return null;
        }
        return slot;
    }
}
