using System.Numerics;

namespace Nightclash.Mod.Services;

/// <summary>
/// Whom a player who is out watches: left / right mouse click go to the next / previous one. Clicks count only while this
/// game's window has the focus.
/// </summary>
internal sealed class SpectatorSwitch
{
    const int NextKey = KeyboardService.MouseLeft, PreviousKey = KeyboardService.MouseRight;

    bool nextWasDown, previousWasDown;

    /// <summary>
    /// Every tick: the one watched now while they can still be watched, the one a click asks for, else the closest to `from`.
    /// Null when there is nobody to watch.
    /// </summary>
    public Player? Choose(IEnumerable<Player> watchable, ulong? watched, Vector3 from)
    {
        bool focused = KeyboardService.FocusedWindow() != 0;
        bool next = Edge(focused && KeyboardService.IsPhysicallyDown(NextKey), ref nextWasDown);
        bool previous = Edge(focused && KeyboardService.IsPhysicallyDown(PreviousKey), ref previousWasDown);
        return ChoosePlayer(watchable, watched, from, next, previous);
    }

    /// <summary>
    /// The one to watch with these clicks. The order is the same every time: by session id.
    /// </summary>
    internal static Player? ChoosePlayer(IEnumerable<Player> watchable, ulong? watched, Vector3 from, bool next, bool previous)
    {
        List<Player> players = [.. watchable.OrderBy(player => player.SessionId)];
        if (players.Count == 0)
            return null;
        int at = players.FindIndex(player => player.SessionId == watched);
        if (at < 0)
            return players.MinBy(player => Vector3.Distance(player.Position, from));
        int step = next ? 1 : previous ? players.Count - 1 : 0;
        return players[(at + step) % players.Count];
    }

    internal static bool Edge(bool down, ref bool wasDown)
    {
        bool pressed = down && !wasDown;
        wasDown = down;
        return pressed;
    }
}
