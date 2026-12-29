using System.Numerics;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Reads and sets the expedition's Night's Tide: the day clock and the circle (WorldPlayAreaManager, MEMORY_MAP §16). Nothing is
/// patched: the clock speed is a value the game multiplies the frame time by, and a new time goes through the game's own
/// set-time request, which the game reads every frame, applies with its own setter and, on the host, sends to the other players.
/// </summary>
public static class NightTideRepository
{
    /// <summary>
    /// The set-time request holds this while no time is waiting (GetNightTide and RequestClockTime).
    /// </summary>
    private const int EmptyMailbox = -1;

    /// <summary>
    /// The clock and the circle's radius, or null outside an expedition (no manager, or a manager with no clock yet).
    /// </summary>
    public static NightTide? GetNightTide()
    {
        const int HourShift = 34, MinuteShift = 39, SecondShift = 45;
        const ulong HourMask = 0x1F, MinuteMask = 0x3F, SecondMask = 0x3F;

        nint manager = GetManager();
        if (manager == 0 || GameMemory.Read<ulong>(manager + Offsets.PlayArea.ClockValue) == 0)
            return null;

        ulong packed = GameMemory.Read<ulong>(manager + Offsets.PlayArea.Clock);
        return new NightTide
        {
            Time = new ClockTime
            {
                Hour = (int)((packed >> HourShift) & HourMask),
                Minute = (int)((packed >> MinuteShift) & MinuteMask),
                Second = (int)((packed >> SecondShift) & SecondMask),
            },
            ClockSpeed = GameMemory.Read<float>(manager + Offsets.PlayArea.Speed),
            CircleRadius = GameMemory.Read<float>(manager + Offsets.PlayArea.Radius),
            CanRequestTime = GameMemory.Read<int>(manager + Offsets.PlayArea.SetHour) == EmptyMailbox,
        };
    }

    /// <summary>
    /// The circle now and where its closing ends, or null while there is none.
    /// The game keeps the live centre in its physics frame, whose origin moves along with the local player (PlayerRepository
    /// takes it off the players' positions too). It moves the origin and the centre at different moments of a frame, so a read
    /// right after a teleport can be wrong by the length of the teleport.
    /// </summary>
    public static TideCircle? GetCircle(Player local)
    {
        nint manager = GetManager();
        if (manager == 0 || GameMemory.Read<byte>(manager + Offsets.PlayArea.CircleActive) == 0)
            return null;

        float radius = GameMemory.Read<float>(manager + Offsets.PlayArea.Radius);
        if (radius <= 0)
            return null;

        Vector3 gridOrigin = GameMemory.Read<Vector3>(local.Address + Offsets.Character.GridOrigin);
        var centre = new Vector2(
            GameMemory.Read<float>(manager + Offsets.PlayArea.CentreX) - gridOrigin.X,
            GameMemory.Read<float>(manager + Offsets.PlayArea.CentreZ) - gridOrigin.Z);

        int stage = GameMemory.Read<byte>(manager + Offsets.PlayArea.Stage);
        if (stage is not (1 or 2))
            return new TideCircle { Centre = centre, Radius = radius, EndCentre = centre, EndRadius = radius };

        // The game moves the centre and the radius together from the previous stage to this one, so the radius tells how much
        // of the way is left.
        StageRecord from = ReadStage(manager, stage - 1);
        StageRecord to = ReadStage(manager, stage);
        float left = from.Radius > to.Radius ? Math.Clamp((radius - to.Radius) / (from.Radius - to.Radius), 0, 1) : 0;
        return new TideCircle { Centre = centre, Radius = radius, EndCentre = centre + (to.Centre - from.Centre) * left, EndRadius = to.Radius };
    }

    /// <summary>
    /// Sets how fast the day clock runs (game seconds per real second). False outside an expedition.
    /// </summary>
    public static bool UpdateClockSpeed(float speed)
    {
        nint manager = GetManager();
        if (manager == 0)
            return false;

        GameMemory.Write(manager + Offsets.PlayArea.Speed, speed);
        return true;
    }

    /// <summary>
    /// Shrinks the final circle to `radius`: the Day 2 final stage and its copy. The game computes the live radius from them every
    /// frame (while the night clock holds at 23:59:59 it reads the stage plus 0.025 m), so the tide follows (MEMORY_MAP §16).
    /// Which of the two it reads is not known: both are written. False outside an expedition.
    /// </summary>
    public static bool UpdateFinalCircleRadius(float radius)
    {
        nint manager = GetManager();
        if (manager == 0)
            return false;

        GameMemory.Write(manager + Offsets.PlayArea.DayTwoFinalRadius, radius);
        GameMemory.Write(manager + Offsets.PlayArea.CopyFinalRadius, radius);
        return true;
    }

    /// <summary>
    /// Asks the game to set the clock to `time` on its next frame. False when there is no clock or the last request is still
    /// waiting. The hour goes last: the game takes the request only once all three are valid.
    /// </summary>
    public static bool RequestClockTime(ClockTime time)
    {
        nint manager = GetManager();
        if (manager == 0 || GameMemory.Read<int>(manager + Offsets.PlayArea.SetHour) != EmptyMailbox)
            return false;

        GameMemory.Write(manager + Offsets.PlayArea.SetSecond, time.Second);
        GameMemory.Write(manager + Offsets.PlayArea.SetMinute, time.Minute);
        GameMemory.Write(manager + Offsets.PlayArea.SetHour, time.Hour);
        return true;
    }

    private static nint GetManager() => GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldPlayAreaManager);

    /// <summary>
    /// One stage of the circle: its centre (only the difference between two of them means something here) and its radius.
    /// </summary>
    private readonly record struct StageRecord(Vector2 Centre, float Radius);

    private static StageRecord ReadStage(nint manager, int stage)
    {
        const float MapTileSize = 256f;

        nint record = manager + Offsets.PlayArea.StageRecords + stage * Offsets.PlayArea.StageRecordSize;
        var centre = new Vector2(
            GameMemory.Read<byte>(record + Offsets.PlayArea.StageTileX) * MapTileSize + GameMemory.Read<float>(record + Offsets.PlayArea.StageX),
            GameMemory.Read<byte>(record + Offsets.PlayArea.StageTileZ) * MapTileSize + GameMemory.Read<float>(record + Offsets.PlayArea.StageZ));
        return new StageRecord(centre, GameMemory.Read<float>(record + Offsets.PlayArea.StageRadius));
    }
}
