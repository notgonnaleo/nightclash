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

    public static EMEVD.Instruction WaitForFlagOff(uint flag) => Make(3, 0, MainGroup, Off, (byte)0, flag);

    public static EMEVD.Instruction SetFlag(uint flag, bool on) => Make(2003, 66, (byte)0, flag, on ? On : Off);

    public static EMEVD.Instruction WarpPlayer(byte area, byte block, byte region, byte index, uint entity) =>
        Make(2003, 93, area, block, region, index, entity);

    public static EMEVD.Instruction WarpPlayerWithoutPlayerOffset(byte area, byte block, byte region, byte index, uint entity) =>
        Make(2003, 14, area, block, region, index, entity, 0);

    public static EMEVD.Instruction DisableCharacter(int entity) => Make(2004, 5, entity, Off);

    public static EMEVD.Instruction DisableCharacterAi(int entity) => Make(2004, 1, entity, Off);

    public static EMEVD.Instruction Wait(float seconds) => Make(1001, 0, seconds);

    /// <summary>
    /// This game's screen fades to `blackRatio` (1 black, 0 clear) in `seconds`, optionally freezing the player
    /// (the last argument, -1, is "no freeze delay", as the m18 events use it).
    /// </summary>
    public static EMEVD.Instruction FadeScreen(float blackRatio, float seconds, bool freezePlayer) =>
        Make(2004, 77, blackRatio, seconds, freezePlayer ? On : Off, -1.0f);

    /// <summary>
    /// Refills the local player as a Site of Grace does ("Bonfire-like Recovery", no arguments).
    /// </summary>
    public static EMEVD.Instruction RecoverPlayer() => Make(2004, 47);

    /// <summary>
    /// Refills the local player's flasks ("Refill Estus", no arguments).
    /// </summary>
    public static EMEVD.Instruction RefillFlasks() => Make(2004, 87);

    /// <summary>
    /// While ON, hits stop at 1 HP: the character never drops to 0 ("Set Character Immortality").
    /// </summary>
    public static EMEVD.Instruction SetCharacterImmortality(int entity, bool on) => Make(2004, 12, entity, on ? On : Off);

    /// <summary>
    /// OFF: the character is not drawn and stops sending its position to the other games ("Change Character Enable State").
    /// </summary>
    public static EMEVD.Instruction SetCharacterEnabled(int entity, bool on) => Make(2004, 5, entity, on ? On : Off);

    /// <summary>
    /// OFF: the character goes through everything ("Change Character Collision State").
    /// </summary>
    public static EMEVD.Instruction SetCharacterCollision(int entity, bool on) => Make(2004, 39, entity, on ? On : Off);

    /// <summary>
    /// OFF: the character stays at the height it is at ("Set Character Gravity").
    /// </summary>
    public static EMEVD.Instruction SetCharacterGravity(int entity, bool on) => Make(2004, 10, entity, on ? On : Off);

    /// <summary>
    /// While ON, hits do no damage at all ("Set Character Invincibility").
    /// </summary>
    public static EMEVD.Instruction SetCharacterInvincibility(int entity, bool on) => Make(2004, 15, entity, on ? On : Off);

    /// <summary>
    /// Gives the character an effect (a SpEffectParam row), or takes it away ("Set SpEffect", "Clear SpEffect").
    /// </summary>
    public static EMEVD.Instruction SetCharacterEffect(int entity, int effectId, bool on) => Make(2004, on ? 8 : 21, entity, effectId);

    /// <summary>
    /// Shows a big banner on this game's screen (a TextEffectParam row: 4000 victory, 4010 failure, as the Nightlord maps use them).
    /// </summary>
    public static EMEVD.Instruction ShowBanner(Banner banner) => Make(2007, 19, (int)banner);

    /// <summary>
    /// Plays one of the game's menu sounds, heard by this game only (m10 1000009203 plays its sound 1100 so).
    /// </summary>
    public static EMEVD.Instruction PlayMenuSound(int soundId)
    {
        const int LocalPlayerEntity = 10000, MenuSound = 2;

        return Make(2010, 2, LocalPlayerEntity, MenuSound, soundId);
    }

    /// <summary>
    /// Plays one of the sounds the game gives to characters, from where this game's player stands and heard by this game only.
    /// </summary>
    public static EMEVD.Instruction PlayCharacterSound(int soundId)
    {
        const int LocalPlayerEntity = 10000, CharacterSound = 1;

        return Make(2010, 2, LocalPlayerEntity, CharacterSound, soundId);
    }

    public static EMEVD.Instruction ShowBlinkingMessage(int messageId) => Make(2007, 4, messageId);

    /// <summary>
    /// Turns this game's camera: x = pitch, y = the heading in the player's yaw degrees (m18 18002600 uses it after its short warp).
    /// </summary>
    public static EMEVD.Instruction SetCameraAngle(float x, float y) => Make(2008, 4, x, y);

    /// <summary>
    /// Jumps to Label(label) when the expedition's target card is this NightBossMenuParam row
    /// (the m12 Shelter events switch on rows 7 / 8 / 9 with it to pick the Nightlord's map).
    /// </summary>
    public static EMEVD.Instruction GotoIfExpeditionCard(byte label, int cardRow) => Make(1003, 252, label, checked((byte)cardRow), (byte)0, (byte)0);

    public static EMEVD.Instruction GotoIfFlagOn(byte label, uint flag) => Make(1003, 101, label, On, (byte)0, flag);

    /// <summary>
    /// A jump target for the Goto instructions, numbered 0 to 20.
    /// </summary>
    public static EMEVD.Instruction Label(int label) => Make(1014, label);

    public static EMEVD.Instruction End() => Make(1000, 4, (byte)0);

    public static EMEVD.Instruction Restart() => Make(1000, 4, (byte)1);

    static EMEVD.Instruction Make(int bank, int id, params object[] args) => new(bank, id, args);
}
