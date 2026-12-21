using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace VoxelEngine.Tests.Core;

public sealed class FrameArmsTests
{
    [Fact]
    public void EveryArmGetsTheSameUnbrokenRunOfFrames()
    {
        const int arms = 3;
        var runs = new List<(int Arm, int Length)>();
        for (long frame = 0; frame < FrameArms.BlockFrames * arms * 2; frame++)
        {
            var arm = FrameArms.ArmOf(frame, arms);
            if (runs.Count > 0 && runs[^1].Arm == arm) runs[^1] = (arm, runs[^1].Length + 1);
            else runs.Add((arm, 1));
        }

        Assert.All(runs, run => Assert.Equal(FrameArms.BlockFrames, run.Length));
        Assert.Equal(Enumerable.Range(0, arms).Concat(Enumerable.Range(0, arms)), runs.Select(run => run.Arm));
    }

    [Fact]
    public void ACountGivesUnnamedArmsAndAListKeepsEachGraphicsSpecWhole()
    {
        Assert.Equal(["", ""], FrameArms.Parse("2"));
        Assert.Equal(["high", "high,shadows=off"], FrameArms.Parse("high; high,shadows=off"));
        Assert.Empty(FrameArms.Parse(null));
    }
}
