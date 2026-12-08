using SoulsFormats;

namespace Nightclash.Tools.GameData;

/// <summary>
/// For every event we want to build we use these instructions to create them. 
/// We can pretty much manipulate player teleport, flags and so on. 
/// </summary>
public static class Instructions
{
    const byte Off = 0;
    const byte On = 1;
    const sbyte MainGroup = 0;

    public static EMEVD.Event NewEvent(long id, params EMEVD.Instruction[] lines)
    {
        EMEVD.Event e = new(id, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.AddRange(lines);
        return e;
    }

    public static EMEVD.Instruction InitializeEvent(long eventId) => Make(2000, 0, 0, (uint)eventId, 0u);

    public static EMEVD.Instruction NetworkSyncOff() => Make(2000, 2, Off);

    public static EMEVD.Instruction WaitForFlagOn(uint flag) => Make(3, 0, MainGroup, On, (byte)0, flag);

    public static EMEVD.Instruction SetFlag(uint flag, bool on) => Make(2003, 66, (byte)0, flag, on ? On : Off);

    public static EMEVD.Instruction WarpPlayer(byte area, byte block, byte region, byte index, uint entity) =>
        Make(2003, 93, area, block, region, index, entity);

    public static EMEVD.Instruction DisableCharacter(int entity) => Make(2004, 5, entity, Off);

    public static EMEVD.Instruction DisableCharacterAi(int entity) => Make(2004, 1, entity, Off);

    public static EMEVD.Instruction Wait(float seconds) => Make(1001, 0, seconds);

    /// <summary>
    /// Jumps to Label(label) when the expedition's target card is this NightBossMenuParam row
    /// (the m12 Shelter events switch on rows 7 / 8 / 9 with it to pick the Nightlord's map).
    /// </summary>
    public static EMEVD.Instruction GotoIfExpeditionCard(byte label, int cardRow) => Make(1003, 252, label, checked((byte)cardRow), (byte)0, (byte)0);

    /// <summary>
    /// A jump target for the Goto instructions, numbered 0 to 20.
    /// </summary>
    public static EMEVD.Instruction Label(int label) => Make(1014, label);

    public static EMEVD.Instruction End() => Make(1000, 4, (byte)0);

    public static EMEVD.Instruction Restart() => Make(1000, 4, (byte)1);

    static EMEVD.Instruction Make(int bank, int id, params object[] args) => new(bank, id, args);
}
