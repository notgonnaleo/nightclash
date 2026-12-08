using System.Runtime.InteropServices;

namespace Nightclash.Mod.Services;

public static partial class SteamService
{
    [LibraryImport("steam_api64")]
    private static partial nint SteamAPI_SteamUser_v021();

    [LibraryImport("steam_api64")]
    private static partial ulong SteamAPI_ISteamUser_GetSteamID(nint user);

    public static ulong GetLocalInstanceSteamId()
    {
        try
        {
            nint user = SteamAPI_SteamUser_v021();

            if(user != 0)
                return SteamAPI_ISteamUser_GetSteamID(user);

            return 0;
        }
        catch(Exception)
        {
            // Means Steam might not be running in the process we are in.
            // This is very straight-forward, no other type of issue should happen here unless someone changes this code block.
            return 0;
        }
    }
}
