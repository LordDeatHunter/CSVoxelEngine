using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Hazards;

/// <summary>
/// Water hurts a kind that is weak to being soaked (<see cref="MobWater"/>, the magmaborn): standing or flowing it costs
/// the same every tick until the mob dies, being soaked goes on hurting it out of the water, a brush costs nothing, and
/// no other mob minds any of it.
/// </summary>
public sealed class MobWaterTests
{
    public MobWaterTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private static readonly Vector3 Spot = new(8.5f, 1.6f, 8.5f);

    private static StillMob Magmaborn() => new(Spot, "magmaborn");

    private static ChunkManager Dry() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // A stone floor under one layer of water of the given flow state (0: a source)
    private static ChunkManager Wet(byte state)
    {
        var chunks = Dry();
        var water = ContentRegistry.RequireBlock("water").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunks.Chunks[Vector3.Zero].SetBlockRaw(x, 1, z, water, state);
        return chunks;
    }

    private static void Stand(Mob mob, ChunkManager chunks, float seconds)
    {
        for (var t = 0f; t < seconds && !mob.IsDead; t += Dt) mob.UpdateHazards(Dt, chunks);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void StandingOrFlowingWaterHurtsItAtASteadyRateUntilItDies(byte state)
    {
        var chunks = Wet(state);
        var mob = Magmaborn();
        var bites = new List<(int Frame, int Lost)>();
        for (var frame = 0; !mob.IsDead; frame++)
        {
            Assert.True(frame * Dt < 120f, "it never died of the water");
            var before = mob.Health;
            mob.UpdateHazards(Dt, chunks);
            if (mob.Health < before && !mob.IsDead) bites.Add((frame, before - mob.Health));
        }

        Assert.True(bites.Count > 2, "the water killed it in a blow or two");
        Assert.All(bites, bite => Assert.Equal(bites[0].Lost, bite.Lost));
        for (var i = 2; i < bites.Count; i++)
            Assert.InRange(bites[i].Frame - bites[i - 1].Frame, bites[1].Frame - bites[0].Frame - 1, bites[1].Frame - bites[0].Frame + 1);
    }

    [Fact]
    public void AMobWaterDoesNotHurtStandsInItUnharmed()
    {
        var chunks = Wet(0);
        foreach (var kind in new[] { "goblin", "hellbrute", "cinder_knight" })
        {
            var mob = new StillMob(Spot, kind);
            Assert.True(StatusEffects.Apply(mob, MobWater.SoakedEffect));
            Stand(mob, chunks, 5f);
            Assert.True(mob.Health == mob.MaxHealth, $"water hurt {kind}");
        }
    }

    [Fact]
    public void ABrushShorterThanATickCostsNothing()
    {
        var mob = Magmaborn();
        for (var i = 0; i < 3; i++)
        {
            Stand(mob, Wet(0), MobConfig.MobWaterTickSeconds * 0.6f);
            Stand(mob, Dry(), Dt);
        }
        Assert.Equal(mob.MaxHealth, mob.Health);
    }

    [Fact]
    public void ASoakingGoesOnHurtingItMoreGentlyThanTheWaterUntilItDries()
    {
        var dry = Dry();
        var soaked = Magmaborn();
        Assert.True(StatusEffects.Apply(soaked, MobWater.SoakedEffect));
        Assert.True(MobWater.Scalds(soaked, dry));
        Stand(soaked, dry, 3f);
        var dripping = soaked.MaxHealth - soaked.Health;

        var standing = Magmaborn();
        Stand(standing, Wet(0), 3f);
        Assert.InRange(dripping, 1, standing.MaxHealth - standing.Health - 1);

        // Dried off it loses no more
        Stand(soaked, dry, 60f);
        Assert.False(MobWater.IsSoaked(soaked));
        var left = soaked.Health;
        Assert.True(left > 0, "one soaking alone killed it");
        Stand(soaked, dry, 5f);
        Assert.Equal(left, soaked.Health);
    }
}
