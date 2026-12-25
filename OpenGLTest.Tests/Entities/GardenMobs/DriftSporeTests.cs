using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>The drift spore's rules: it wanders widely sideways but keeps to a band round the height it was born at
/// wherever its target stands, and its bolt flies straight at where the target was.</summary>
public sealed class DriftSporeTests
{
    private const float Dt = 1f / 60f;

    public DriftSporeTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData(-30f)]
    [InlineData(0f)]
    [InlineData(4f)]
    [InlineData(60f)]
    public void ItNeverAimsOutsideItsHeightBand(float eyeOffset)
    {
        const float home = 20f;
        var height = DriftSpore.DriftHeight(home, home + eyeOffset);
        Assert.InRange(height, home - GardenMobConfig.SporeHeightBandBlocks, home + GardenMobConfig.SporeHeightBandBlocks);
    }

    [Fact]
    public void ItDriftsFarSidewaysAndLittleUpAndDownAndShootsStraightAtItsTarget()
    {
        const float home = 5f;
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = new GardenMobManager(chunks, EntityRegistry.TryGet);
        var drops = new DropManager();
        var spore = manager.Place(DriftSpore.EntityName, new Vector3(14.5f, home, 8.5f), default, spawnIn: false)!;
        var target = new StubTarget(StubTarget.EyeAt(new Vector3(6.5f, 1f, 8.5f)));

        var (sideways, low, high) = (0f, home, home);
        ThrownProjectile? bolt = null;
        for (var t = 0f; t < 15f; t += Dt)
        {
            var before = spore.Position;
            manager.Update(Dt, drops, [target]);
            var moved = spore.Position - before;
            sideways += new Vector2(moved.X, moved.Z).Length();
            (low, high) = (MathF.Min(low, spore.Position.Y), MathF.Max(high, spore.Position.Y));
            if (bolt != null || manager.Bolts.Count == 0) continue;
            bolt = manager.Bolts.Single();
            var toTarget = Vector3.Normalize(RealmMob.ChestOf(target.Eye) - bolt.Origin);
            Assert.True(Vector3.Dot(toTarget, Vector3.Normalize(bolt.Velocity)) > 0.99f, "the bolt missed where it aimed");
        }
        Assert.NotNull(bolt);
        // The bob rides on the height it steers to
        const float band = GardenMobConfig.SporeHeightBandBlocks + GardenMobConfig.SporeBobBlocks + 0.3f;
        Assert.InRange(low, home - band, home);
        Assert.InRange(high, home, home + band);
        Assert.True(sideways > 3f * (high - low), $"drifted {sideways} sideways over a band of {high - low}");
    }
}
