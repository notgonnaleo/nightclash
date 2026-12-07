namespace Nightclash.Mod.Globals;
// Crimes are commited here, I love it
public static class GameGlobals
{
    public static nint BaseAddress { get; set; }
    public static nint GameThreadAddress { get; set; }
    public static nint EventFlagsAddress { get; set; }
    public static nint CurrentWorldAddress { get; set; }
    public static nint CurrentEntriesAddress { get; set; }
    public static nint CurrentPlayerAddress { get; set; }


    public static void Update()
    {
        CurrentWorldAddress = EventFlags.Read<nint>(GameGlobals.BaseAddress + 0x3c0f0a8); 
        CurrentEntriesAddress = EventFlags.Read<nint>(CurrentWorldAddress + 0x9a58);
        CurrentPlayerAddress = EventFlags.Read<nint>(CurrentEntriesAddress);
    }

}