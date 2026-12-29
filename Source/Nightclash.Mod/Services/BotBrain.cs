using System.Numerics;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Services;

/// <summary>
/// What a bot goes after. The game's AI does the rest: the way there, the attacks, the skills, the dodges (BOTS.md §2).
/// </summary>
internal static class BotBrain
{
    /// <summary>
    /// An Arena round: the nearest rival who still stands. `current` stays the opponent until another one is clearly nearer.
    /// </summary>
    public static ulong? GetNearest(Vector3 position, IEnumerable<Character> characters, ulong? current, float within)
    {
        const float ClearlyNearer = 5f;

        ulong? nearest = null;
        float nearestDistance = float.MaxValue;
        foreach (Character character in characters)
        {
            float distance = Vector3.Distance(position, character.Position);
            if (distance > within)
            {
                continue;
            }

            if (character.Handle == current)
            {
                distance -= ClearlyNearer;
            }
            if (distance < nearestDistance)
            {
                nearest = character.Handle;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    /// <summary>
    /// The bot has to run up to its opponent now. From 15 to 22 m the game's AI only steps sideways in a fight, for as long as the
    /// opponent stays there (MEMORY_MAP §42). `isClosingIn`: it is running already, and goes on until it is really close.
    /// </summary>
    public static bool ShouldCloseIn(bool isClosingIn, float distance)
    {
        const float StartsFrom = 14f;
        const float StopsAt = 9f;
        const float ComesByItselfFrom = 25f;

        return distance < ComesByItselfFrom && distance > (isClosingIn ? StopsAt : StartsFrom);
    }

    /// <summary>
    /// Battle Royale, for a bot against the local player: out of the tide first, then the local player, from far away, then another
    /// rival it sees, then its own team, then the nearest enemy. In the deathmatch only rivals count, however far. With nothing of all that it looks for a rival too.
    /// `enemies`: the ones it may farm. `leader`: the first of its team, null when that is the bot itself.
    /// </summary>
    public static BotGoal GetBattleRoyaleGoal(Player bot, List<Player> rivals, List<Character> enemies, Player? leader, TideCircle? circle, bool isDeathmatch, ulong? current)
    {
        const float HuntsPlayerWithin = 130f;
        const float LosesPlayerBeyond = 160f;
        const float SeesRivalsWithin = 35f;
        const float FightsBackWithin = 14f;
        const float FarmsWithin = 200f;
        const float StaysWithTeamWithin = 40f;

        bool isRivalClose = GetNearest(bot.Position, rivals, null, FightsBackWithin) != null;
        Vector3? refuge = GetRefuge(bot.Position, circle, isDeathmatch);
        if (refuge != null && !(isDeathmatch && isRivalClose))
        {
            return new BotGoal(refuge, null);
        }

        Player? player = rivals.Find(rival => rival.IsLocalPlayer);
        if (!isDeathmatch && player != null && Vector3.Distance(player.Position, bot.Position) <= (player.Handle == current ? LosesPlayerBeyond : HuntsPlayerWithin))
        {
            return new BotGoal(null, player.Handle);
        }

        ulong? rival = GetNearest(bot.Position, rivals, current, isDeathmatch ? float.MaxValue : SeesRivalsWithin);
        if (rival != null)
        {
            return new BotGoal(null, rival);
        }

        if (leader != null && Vector3.Distance(leader.Position, bot.Position) > StaysWithTeamWithin)
        {
            return new BotGoal(null, leader.Handle);
        }

        ulong? enemy = GetNearest(bot.Position, enemies.Where(enemy => IsInside(enemy.Position, circle)), current, FarmsWithin);
        return new BotGoal(null, enemy ?? GetNearest(bot.Position, rivals, current, float.MaxValue));
    }

    /// <summary>
    /// Where a bot runs to when the tide is on it or about to be, null when it is safe where it stands. The height is the bot's own.
    /// </summary>
    public static Vector3? GetRefuge(Vector3 position, TideCircle? circle, bool isDeathmatch)
    {
        const float TideIsNear = 40f;
        const float WellInside = 0.6f; // of the radius the circle closes to

        if (circle == null)
        {
            return null;
        }

        var place = new Vector2(position.X, position.Z);
        float toTheTide = circle.Radius - Vector2.Distance(place, circle.Centre);
        float fromTheEnd = Vector2.Distance(place, circle.EndCentre);
        bool isInTheWay = fromTheEnd > circle.EndRadius && toTheTide < TideIsNear;
        bool isInTheTide = toTheTide <= 0;
        if (!isInTheTide && (isDeathmatch || !isInTheWay))
        {
            return null;
        }

        Vector2 outward = fromTheEnd > 0 ? (place - circle.EndCentre) / fromTheEnd : Vector2.Zero;
        Vector2 refuge = circle.EndCentre + outward * Math.Min(fromTheEnd, circle.EndRadius * WellInside);
        return new Vector3(refuge.X, position.Y, refuge.Y);
    }

    /// <summary>
    /// Out of the tide. Without a circle everything is.
    /// </summary>
    public static bool IsInside(Vector3 position, TideCircle? circle)
    {
        return circle == null || Vector2.Distance(new Vector2(position.X, position.Z), circle.Centre) < circle.Radius;
    }

    /// <summary>
    /// A bot's level this many seconds into a Battle Royale match: it grows with time up to MostLevel.
    /// </summary>
    public static int GetBattleRoyaleLevel(double seconds)
    {
        const int MostLevel = 12;
        const double SecondsPerLevel = 75; // level 12 about when the deathmatch starts

        return Math.Clamp(1 + (int)(seconds / SecondsPerLevel), 1, MostLevel);
    }

    /// <summary>
    /// Where a bot starts in a Battle Royale: beside a living enemy, not close to the local player nor to another bot. Prefers the place
    /// farthest from everybody. Null when no enemy the game has loaded is good for it.
    /// </summary>
    public static Vector3? GetStartPlace(Vector3 local, List<Vector3> others, List<Character> enemies, TideCircle? circle)
    {
        const float Nearest = 150f; // nearer it would go after the player at once
        const float Farthest = 380f;
        const float MostHeight = 60f; // higher or lower is another level of the map
        const float FromOthers = 80f;

        Vector3? best = null;
        float bestDistance = FromOthers;
        foreach (Character enemy in enemies)
        {
            float distance = Vector3.Distance(local, enemy.Position);
            if (distance < Nearest || distance > Farthest || Math.Abs(local.Y - enemy.Position.Y) > MostHeight || !IsInside(enemy.Position, circle))
            {
                continue;
            }

            float free = others.Count == 0 ? float.MaxValue : others.Min(other => Vector3.Distance(other, enemy.Position));
            if (free >= bestDistance && (best == null || free > bestDistance))
            {
                best = enemy.Position;
                bestDistance = free;
            }
        }
        return best;
    }

    /// <summary>
    /// Where a bot far away is brought to: beside a living enemy near enough to go after the local player, and too far for them to see it
    /// appear. `ideal`: the metres from the player it should be, a little more or less is fine. At their height and on the side it was on, when there is an enemy: from a ledge above them it finds no way down. Null when there is none in any direction.
    /// </summary>
    public static Vector3? GetHuntPlace(Vector3 local, Vector3 bot, List<Character> enemies, TideCircle? circle, float ideal)
    {
        float nearest = ideal * 0.7f;
        float farthest = ideal * 1.4f;
        const float MostHeight = 60f;
        const float SameHeight = 8f;

        return enemies.Select(enemy => enemy.Position)
            .Where(place => GetFlatDistance(local, place) >= nearest && GetFlatDistance(local, place) <= farthest && Math.Abs(local.Y - place.Y) <= MostHeight && IsInside(place, circle))
            .OrderBy(place => Math.Abs(local.Y - place.Y) <= SameHeight ? 0 : 1)
            .ThenBy(place => IsOnTheSameSide(local, bot, place) ? 0 : 1)
            .ThenBy(place => Math.Abs(GetFlatDistance(local, place) - ideal))
            .Cast<Vector3?>()
            .FirstOrDefault();
    }

    /// <summary>
    /// The bot keeps the local player busy: it fights them, or it is on its way and gets nearer.
    /// </summary>
    public static bool IsOnPlayer(float distance, bool isComing)
    {
        const float FightsWithin = 30f;
        const float ComesFromWithin = 130f;

        return distance <= FightsWithin || (isComing && distance <= ComesFromWithin);
    }

    /// <summary>
    /// Time to bring another bot to the local player. `onPlayer`: the teams that keep them busy now.
    /// </summary>
    public static bool ShouldHunt(int onPlayer, long sinceLastHuntMs, long sinceLastFightMs)
    {
        const int MostTeams = 2;
        const long NextTeamAfterMs = 45000;
        const long AgainAfterMs = 10000; // the last one was outrun or found no way
        const long RestAfterFightMs = 25000; // time to loot and heal

        if (onPlayer >= MostTeams)
        {
            return false;
        }
        return onPlayer == 0 ? sinceLastHuntMs >= AgainAfterMs && sinceLastFightMs >= RestAfterFightMs : sinceLastHuntMs >= NextTeamAfterMs;
    }

    /// <summary>
    /// A place in the circle the tide closes to: beside a living enemy, which stands on real ground, away from the other bots when there
    /// is a choice. Null when no enemy is in it.
    /// </summary>
    public static Vector3? GetPlaceInCircle(TideCircle circle, List<Vector3> others, List<Character> enemies)
    {
        const float WellInside = 0.9f;
        const float SmallestRadius = 25f; // the last circle closes to a point

        float radius = Math.Max(circle.EndRadius * WellInside, SmallestRadius);
        var centre = new Vector3(circle.EndCentre.X, 0f, circle.EndCentre.Y);
        return enemies.Select(enemy => enemy.Position)
            .Where(place => GetFlatDistance(place, centre) <= radius && IsInside(place, circle))
            .OrderByDescending(place => others.Count == 0 ? 0f : others.Min(other => GetFlatDistance(other, place)))
            .Cast<Vector3?>()
            .FirstOrDefault();
    }

    public static float GetFlatDistance(Vector3 one, Vector3 other)
    {
        return Vector2.Distance(new Vector2(one.X, one.Z), new Vector2(other.X, other.Z));
    }

    private static bool IsOnTheSameSide(Vector3 local, Vector3 bot, Vector3 place)
    {
        const float SameSide = 0.7f; // the cosine of 45 degrees

        Vector2 toBot = Vector2.Normalize(new Vector2(bot.X - local.X, bot.Z - local.Z));
        Vector2 toPlace = Vector2.Normalize(new Vector2(place.X - local.X, place.Z - local.Z));
        return Vector2.Dot(toBot, toPlace) >= SameSide;
    }
}
