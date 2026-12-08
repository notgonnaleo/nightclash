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
        EventFlags.TryRead(BaseAddress + 0x3c0f0a8, out nint world);
        nint entries = 0;
        nint player = 0;
        if (world != 0 && EventFlags.TryRead(world + 0x9a58, out entries))
            EventFlags.TryRead(entries, out player);
        CurrentWorldAddress = world;
        CurrentEntriesAddress = entries;
        CurrentPlayerAddress = player;
    }

}
