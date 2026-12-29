using Nightclash.Mod.Network;
using Nightclash.Shared;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The start of every Arena round, the same moment in every game: each game tells the others when its own player is ready (on their
/// spawn, with the loadout, standing with full HP), and the countdown runs once everyone said so. A game cannot see this by itself:
/// a player the game's respawn brings back has full HP long before they stand on their spawn (testing-log 2026-12-24).
/// ArenaRoundModule asks here and does the rest (the screen, the freeze, the round).
/// </summary>
public static class ArenaStartModule
{
    /// <summary>
    /// The last round each other player said they are ready for, by Steam id.
    /// </summary>
    private static readonly Dictionary<ulong, uint> readyRounds = [];
    private static long lastSentMs;

    /// <summary>
    /// Outside a match: nothing an old match said counts in the next one.
    /// </summary>
    public static void Reset()
    {
        MessageBus.Take(MessageBus.Topics.ArenaReady);
        readyRounds.Clear();
        lastSentMs = 0;
    }

    /// <summary>
    /// Every tick while this player waits on their spawn for round `round` (1 = the first, a draw's replay counts too): tells the
    /// others, and returns who is not ready yet, the local player included. `areBotsReady`: this game has every bot of the round;
    /// until then it does not say that it is ready, so the round starts with the bots in every game.
    /// </summary>
    public static List<Player> GetPlayersNotReady(Player local, List<Player> others, int round, bool areBotsReady, long now)
    {
        const long SendEveryMs = 1000; // said again until the round starts: a game still loading may have missed it

        foreach (ReceivedMessage message in MessageBus.Take(MessageBus.Topics.ArenaReady))
        {
            if (readyRounds.GetValueOrDefault(message.From) < message.Message.Key)
            {
                readyRounds[message.From] = message.Message.Key;
                Log.Info($"[ROUND] player {message.From} is ready for round start {message.Message.Key}");
            }
        }

        bool isLocalReady = IsStandingWithFullHealth(local);
        List<Player> people = [.. others.Where(player => !player.IsBot)];
        if (isLocalReady && areBotsReady && people.Count > 0 && now - lastSentMs >= SendEveryMs)
        {
            lastSentMs = now;
            MessageBus.Publish(MessageBus.Topics.ArenaReady, (uint)round, 0);
        }

        List<Player> notReady = GetPlayersNotReady(people, readyRounds, round);
        if (!isLocalReady)
        {
            notReady.Add(local);
        }
        return notReady;
    }

    /// <summary>
    /// The other players who did not say yet that they are ready for this round.
    /// </summary>
    internal static List<Player> GetPlayersNotReady(List<Player> others, Dictionary<ulong, uint> readyRounds, int round)
    {
        return [.. others.Where(player => readyRounds.GetValueOrDefault(player.SteamId) < round)];
    }

    /// <summary>
    /// The player stands (not down, not getting up) with their HP full.
    /// </summary>
    internal static bool IsStandingWithFullHealth(Player player)
    {
        const float FullWithin = 0.99f; // of the maximum HP

        return player.CombatState == 0 && player.HealthPoints >= player.MaxHealthPoints * FullWithin;
    }

    /// <summary>
    /// The number the countdown is at this long after it started: 3, 2, 1, then 0 = fight.
    /// </summary>
    internal static int GetCountdown(long elapsedMs)
    {
        return (int)Math.Max(0, ArenaCountdown.Seconds - elapsedMs / 1000);
    }
}
