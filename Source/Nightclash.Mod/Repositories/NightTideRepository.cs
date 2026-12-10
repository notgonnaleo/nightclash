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
