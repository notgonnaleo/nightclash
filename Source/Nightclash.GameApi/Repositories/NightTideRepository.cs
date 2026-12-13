using System.Numerics;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Repositories;

/// <summary>
/// Reads and sets the expedition's day clock (WorldPlayAreaManager, MEMORY_MAP §16). Nothing is patched: the clock speed is a
/// field the game multiplies the frame time by, and a new time goes through the game's own set-time mailbox, which the game
/// reads every frame, applies with its own setter and, on the host, sends to the other players.
/// </summary>
public static class NightTideRepository
{
    const int HourShift = 34, MinuteShift = 39, SecondShift = 45;
    const ulong HourMask = 0x1F, MinuteMask = 0x3F, SecondMask = 0x3F;
    const int EmptyMailbox = -1;
    const float MapTileSize = 256f;

    static nint GetManager(nint exeBase) => GameMemory.Read<nint>(exeBase + Offsets.Executable.WorldPlayAreaManager);

    /// <summary>
    /// The clock, or null outside an expedition (no manager, or a manager with no clock yet).
    /// </summary>
    public static PlayAreaClock? GetClock(nint exeBase)
    {
        nint manager = GetManager(exeBase);
        if (manager == 0 || GameMemory.Read<ulong>(manager + Offsets.PlayArea.ClockValue) == 0)
            return null;

        ulong packed = GameMemory.Read<ulong>(manager + Offsets.PlayArea.Clock);
        return new PlayAreaClock
        {
            Time = new ClockTime(
                (int)((packed >> HourShift) & HourMask),
                (int)((packed >> MinuteShift) & MinuteMask),
                (int)((packed >> SecondShift) & SecondMask)),
            Speed = GameMemory.Read<float>(manager + Offsets.PlayArea.Speed),
            Radius = GameMemory.Read<float>(manager + Offsets.PlayArea.Radius),
            MailboxFree = GameMemory.Read<int>(manager + Offsets.PlayArea.SetHour) == EmptyMailbox,
        };
    }

    /// <summary>
    /// The circle now and where its closing ends, or null while there is none.
    /// The game keeps the live centre in its physics frame, whose origin moves along with the local player (PlayerRepository
    /// takes it off the players' positions too). It moves the origin and the centre at different moments of a frame, so a read
    /// right after a teleport can be wrong by the length of the teleport.
    /// </summary>
    public static TideCircle? GetCircle(nint exeBase, Player local)
    {
        nint manager = GetManager(exeBase);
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
            return new TideCircle(centre, radius, centre, radius);

        // The game moves the centre and the radius together from the previous record to this one, so the radius tells how much
        // of the way is left.
        var (from, fromRadius) = ReadStage(manager, stage - 1);
        var (to, toRadius) = ReadStage(manager, stage);
        float left = fromRadius > toRadius ? Math.Clamp((radius - toRadius) / (fromRadius - toRadius), 0, 1) : 0;
        return new TideCircle(centre, radius, centre + (to - from) * left, toRadius);
    }

    /// <summary>
    /// One stage record: its centre (only the difference between two of them means something here) and its radius.
    /// </summary>
    static (Vector2 Centre, float Radius) ReadStage(nint manager, int stage)
    {
        nint record = manager + Offsets.PlayArea.StageRecords + stage * Offsets.PlayArea.StageRecordSize;
        var centre = new Vector2(
            GameMemory.Read<byte>(record + Offsets.PlayArea.StageTileX) * MapTileSize + GameMemory.Read<float>(record + Offsets.PlayArea.StageX),
            GameMemory.Read<byte>(record + Offsets.PlayArea.StageTileZ) * MapTileSize + GameMemory.Read<float>(record + Offsets.PlayArea.StageZ));
        return (centre, GameMemory.Read<float>(record + Offsets.PlayArea.StageRadius));
    }

    public static void SetSpeed(nint exeBase, float speed)
    {
        nint manager = GetManager(exeBase);
        if (manager != 0)
            GameMemory.Write(manager + Offsets.PlayArea.Speed, speed);
    }

    /// <summary>
    /// Shrinks the final circle to `radius`: the Day 2 final stage record and its copy. The game computes the live radius from
    /// them every frame (while the night clock holds at 23:59:59 it reads the record plus 0.025 m), so the tide follows
    /// (MEMORY_MAP §16). Which of the two it reads is not known: both are written.
    /// </summary>
    public static void SetFinalRadius(nint exeBase, float radius)
    {
        nint manager = GetManager(exeBase);
        if (manager == 0)
            return;

        GameMemory.Write(manager + Offsets.PlayArea.DayTwoFinalRadius, radius);
        GameMemory.Write(manager + Offsets.PlayArea.CopyFinalRadius, radius);
    }

    /// <summary>
    /// Asks the game to set the clock to `time` on its next frame. False when there is no clock or the last request is still
    /// waiting. The hour goes last: the game takes the mailbox only once all three are valid.
    /// </summary>
    public static bool RequestTime(nint exeBase, ClockTime time)
    {
        nint manager = GetManager(exeBase);
        if (manager == 0 || GameMemory.Read<int>(manager + Offsets.PlayArea.SetHour) != EmptyMailbox)
            return false;

        GameMemory.Write(manager + Offsets.PlayArea.SetSecond, time.Second);
        GameMemory.Write(manager + Offsets.PlayArea.SetMinute, time.Minute);
        GameMemory.Write(manager + Offsets.PlayArea.SetHour, time.Hour);
        return true;
    }
}
