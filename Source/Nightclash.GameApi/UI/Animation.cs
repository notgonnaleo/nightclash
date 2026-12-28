using Nightclash.Shared.UI.Models;

namespace Nightclash.GameApi.UI;

/// <summary>
/// A part of a Screen with an animation (PieceAnimation). One the game does not repeat by itself waits on its first frame until Play.
/// </summary>
public sealed class Animation : Part
{
    private const long NotPlayed = 0;

    private readonly PieceAnimation animation;
    private long startedMs = NotPlayed;
    private int? shownFrame; // what the game's window has now; null = a new window, not written yet

    internal Animation(string name, int x, int y, PieceAnimation animation) : base(name, x, y)
    {
        this.animation = animation;
    }

    /// <summary>
    /// Plays it once from the start, also when it is already playing; it stays on its last frame. Any thread. Only while the screen is open:
    /// a screen that opens has all its animations at the start.
    /// </summary>
    public void Play()
    {
        if (animation.Repeats)
        {
            throw new InvalidOperationException($"the game plays \"{Name}\" by itself");
        }
        Interlocked.Exchange(ref startedMs, Environment.TickCount64);
    }

    /// <summary>
    /// The frame to show now, the first one being 0. False when the window already shows it, or the game plays the animation by itself.
    /// </summary>
    internal bool TakeFrame(out int frame)
    {
        frame = 0;
        if (animation.Repeats)
        {
            return false;
        }
        long started = Interlocked.Read(ref startedMs);
        if (started != NotPlayed)
        {
            long now = (Environment.TickCount64 - started) * PieceAnimation.FramesPerSecond / 1000;
            frame = (int)Math.Min(now, animation.FrameCount - 1);
        }
        bool changed = shownFrame != frame;
        shownFrame = frame;
        return changed;
    }

    internal override void Forget()
    {
        base.Forget();
        Interlocked.Exchange(ref startedMs, NotPlayed);
        shownFrame = null;
    }
}
