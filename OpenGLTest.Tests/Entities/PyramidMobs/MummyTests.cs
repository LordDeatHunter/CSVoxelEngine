using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.PyramidMobs;

/// <summary>The mummy's rules: fire hurts it more, it sinks back by day (never in its pyramid, and one that rose by day only
/// once its saved leave is spent), and a sunk mummy is gone without loot.</summary>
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
    [InlineData(false, false, 0f, true)]
    [InlineData(false, true, 0f, false)]
    [InlineData(true, false, 0f, false)]
    [InlineData(false, false, 5f, false)]
    public void A_mummy_sinks_by_day_outside_every_pyramid_once_its_leave_is_spent(bool night, bool inPyramid, float leave,
        bool sinks) =>
        Assert.Equal(sinks, PyramidMobRules.Sinks(night, inPyramid, leave));

    [Fact]
    public void A_mummy_that_rose_by_day_keeps_its_leave_across_a_save_and_the_day_takes_it_once_spent()
    {
        TestContent.EnsureLoaded();
        var type = EntityRegistry.Require(Mummy.EntityName);
        var riser = new Mummy(type, Vector3.Zero, MummyEntrance.Sand);
        riser.KeepOutFor(PyramidMobConfig.DayRiserStaySeconds);
        var night = new Mummy(type, Vector3.Zero, MummyEntrance.Sand);

        // Saved: the riser's leave goes with it, a night mummy carries none
        var json = JsonSerializer.Serialize(MobSaveCodec.Capture(riser, null), PlayerSaveCodec.Options);
        var saved = JsonSerializer.Deserialize<EntitySaveData.MobData>(json, PlayerSaveCodec.Options)!;
        Assert.Equal(riser.DayLeave, saved.DayLeave);
        Assert.Null(MobSaveCodec.Capture(night, null).DayLeave);

        // Restored, it stays out under the sun until the leave runs down, then the day takes it
        var restored = new Mummy(type, Vector3.Zero, MummyEntrance.None);
        restored.KeepOutFor(saved.DayLeave!.Value);
        Assert.False(PyramidMobRules.Sinks(night: false, inPyramid: false, restored.DayLeave));
        restored.SpendLeave(PyramidMobConfig.DayRiserStaySeconds * 0.5f);
        Assert.False(PyramidMobRules.Sinks(night: false, inPyramid: false, restored.DayLeave));
        restored.SpendLeave(PyramidMobConfig.DayRiserStaySeconds);
        Assert.True(PyramidMobRules.Sinks(night: false, inPyramid: false, restored.DayLeave));
        Assert.True(PyramidMobRules.Sinks(night: false, inPyramid: false, night.DayLeave));
    }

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

    [Fact]
    public void One_that_rose_inside_a_pyramid_hits_harder_than_one_out_on_the_sand_and_does_so_again_once_restored()
    {
        TestContent.EnsureLoaded();
        var type = EntityRegistry.Require(Mummy.EntityName);
        var sand = new Mummy(type, Vector3.Zero, MummyEntrance.Sand);
        var guard = new Mummy(type, Vector3.Zero, MummyEntrance.Rise);
        Assert.True(guard.StrikeDamage > sand.StrikeDamage);

        var restored = new Mummy(type, Vector3.Zero, MummyEntrance.None);
        Assert.Equal(sand.StrikeDamage, restored.StrikeDamage);
        restored.GuardPyramid();
        Assert.Equal(guard.StrikeDamage, restored.StrikeDamage);
    }
}
