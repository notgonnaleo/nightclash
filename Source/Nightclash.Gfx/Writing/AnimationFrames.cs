using System.Drawing;
using Nightclash.Shared.UI.Models;

namespace Nightclash.Gfx.Writing;

/// <summary>
/// Works out the frames between the marks of an animation.
/// </summary>
internal static class AnimationFrames
{
    /// <summary>
    /// The value at a frame. Before the first mark it is the first one's, after the last mark the last one's; `still` without marks.
    /// </summary>
    public static double GetValue(AnimationMark[] marks, int frame, double still)
    {
        if (marks.Length == 0)
        {
            return still;
        }
        int next = Array.FindIndex(marks, mark => mark.Frame > frame);
        if (next == -1)
        {
            return marks[^1].Value;
        }
        if (next == 0)
        {
            return marks[0].Value;
        }

        AnimationMark before = marks[next - 1];
        AnimationMark after = marks[next];
        double part = (double)(frame - before.Frame) / (after.Frame - before.Frame);
        double eased = after.Ease switch
        {
            MarkEase.Out => 1 - (1 - part) * (1 - part),
            MarkEase.In => part * part,
            MarkEase.Hold => 0,
            _ => part,
        };
        return before.Value + (after.Value - before.Value) * eased;
    }

    /// <summary>
    /// The same for a color. Null without marks: the piece keeps its own.
    /// </summary>
    public static Color? GetColor(ColorMark[] marks, int frame)
    {
        if (marks.Length == 0)
        {
            return null;
        }
        return Color.FromArgb(GetPart(color => color.R), GetPart(color => color.G), GetPart(color => color.B));

        int GetPart(Func<Color, byte> getPart)
        {
            AnimationMark[] values = [.. marks.Select(mark => new AnimationMark { Frame = mark.Frame, Value = getPart(GameTags.GetColor(mark.Value)), Ease = mark.Ease })];
            return (int)Math.Round(GetValue(values, frame, 0));
        }
    }
}
