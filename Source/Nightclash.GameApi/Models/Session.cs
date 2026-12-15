using Nightclash.GameApi.Repositories;

namespace Nightclash.GameApi.Models;

/// <summary>
/// What the game looks like this tick: the players, which of them is ours, and our role in the online session.
/// The mod thread reads one per tick and hands it to every module.
/// </summary>
public sealed class Session
{
    /// <summary>
    /// Nobody loaded (title screen, loading).
    /// </summary>
    public static readonly Session Empty = new([]);

    internal Session(List<Player> players)
    {
        Players = players;
        Local = players.OfType<LocalPlayer>().FirstOrDefault();
    }

    /// <summary>
    /// Every player loaded, ours included.
    /// </summary>
    public List<Player> Players { get; }

    /// <summary>
    /// Our player, null at the title screen and while loading.
    /// </summary>
    public LocalPlayer? Local { get; }

    /// <summary>
    /// Live. Whether this game hosts the session, joined one, or is in none. Known as soon as the session exists, before the
    /// other players' characters load.
    /// </summary>
    public SessionRole Role => SessionRepository.GetRole();

    /// <summary>
    /// Live. Names the loaded world, 0 = none: another value means everything was loaded again (a new Roundtable, an expedition).
    /// </summary>
    public long WorldId => SessionRepository.GetWorldId();
}
