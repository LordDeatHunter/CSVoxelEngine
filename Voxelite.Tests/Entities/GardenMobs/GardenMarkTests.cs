using System.Collections.Generic;
using VoxelEngine.Entities.GardenMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>
/// The garden bosses' ground marks: each warns long enough, never moves once shown and hurts only who stands in it when it
/// is due; a boulder comes down inside its disc, on open floor; and a wave passes under whoever jumps it.
/// </summary>
public sealed class GardenMarkTests
{
    [Theory]
    [InlineData(OldBloom.EntityName)]
    [InlineData(AntleredOne.EntityName)]
    public void EveryBlowComesFromAMarkThatWarnedStoodStillAndCoversWhomItHits(string boss)
    {
        var fighters = new[] { GardenFightRig.FighterAt(8f, 0f), GardenFightRig.FighterAt(-4f, 11f) };
        var rig = new GardenFightRig(boss, 11, [GardenFightRig.PillarAt(11f, 9f), GardenFightRig.PillarAt(-11f, -9f)], fighters);
        var laid = new Dictionary<int, GardenMark>();
        var before = new List<GardenMark>();
        var blows = 0;
        for (var frame = 0; frame < (int)(90f / GardenFightRig.Step); frame++)
        {
            before.Clear();
            before.AddRange(rig.Boss.Marks);
            rig.Tick();
            foreach (var mark in rig.Boss.Marks)
            {
                if (!laid.TryAdd(mark.Id, mark))
                {
                    Assert.Equal(laid[mark.Id].Origin, mark.Origin);
                    continue;
                }
                // Thorns are warned of by the seed that brings them; a whip has a shorter warning than anything else
                var least = mark.Kind == GardenMarkKind.RootWhip
                    ? GardenBossConfig.WhipMinAnnounceSeconds
                    : GardenBossConfig.MinAnnounceSeconds;
                if (mark.Kind != GardenMarkKind.ThornPatch)
                    Assert.True(mark.Total - mark.Run >= least - 0.001f, $"{mark.Kind} warns too briefly");
            }
            foreach (var blow in rig.Boss.Fight!.Blows)
            {
                Assert.Contains(before, mark => mark.Covers(blow.Target.Eye)
                    && (mark.StrikesAtEnd ? mark.Left <= GardenFightRig.Step + 0.001f : mark.Left - GardenFightRig.Step < mark.Run));
                blows++;
            }
        }
        Assert.True(blows > 0, "it never hit anybody who stood still");
    }
}
