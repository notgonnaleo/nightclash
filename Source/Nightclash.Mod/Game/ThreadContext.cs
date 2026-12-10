namespace Nightclash.Mod.Game;

/// <summary>
/// The Windows x64 CONTEXT record a breakpoint handler gets (winnt.h): where each register sits, plus the exception code and
/// the flag a handler sets to go on. Windows layout, not the game's: a game patch never moves these.
/// </summary>
public static class ThreadContext
{
    /// <summary>
    /// EXCEPTION_SINGLE_STEP: what a hardware breakpoint raises.
    /// </summary>
    public const uint SingleStep = 0x80000004;

    /// <summary>
    /// The resume flag in EFlags: the instruction at Rip runs once without hitting the breakpoint again.
    /// </summary>
    public const uint ResumeFlag = 0x10000;

    public const int EFlags = 0x44;
    public const int Rsp = 0x98;
    public const int Rsi = 0xA8;
    public const int Rdi = 0xB0;
    public const int R14 = 0xE8;
    public const int Rip = 0xF8;
    public const int Xmm1 = 0x1B0;
}
