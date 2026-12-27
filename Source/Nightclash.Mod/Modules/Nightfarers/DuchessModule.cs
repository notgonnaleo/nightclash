namespace Nightclash.Mod.Modules.Nightfarers;

/// <summary>
/// What the mod follows about the Duchess: when a rival's clock (Restage) repeats damage on the local player, the log says so. Without
/// this line, a lost HP could also be a normal hit.
/// </summary>
public static class DuchessModule
{
    private static int loggedClockHits;

    public static void Update()
    {
        int clockHits = DuchessRepository.GetClockHitCount();
        if (clockHits != loggedClockHits)
        {
            Log.Info($"[DUCHESS] a clock repeated {clockHits - loggedClockHits} hit(s) on the local player");
            loggedClockHits = clockHits;
        }
    }
}
