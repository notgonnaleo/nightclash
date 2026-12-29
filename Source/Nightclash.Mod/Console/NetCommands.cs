using Nightclash.Mod.Network;

namespace Nightclash.Mod.Console;

/// <summary>
/// The console commands of the messages between the mods (MessageBus).
/// </summary>
internal static class NetCommands
{
    public static void Register(ConsoleCommands commands, Action<string> print)
    {
        commands.Register("net", "Print the messages between the mods: own Steam id, players heard, counters", _ => print(MessageBus.Describe()));
        commands.Register("net_test", "Send a test message to every other player: net_test <number>", args =>
        {
            uint number = 0;
            if (args.Length != 1 || !uint.TryParse(args[0], out number))
            {
                print("Usage: net_test <number>");
                return;
            }
            if (MessageBus.Publish(MessageBus.Topics.Test, 1, number))
            {
                print($"Queued {number}: the other games log \"[NET] test message\" (net shows the sends).");
            }
            else
            {
                print("Not sent: the network queue is full (see net).");
            }
        });
    }
}
