using System.Numerics;
using Nightclash.GameApi.Models;

namespace Nightclash.Mod.Modules;

internal readonly record struct VisiblePlayer(ulong Id, int Team, Vector3 Position, bool Downed, bool Attacking);

internal readonly record struct BotObservation(Vector3 Position, int Health, int MaximumHealth,
    float StaminaFraction, bool CanAct, bool HasFlask, Vector3? NextWaypoint, bool EscapeZone);

// One instance per host-owned character life. Only visible actors enter perception.
// The game resolves hits, item use, recovery and stamina through ordinary actions.
internal sealed class BotController(ulong id, int team)
{
    long nextDecision, recoveryUntil, lastTick = -1;
    long skillReady, retreatStarted = -1, healReady;
    ulong target;
    PlayerButtons held;
    Vector2 aim, move;

    internal PlayerCommand Step(long tick, BotObservation self, ReadOnlySpan<VisiblePlayer> visible)
    {
        if (tick <= lastTick)
            throw new ArgumentOutOfRangeException(nameof(tick));
        bool timeout = lastTick >= 0 && tick - lastTick > 250;
        lastTick = tick;
        if (timeout || !self.CanAct || self.Health <= 0 || self.MaximumHealth <= 0 ||
            !float.IsFinite(self.Position.LengthSquared()) || !float.IsFinite(self.StaminaFraction))
            return Stop(tick);

        VisiblePlayer? best = null;
        float score = float.PositiveInfinity;
        foreach (var player in visible)
        {
            if (player.Id == id || player.Id == 0 || (player.Team == team && !player.Downed))
                continue;
            float distance = Vector3.Distance(self.Position, player.Position);
            float cost = distance + (player.Id == target ? -1.5f : 0) +
                (player.Team == team ? -2 : player.Attacking ? -1 : 0);
            if (cost < score)
                (best, score) = (player, cost);
        }

        if (tick < nextDecision && best?.Id == target && !self.EscapeZone)
            return Emit(tick, held & (PlayerButtons.Sprint | PlayerButtons.Guard | PlayerButtons.Interact));
        nextDecision = tick + 100;
        if (self.EscapeZone || best == null)
        {
            target = 0;
            if (self.NextWaypoint is not { } waypoint || !float.IsFinite(waypoint.LengthSquared()))
                return Stop(tick);
            move = aim = Direction(waypoint - self.Position);
            return Emit(tick, move != default && self.StaminaFraction > .35f ? PlayerButtons.Sprint : 0);
        }

        var opponent = best.Value;
        target = opponent.Id;
        float range = Vector3.Distance(opponent.Position, self.Position);
        aim = Direction(opponent.Position - self.Position);
        move = aim;
        if (tick < recoveryUntil)
        {
            move = default;
            return Emit(tick, 0);
        }
        if (self.HasFlask && self.Health < self.MaximumHealth * .4f && tick >= healReady)
        {
            if (retreatStarted < 0)
                retreatStarted = tick;
            float nearest = float.PositiveInfinity;
            Vector2 away = default;
            foreach (var threat in visible)
            {
                if (threat.Team == team || threat.Downed || threat.Id == 0)
                    continue;
                float distance = Vector3.Distance(self.Position, threat.Position);
                if (distance < nearest)
                {
                    nearest = distance;
                    away = Direction(self.Position - threat.Position);
                }
            }
            if (nearest < 7 && tick - retreatStarted < 1800)
            {
                move = away == default ? Vector2.UnitX : away;
                return Emit(tick, self.StaminaFraction > .35f ? PlayerButtons.Sprint : 0);
            }
            retreatStarted = -1;
            healReady = tick + 5000;
            return Pulse(tick, PlayerButtons.Heal, 1800);
        }
        retreatStarted = -1;
        if (opponent.Team == team)
        {
            if (range > 1.5f)
                return Emit(tick, 0);
            move = default;
            return Emit(tick, PlayerButtons.Interact);
        }
        if (range is > 2.2f and <= 5 && self.StaminaFraction >= .35f && tick >= skillReady)
        {
            skillReady = tick + 12000;
            return Pulse(tick, PlayerButtons.Skill, 800);
        }
        if (range > 3)
            return Emit(tick, range > 8 && self.StaminaFraction > .45f ? PlayerButtons.Sprint : 0);

        Vector2 side = new(-aim.Y, aim.X);
        if ((id & 1) == 0)
            side = -side;
        if (opponent.Attacking && self.StaminaFraction > .25f)
        {
            move = side;
            recoveryUntil = tick + 550;
            return Emit(tick, PlayerButtons.Dodge);
        }
        if (range <= 2.2f && self.StaminaFraction > .3f)
            return Pulse(tick, PlayerButtons.Attack, 700);
        move = self.StaminaFraction < .3f ? -aim : (aim + side) * .65f;
        return Emit(tick, opponent.Attacking ? PlayerButtons.Guard : 0);
    }

    static Vector2 Direction(Vector3 delta)
    {
        Vector2 v = new(delta.X, delta.Z);
        return v.LengthSquared() > .01f && float.IsFinite(v.LengthSquared()) ? Vector2.Normalize(v) : default;
    }

    PlayerCommand Pulse(long tick, PlayerButtons action, int recovery)
    {
        recoveryUntil = tick + recovery;
        move = default;
        return Emit(tick, action);
    }

    PlayerCommand Stop(long tick)
    {
        target = 0;
        aim = move = default;
        retreatStarted = -1;
        nextDecision = recoveryUntil = 0;
        return Emit(tick, 0);
    }

    PlayerCommand Emit(long tick, PlayerButtons buttons)
    {
        var command = new PlayerCommand(tick, move, aim, target, buttons & ~held, buttons, held & ~buttons);
        held = buttons;
        return command;
    }
}
