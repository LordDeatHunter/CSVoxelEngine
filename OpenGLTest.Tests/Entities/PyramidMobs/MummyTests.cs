using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.PyramidMobs;

/// <summary>The mummy's rules: fire hurts it more, it comes out of the sand only at night and sinks back by day (but
/// never in its pyramid), and a sunk mummy is gone without loot.</summary>
public sealed class MummyTests
{
    private const float Step = 0.05f;

    [Fact]
    public void A_mob_weak_to_burning_takes_more_of_its_damage_than_one_that_is_not()
    {
        TestContent.EnsureLoaded();
        var burning = StatusEffectRegistry.Require("burning");
        var plain = new StatusEffectSet();
        var weak = new StatusEffectSet();
        plain.Apply(burning, 1f);
        weak.Apply(burning, 1f);
        int plainDamage = 0, weakDamage = 0;
        for (var t = 0f; t < 6f; t += Step)
        {
            plainDamage += plain.Tick(Step, 200);
            weakDamage += weak.Tick(Step, 200, new HashSet<string> { "burning" });
        }
        Assert.True(plainDamage > 0);
        Assert.True(weakDamage > plainDamage);
        Assert.Contains("burning", EntityRegistry.Require(Mummy.EntityName).WeakTo);
    }

    [Theory]
    [InlineData(true, 0f, true)]
    [InlineData(true, 0.999f, false)]
    [InlineData(false, 0f, false)]
    public void A_mummy_surfaces_only_at_night_by_its_roll(bool night, float roll, bool surfaces) =>
        Assert.Equal(surfaces, PyramidMobRules.Surfaces(night, roll));

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void A_mummy_sinks_by_day_outside_every_pyramid(bool night, bool inPyramid, bool sinks) =>
        Assert.Equal(sinks, PyramidMobRules.Sinks(night, inPyramid));

    [Fact]
    public void A_sinking_mummy_goes_under_and_leaves_without_loot()
    {
        TestContent.EnsureLoaded();
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("sand").Id);
        var mobs = new CaveMobManager(null, null, null, mummyType: EntityRegistry.Require(Mummy.EntityName));
        var drops = new DropManager();
        var mummy = mobs.SpawnMummy(new Vector3(8.5f, 1f + PyramidMobConfig.MummyHeight * 0.5f, 8.5f), MummyEntrance.None)!;
        mummy.BeginSink();
        Assert.True(mummy.IsSinking);
        // A player somewhere about: a mob fades out of its hours only in a world someone plays in
        var watcher = new StubTarget(StubTarget.EyeAt(new Vector3(30.5f, 1f, 8.5f))) { IsFlying = true };
        for (var t = 0f; t < PyramidMobConfig.SinkSeconds + PyramidMobConfig.MummyDeathSeconds + 1f; t += Step)
            mobs.Update(Step, chunks, drops, [watcher]);
        Assert.Empty(mobs.Mobs);
        Assert.Empty(drops.Drops);
    }
}
