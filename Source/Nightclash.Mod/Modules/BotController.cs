using System.Numerics;
using Nightclash.GameApi.Models;

namespace Nightclash.Mod.Modules;

internal readonly record struct VisiblePlayer(ulong Id, int Team, Vector3 Position, bool Downed, bool Attacking);

internal readonly record struct BotFlight(Vector2 Direction, bool Dismount);

internal readonly record struct BotObservation(Vector3 Position, int Health, int MaximumHealth,
    float StaminaFraction, bool CanAct, bool HasFlask, Vector3? NextWaypoint, bool EscapeZone,
    uint RightWeapon = 0, Vector3? FieldEnemy = null, BotFlight? Flight = null);

// The game may report zero HP just before a player enters the downed state.
// Only a death that began before the final circle earns a new life.
internal sealed class BotRespawnTimer
{
    long? deadSince;

    internal bool Due(long now, bool dead, bool finalCircle)
    {
        if (!dead)
        {
            deadSince = null;
            return false;
        }
        if (deadSince == null && !finalCircle)
            deadSince = now;
        return deadSince is { } start && now - start >= (finalCircle ? 800 : 7000);
    }
}

// One instance per host-owned character life. Only visible actors enter perception.
// The game resolves hits, item use, recovery and stamina through ordinary actions.
internal sealed class BotController(ulong id, int team)
{
    long nextDecision, recoveryUntil, lastTick = -1;
    long skillReady, artReady, repositionUntil, retreatStarted = -1, healReady;
    bool rangedAim;
    int strikes;
    // BotDeployment assigns rows 30000, 30100, ... by participant ID.
    // Guardian and Raider hold the front. Duchess disengages after each hit.
    bool Frontline => id is 2 or 5;
    bool HasBow(uint weapon) => weapon is >= 40000000 and < 45000000 ||
        (id == 3 && weapon is 0 or uint.MaxValue);
    ulong target;
    PlayerButtons held;
    Vector2 aim, move;

    internal PlayerCommand Step(long tick, BotObservation self, ReadOnlySpan<VisiblePlayer> visible)
    {
        if (tick <= lastTick)
            throw new ArgumentOutOfRangeException(nameof(tick));
        bool timeout = lastTick >= 0 && tick - lastTick > 250;
        lastTick = tick;
        if (self.Flight is { } flight && self.Health > 0)
        {
            target = 0;
            move = aim = flight.Direction;
            return Emit(tick, flight.Dismount ? PlayerButtons.Dismount : 0);
        }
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

        // Field targets use direction only. Never put an engine handle on
        // the player command stream. Prefer nearby enemy players.
        if (self.FieldEnemy is { } field && Vector3.Distance(self.Position, field) + 5 < score)
            best = new(0, -1, field, false, false);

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
        if (target != opponent.Id)
            rangedAim = false;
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
            if (self.FieldEnemy is { } danger && Vector3.Distance(self.Position, danger) < nearest)
            {
                nearest = Vector3.Distance(self.Position, danger);
                away = Direction(self.Position - danger);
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
        Vector2 side = new(-aim.Y, aim.X);
        if ((id & 1) == 0)
            side = -side;
        if (HasBow(self.RightWeapon))
        {
            if (range < 8 || tick < repositionUntil)
            {
                rangedAim = false;
                move = aim == default ? Vector2.UnitX :
                    range < 12 ? Vector2.Normalize(-aim + side * .45f) : side;
                return Emit(tick, range < 6 && self.StaminaFraction > .35f ? PlayerButtons.Sprint : 0);
            }
            if (range > 19)
            {
                rangedAim = false;
                return Emit(tick, 0);
            }
            // Stop and face the target before shooting after a retreat.
            move = default;
            if (!rangedAim || self.StaminaFraction < .3f)
            {
                rangedAim = true;
                recoveryUntil = tick + 400;
                return Emit(tick, 0);
            }
            rangedAim = false;
            repositionUntil = tick + 1550;
            if (++strikes % 3 == 0 && tick >= artReady)
                return Art(tick);
            if (range < 11 && tick >= skillReady)
            {
                skillReady = tick + 12000;
                return Pulse(tick, PlayerButtons.Skill, 800);
            }
            return Pulse(tick, PlayerButtons.Attack, 750);
        }
        if (!Frontline && (tick < repositionUntil || self.StaminaFraction < .25f) && range < 6)
        {
            move = (-aim + side * .5f) * .85f;
            return Emit(tick, 0);
        }
        if (range is > 2.2f and <= 5 && self.StaminaFraction >= .35f && tick >= skillReady)
        {
            skillReady = tick + 12000;
            return Pulse(tick, PlayerButtons.Skill, 800);
        }
        if (range > 3)
        {
            if (!Frontline && range < 14)
                move = (aim + side * (id == 4 ? .85f : .5f)) * .75f;
            return Emit(tick, range > 8 && self.StaminaFraction > .45f ? PlayerButtons.Sprint : 0);
        }
        if (opponent.Attacking && self.StaminaFraction > .25f)
        {
            move = side;
            recoveryUntil = tick + 550;
            return Emit(tick, PlayerButtons.Dodge);
        }
        if (range <= 2.2f && self.StaminaFraction > .3f)
        {
            strikes++;
            bool art = strikes % 3 == 2 && tick >= artReady;
            if (!Frontline && (id == 4 || strikes % 2 == 0))
                repositionUntil = tick + (art ? 1100 : 700) + (id == 4 ? 950 : 600);
            return art ? Art(tick) : Pulse(tick, PlayerButtons.Attack, 700);
        }
        move = self.StaminaFraction < .3f ? -aim : (aim + side) * .65f;
        return Emit(tick, opponent.Attacking ? PlayerButtons.Guard : 0);
    }

    static Vector2 Direction(Vector3 delta)
    {
        Vector2 v = new(delta.X, delta.Z);
        return v.LengthSquared() > .01f && float.IsFinite(v.LengthSquared()) ? Vector2.Normalize(v) : default;
    }

    PlayerCommand Art(long tick)
    {
        artReady = tick + 6000;
        return Pulse(tick, PlayerButtons.WeaponArt, 1100);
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
        rangedAim = false;
        nextDecision = recoveryUntil = repositionUntil = 0;
        return Emit(tick, 0);
    }

    PlayerCommand Emit(long tick, PlayerButtons buttons)
    {
        var command = new PlayerCommand(tick, move, aim, target, buttons & ~held, buttons, held & ~buttons);
        held = buttons;
        return command;
    }
}
