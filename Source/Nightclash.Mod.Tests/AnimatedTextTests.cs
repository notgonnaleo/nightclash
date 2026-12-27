using Nightclash.Shared;

namespace Nightclash.Mod.Tests;

public class AnimatedTextTests
{
    public static TheoryData<string> Layouts => [.. ScreenLayouts.All.Select(layout => layout.FileName)];

    [Theory]
    [MemberData(nameof(Layouts))]
    public void TheMarksGoFromTheFirstFrameToTheLast(string fileName)
    {
        ScreenLayout layout = ScreenLayouts.All.Single(entry => entry.FileName == fileName);

        Assert.All(layout.Animations, animation =>
        {
            int[] frames = [.. animation.Marks.Select(mark => mark.Frame)];
            Assert.Equal(frames.Distinct().Order(), frames);
            Assert.Equal(0, frames[0]);
            Assert.Equal(animation.FrameCount - 1, frames[^1]);
        });
    }

    [Fact]
    public void WhatTheModPlaysIsNotSeenBeforeAndAfter()
    {
        AnimatedText point = ScreenLayouts.AnimationTest.Animations.Single(animation => !animation.PlaysByItself);

        Assert.Equal(0, point.Marks[0].Opacity);
        Assert.Equal(0, point.Marks[^1].Opacity);
    }
}
