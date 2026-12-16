using System.Numerics;

namespace Nightclash.GameApi.Models;

// The producer may tick more often than the game, including after a hitch.
// Coalesce direction changes but keep separate frames for press and release.
internal sealed class PlayerInputBuffer
{
    readonly List<(PlayerCommand Command, long Arrival)> pending = [];
    PlayerCommand current;
    long lastArrival = -1;

    internal void Submit(PlayerCommand command, long now)
    {
        lock (pending)
        {
            if (pending.Count > 0 && pending[^1].Command.Held == command.Held)
                pending[^1] = (command, now);
            else
            {
                if (pending.Count >= 16)
                    pending.Clear();
                pending.Add((command, now));
            }
        }
    }

    internal PlayerCommand Frame(long now)
    {
        lock (pending)
        {
            while (pending.Count > 0 && now - pending[0].Arrival > 250)
                pending.RemoveAt(0);
            if (pending.Count > 0)
            {
                (current, lastArrival) = pending[0];
                pending.RemoveAt(0);
            }
            if (now - lastArrival > 250)
                current = default;
            return current;
        }
    }

    // The character controller consumes horizontal vectors in world space.
    // Preserve analog travel magnitude and normalize only the facing direction.
    internal static Vector4 Direction(Vector2 axes, bool facing)
    {
        float squared = axes.LengthSquared();
        if (!float.IsFinite(squared) || squared < 1e-8f)
            return default;
        if (facing || squared > 1)
            axes /= MathF.Sqrt(squared);
        return new(axes.X, 0, axes.Y, 0);
    }

    // ACTION_ARM constants from the game's common_define.hks. Item use operates
    // on the currently selected item. Selecting a flask is a separate decision.
    internal static ulong Actions(PlayerButtons buttons)
    {
        ulong mask = 0;
        if ((buttons & PlayerButtons.Attack) != 0) mask |= 1UL << 0;
        if ((buttons & PlayerButtons.Guard) != 0) mask |= 1UL << 2;
        if ((buttons & PlayerButtons.Interact) != 0) mask |= 1UL << 4;
        if ((buttons & PlayerButtons.Sprint) != 0) mask |= 1UL << 5;
        if ((buttons & PlayerButtons.Heal) != 0) mask |= 1UL << 7;
        if ((buttons & PlayerButtons.Dodge) != 0) mask |= 1UL << 19;
        return mask;
    }
}
