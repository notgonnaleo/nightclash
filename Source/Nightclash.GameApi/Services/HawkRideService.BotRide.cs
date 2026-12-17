namespace Nightclash.GameApi.Services;

public static partial class HawkRideService
{
    const uint IsAnimEndId = 339;
    const uint BirdEventId = 377;
    const uint BirdEscapeTimeId = 384;
    const int TreeHawk = 1;
    const int RouteEnd = 2;
    const int EscapeFall = 2000; // the tree-hawk loop drops the player at this escape time
    const ulong LuaTrue = 1;
    const int SkipWindowMs = 400;
    const int DropMs = 3000;

    // One per retained BR character, advanced only by its own script.
    internal sealed class BotRide
    {
        long requested, mounted;
        bool leaving, inLoop;
        internal bool Active => requested != 0;
        internal string Status => !Active ? "off" : leaving ? "dropping" :
            inLoop ? "riding" : mounted != 0 ? "takeoff" : "requested";

        internal void Request(long now) => requested = now;
        internal void Update(long now, bool dismount)
        {
            if (!Active)
                return;
            if (mounted == 0)
            {
                if (now - requested > 10000)
                    requested = 0;
                return;
            }
            if (!leaving && (dismount || now - mounted > 25000))
            {
                leaving = true;
                requested = now;
            }
            if (leaving && now - requested >= DropMs)
                requested = 0;
        }

        internal ulong Answer(uint id, ulong original, long now)
        {
            if (!Active)
                return original;
            if (mounted == 0)
            {
                if (id != BirdEventId)
                    return original;
                mounted = now;
                return TreeHawk;
            }
            if (id == IsAnimEndId && !inLoop && (now - mounted < SkipWindowMs || leaving))
                return LuaTrue;
            if (id == BirdEscapeTimeId)
            {
                inLoop = true;
                return leaving ? EscapeFall : Math.Min(original, (ulong)EscapeFall - 1);
            }
            if (id == BirdEventId && leaving)
                return RouteEnd;
            return original;
        }
    }
}
