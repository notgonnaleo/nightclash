namespace Nightclash.GameApi.Game;

/// <summary>
/// The Windows x64 CONTEXT record a breakpoint handler gets (winnt.h): where each register sits, plus the exception code and
/// the flag a handler sets to go on. Windows layout, not the game's: a game patch never moves these.
/// </summary>
internal static class ThreadContext
{
    /// <summary>
    /// EXCEPTION_SINGLE_STEP: what a hardware breakpoint raises.
    /// </summary>
    public const uint SingleStep = 0x80000004;

    /// <summary>
    /// The resume flag in EFlags: the instruction at Rip runs once without hitting the breakpoint again.
    /// </summary>
    public const uint ResumeFlag = 0x10000;

    /// <summary>
    /// CONTEXT_DEBUG_REGISTERS in ContextFlags: the debug registers are part of the record (and restored from it).
    /// </summary>
    public const uint DebugRegistersFlag = 0x00100010;

    public const int ContextFlags = 0x30;
    public const int EFlags = 0x44;
    public const int Dr0 = 0x48; // Dr1..Dr3 follow, 8 bytes each
    public const int Dr7 = 0x70;
    public const int Rbx = 0x90;
    public const int Rsp = 0x98;
    public const int Rsi = 0xA8;
    public const int Rdi = 0xB0;
    public const int R14 = 0xE8;
    public const int Rip = 0xF8;
    public const int Xmm1 = 0x1B0;
}
