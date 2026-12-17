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

    // Commands use world XZ. Convert to pad inputs only after smoothing.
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

    // Free movement uses -Z forward. The pad supplies Euler differences in
    // radians and a separate forward stick, even when travelling along world X.
    internal static (Vector4 Rotation, Vector4 Stick) Pad(Vector2 heading, Vector4 travel, float yaw)
    {
        if (heading == default || !float.IsFinite(yaw))
            return default;
        float desired = MathF.Atan2(-heading.X, -heading.Y);
        float delta = MathF.IEEERemainder(desired - yaw, MathF.Tau);
        return (new(0, delta, 0, 0), new(0, 0, -travel.Length(), 0));
    }

    internal static Vector2 Turn(Vector2 current, Vector2 target, long elapsedMs)
    {
        if (!float.IsFinite(target.LengthSquared()) || target.LengthSquared() < 1e-8f)
            return default;
        target = Vector2.Normalize(target);
        if (current == default || elapsedMs > 250)
            return target;
        float cross = current.X * target.Y - current.Y * target.X;
        float angle = MathF.Atan2(cross, Vector2.Dot(current, target));
        float limit = Math.Clamp(elapsedMs, 0, 100) * (MathF.Tau / 1000);
        if (Math.Abs(angle) <= limit)
            return target;
        var (sin, cos) = MathF.SinCos(Math.Clamp(angle, -limit, limit));
        return Vector2.Normalize(new(current.X * cos - current.Y * sin, current.Y * cos + current.X * sin));
    }

    // ACTION_ARM constants from the game's common_define.hks. LocalMatchPlayer also
    // supplies the native flask marker for action 7.
    internal static ulong Actions(PlayerButtons buttons)
    {
        ulong mask = 0;
        if ((buttons & PlayerButtons.Attack) != 0) mask |= 1UL << 0;
        if ((buttons & PlayerButtons.Guard) != 0) mask |= 1UL << 2;
        if ((buttons & PlayerButtons.WeaponArt) != 0) mask |= 1UL << 3; // L2
        if ((buttons & PlayerButtons.Interact) != 0) mask |= 1UL << 4;
        if ((buttons & PlayerButtons.Sprint) != 0) mask |= 1UL << 5;
        if ((buttons & PlayerButtons.Heal) != 0) mask |= 1UL << 7;
        if ((buttons & PlayerButtons.Skill) != 0) mask |= 1UL << 16;
        if ((buttons & PlayerButtons.Dodge) != 0) mask |= 1UL << 19;
        return mask;
    }
}
