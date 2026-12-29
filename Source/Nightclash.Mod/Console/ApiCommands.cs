using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Console;

/// <summary>
/// The console commands of our API (CLOUD.md).
/// </summary>
internal static class ApiCommands
{
    public static void Register(ConsoleCommands commands, Action<string> print)
    {
        commands.Register("heartbeat", "Send a heartbeat to our API now (a build without NRPVP_API_URL sends nothing)", _ =>
        {
            PresenceModule.SendOnNextTick();
            print("Heartbeat goes on the next tick. A failure shows in logs.");
        });
    }
}
