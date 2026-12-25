using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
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
                // Thorns are warned of by the seed that brings them
                if (mark.Kind != GardenMarkKind.ThornPatch)
                    Assert.True(mark.Total - mark.Run >= GardenBossConfig.MinAnnounceSeconds - 0.001f, $"{mark.Kind} warns too briefly");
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

    [Fact]
    public void BouldersComeDownUnderTheFightersFirstApartFromEachOtherAndNeverInAPillar()
    {
        var pillars = new[] { GardenFightRig.PillarAt(6f, 6f), GardenFightRig.PillarAt(-6f, -6f) };
        var arena = new GardenArena(GardenFightRig.Center, GardenFightRig.Half, GardenFightRig.Half, (int)GardenFightRig.Center.Y + 17, pillars);
        IMobTarget[] fighters = [GardenFightRig.FighterAt(3f, -9f), GardenFightRig.FighterAt(-10f, 4f)];
        for (var seed = 0; seed < 20; seed++)
        {
            var spots = BoulderFall.Spots(arena, fighters, GardenBossConfig.BoulderMax, new Random(seed));
            for (var i = 0; i < fighters.Length; i++)
                Assert.Equal(new Vector2(fighters[i].Eye.X, fighters[i].Eye.Z), spots[i]);
            Assert.All(spots, spot => Assert.True(arena.IsOpen(spot, 0.5f)));
            for (var i = 0; i < spots.Count; i++)
            for (var j = 0; j < i; j++)
                Assert.True(Vector2.Distance(spots[i], spots[j]) >= GardenBossConfig.BoulderSpacing);
        }
    }

    [Fact]
    public void ABoulderHangsInTheCeilingFallsFasterAndFasterAndIsDownWhenItsMarkRunsOut()
    {
        var mark = GardenMark.Boulder(GardenFightRig.Center, 17f, 2f);
        Assert.Null(mark.BoulderHeight);
        var heights = Enumerable.Range(1, 40).Select(step => (mark with { Left = 1f - step * 0.025f }).BoulderHeight)
            .OfType<float>().ToArray();
        var drops = heights.Zip(heights.Skip(1), (high, low) => high - low).ToArray();
        Assert.True(drops.Length > 2);
        Assert.All(drops, drop => Assert.True(drop > 0f));
        Assert.True(drops[^1] > drops[0]);
        Assert.Equal(0f, (mark with { Left = 0f }).BoulderHeight!.Value, 3);
    }

    [Fact]
    public void AWaveHitsOnceWhoeverStandsAndPassesUnderWhoeverJumps()
    {
        var standing = GardenFightRig.FighterAt(5f, 0f);
        var jumping = GardenFightRig.FighterAt(0f, 5f, height: 1f);
        jumping.IsGrounded = false;
        var rig = new GardenFightRig(OldBloom.EntityName, 12, [], standing, jumping);
        Assert.True(rig.RunUntil(() => !rig.Boss.Dormant, 5f));

        // While it still makes its entrance nothing else is on the floor
        rig.Boss.Lay(GardenMark.Wave(GardenFightRig.Center, GardenBossConfig.ShockwaveReach, 0.2f));
        rig.Run(1.2f);
        Assert.Equal(1, standing.HitsTaken);
        Assert.Equal(0, jumping.HitsTaken);
    }

    [Fact]
    public void AVineGoesOnceRoundAndHitsEachFighterItComesOverOnce()
    {
        var fighters = Enumerable.Range(0, 4)
            .Select(i => GardenFightRig.FighterAt(8f * MathF.Cos(i * 1.5f + 0.4f), 8f * MathF.Sin(i * 1.5f + 0.4f))).ToArray();
        var rig = new GardenFightRig(OldBloom.EntityName, 13, [], fighters);
        Assert.True(rig.RunUntil(() => !rig.Boss.Dormant, 5f));
        rig.Boss.Lay(GardenMark.Vine(GardenFightRig.Center, 0f, 1.5f, 15f, 0.2f, 1.6f));
        rig.Run(2.2f);
        Assert.All(fighters, fighter => Assert.Equal(1, fighter.HitsTaken));
    }
}
