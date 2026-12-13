using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Models;

/// <summary>
/// What the game counts while the local player is downed (MEMORY_MAP §6). Everything here is live: a get asks the game again
/// and a set writes at once, because these values change several times in one tick.
/// </summary>
public sealed class DownedState
{
    readonly nint player;

    internal DownedState(nint player) => this.player = player;

    /// <summary>
    /// What is left to fill of the revive bar. Hits empty it and at 0 the player gets up.
    /// </summary>
    public float ReviveBar
    {
        get => GameMemory.Read<float>(player + Offsets.Player.ReviveBar);
        set => GameMemory.Write(player + Offsets.Player.ReviveBar, value);
    }

    /// <summary>
    /// Seconds left before the player dies.
    /// </summary>
    public float BleedOutClock
    {
        get => GameMemory.Read<float>(player + Offsets.Player.BleedOutClock);
        set => GameMemory.Write(player + Offsets.Player.BleedOutClock, value);
    }

    /// <summary>
    /// A hit sets it to about 3.5 s; the bleed-out clock is frozen while it is above 0.
    /// </summary>
    public float BleedOutPause
    {
        get => GameMemory.Read<float>(player + Offsets.Player.BleedOutPause);
        set => GameMemory.Write(player + Offsets.Player.BleedOutPause, value);
    }

    /// <summary>
    /// The Handle of the player whose hit emptied the revive bar (0 or ulong.MaxValue: nobody).
    /// </summary>
    public ulong Reviver => GameMemory.Read<ulong>(player + Offsets.Player.Reviver);
}
