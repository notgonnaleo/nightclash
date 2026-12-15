using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Services;

/// <summary>
/// No black bars on a screen wider (or narrower) than 16:9. When the display settings are applied the game fits the window size
/// to an aspect pair (16:9); with either number 0 it keeps the full window size. The `je` of that check becomes a `jmp`, so the
/// render size is always the window size (MEMORY_MAP §30). On a 16:9 window nothing changes.
/// Patched at startup, before the game applies its display settings the first time; a change of the window mode or resolution in
/// the game's menu applies it again.
/// </summary>
public static class UltrawideService
{
    // Nightreign 1.03.3: the `je rel8` (74 66) whose taken branch keeps the full window size; patched it is `jmp rel8` (EB 66).
    const byte Je = 0x74, Jmp = 0xEB, Displacement = 0x66;

    static nint Site => GameMemory.ExeBase + Offsets.GameFunctions.LetterboxCheck;

    /// <summary>
    /// Turns the fix on or off; the line says what happened, for the log or the console.
    /// </summary>
    public static string Set(bool on)
    {
        byte opcode = GameMemory.Read<byte>(Site);
        byte operand = GameMemory.Read<byte>(Site + 1);
        if (operand != Displacement || opcode is not (Je or Jmp))
            return $"[ULTRAWIDE] unexpected bytes {opcode:X2} {operand:X2} at exe+0x{Offsets.GameFunctions.LetterboxCheck:X} (another game version?): left alone";

        byte wanted = on ? Jmp : Je;
        if (opcode == wanted)
            return $"[ULTRAWIDE] already {(on ? "on (another mod?)" : "off")}";

        // One byte: a game thread running the check sees the old or the new opcode, and both use the same displacement.
        CallSitePatcher.WriteCode(Site, [wanted]);
        return $"[ULTRAWIDE] {(on ? "on" : "off")}: takes effect the next time the display settings are applied";
    }

    /// <summary>
    /// The site now, for the console.
    /// </summary>
    public static string Describe()
    {
        byte opcode = GameMemory.Read<byte>(Site);
        string state = opcode switch { Jmp => "on", Je => "off", _ => $"unknown byte {opcode:X2}" };
        return $"[ULTRAWIDE] {state} (exe+0x{Offsets.GameFunctions.LetterboxCheck:X})";
    }
}
