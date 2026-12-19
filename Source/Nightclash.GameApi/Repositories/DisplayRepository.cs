using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// How the game fills the screen. When the display settings are applied the game fits the picture to an aspect pair (16:9), which
/// leaves black bars on a wider (or narrower) screen; with either number 0 it keeps the full window size. Turning the full window
/// size on makes the `je` of that check a `jmp`, so the picture is always the window's size (MEMORY_MAP §30). On a 16:9 window
/// nothing changes. It takes effect the next time the game applies its display settings (at startup, or a change of the window
/// mode or resolution in the game's menu).
/// </summary>
public static class DisplayRepository
{
    // Nightreign 1.03.3: the `je rel8` (74 66) whose taken branch keeps the full window size; patched it is `jmp rel8` (EB 66).
    // Shared by both functions below.
    private const byte Je = 0x74, Jmp = 0xEB, Displacement = 0x66;

    /// <summary>
    /// Whether the picture fills the full window (no black bars); null when the check is not the one of game 1.03.3.
    /// </summary>
    public static bool? IsFullWindowPictureOn()
    {
        nint site = GameMemory.ExeBase + Offsets.GameFunctions.LetterboxCheck;
        byte opcode = GameMemory.Read<byte>(site);
        byte operand = GameMemory.Read<byte>(site + 1);
        if (operand != Displacement || opcode is not (Je or Jmp))
            return null;
        return opcode == Jmp;
    }

    /// <summary>
    /// Turns the full window picture on (no black bars) or off (the game's 16:9). False (and the log says why) when the check is
    /// not the one of game 1.03.3 or the game's code could not be changed.
    /// </summary>
    public static bool UpdateFullWindowPicture(bool on)
    {
        nint site = GameMemory.ExeBase + Offsets.GameFunctions.LetterboxCheck;
        byte opcode = GameMemory.Read<byte>(site);
        byte operand = GameMemory.Read<byte>(site + 1);
        if (operand != Displacement || opcode is not (Je or Jmp))
        {
            Log.Error($"[ULTRAWIDE] unexpected bytes {opcode:X2} {operand:X2} at exe+0x{Offsets.GameFunctions.LetterboxCheck:X} (another game version?): left alone");
            return false;
        }

        byte wanted = on ? Jmp : Je;
        if (opcode == wanted)
            return true;

        try
        {
            // One byte: a game thread running the check sees the old or the new opcode, and both use the same displacement.
            CallSitePatcher.WriteCode(site, [wanted]);
            return true;
        }
        catch (InvalidOperationException error)
        {
            Log.Error($"[ULTRAWIDE] could not change the 16:9 check: {error.Message}");
            return false;
        }
    }
}
