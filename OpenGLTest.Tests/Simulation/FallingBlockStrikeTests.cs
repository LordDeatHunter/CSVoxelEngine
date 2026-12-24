using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// A falling cube meets a body under it once a fall, with the drop it had when it reached the body's top; a body beside
/// its column is missed, and the damage starts past the safe height and grows with the drop.
/// </summary>
public sealed class FallingBlockStrikeTests
{
    public FallingBlockStrikeTests() => TestContent.EnsureLoaded();

    // Drops sand from the cell at height y over a body on the floor, and returns every drop the body was hit with
    private static List<float> Hits(int y, float bodyX, bool water = false)
    {
        var chunks = water ? MobTestWorld.Pool(12) : MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var falling = new FallingBlockManager();
        falling.Spawn(new Vector3(4f, y, 4f), ContentRegistry.RequireBlock("sand").Id);
        var body = new object();
        var min = new Vector3(bodyX - 0.3f, 1f, 4.2f);
        var max = new Vector3(bodyX + 0.3f, 2.8f, 4.8f);
        var hits = new List<float>();
        falling.Strike = cube =>
        {
            if (cube.TryStrike(body, min, max, out var drop)) hits.Add(drop);
        };
        for (var i = 0; i < 600 && falling.Falling.Count > 0; i++)
            falling.Update(1f / 60f, chunks, new DropManager(), new FluidManager());
        return hits;
    }

    [Fact]
    public void ABodyUnderTheCubeIsHitOnceWithTheDropToItsHead()
    {
        // The cube's bottom starts at y = 10, the head is at 2.8
        var drop = Assert.Single(Hits(10, bodyX: 4.5f));
        Assert.Equal(7.2f, drop, 1);
    }

    [Fact]
    public void ABodyBesideTheColumnIsMissed() => Assert.Empty(Hits(10, bodyX: 6.5f));

    [Fact]
    public void ACubeSinkingThroughWaterHitsNobody() => Assert.Empty(Hits(8, bodyX: 4.5f, water: true));

    [Fact]
    public void DamageStartsPastTheSafeHeightAndGrowsWithTheDrop()
    {
        Assert.Equal(0, FallingBlockStrikes.PlayerDamage(1f));
        Assert.Equal(0, FallingBlockStrikes.PlayerDamage(SimulationConfig.FallingBlockSafeBlocks));
        var last = 0;
        for (var past = 1; past <= 5; past++)
        {
            var damage = FallingBlockStrikes.PlayerDamage(SimulationConfig.FallingBlockSafeBlocks + past);
            Assert.True(damage > last);
            last = damage;
        }
    }
}
