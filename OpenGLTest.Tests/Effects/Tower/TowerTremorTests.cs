using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Effects.Tower;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Effects.Tower;

/// <summary>
/// A defeated tower trembling before it collapses (<see cref="TowerTremor"/>, <see cref="TowerTremorEffects"/>): it begins in
/// sight of the scene, only grows from there and stops when the collapse takes over, and its dust runs off its own stone.
/// </summary>
public sealed class TowerTremorTests
{
    private const int Center = 8;
    private const int Radius = 6;
    private const int Roof = 9;

    public TowerTremorTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ItBeginsWhileTheForcefieldGoesAndGrowsUntilTheCollapse()
    {
        Assert.Equal(0f, TowerTremor.Strength(TowerSceneConfig.DissolveFromSeconds));
        Assert.True(TowerTremor.Strength(TowerSceneConfig.DissolveToSeconds) > 0f);
        Assert.Equal(0f, TowerTremor.Strength(TowerSceneConfig.EndSeconds));

        var before = 0f;
        for (var t = TowerSceneConfig.TremorFromSeconds; t < TowerSceneConfig.EndSeconds; t += 0.05f)
        {
            var strength = TowerTremor.Strength(t);
            Assert.InRange(strength, before, 1f);
            before = strength;
        }
        Assert.True(before > TowerTremor.Strength(TowerSceneConfig.ShowSeconds), "it did not grow once the camera was back");
    }

    [Fact]
    public void DustRunsOffItsOwnStoneOnlyWhileItTrembles()
    {
        var (chunks, chunk) = MeshTestWorld.WalledArea();
        var bricks = ContentRegistry.RequireBlock("tower_bricks").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var out2 = (x - Center) * (x - Center) + (z - Center) * (z - Center);
            if (out2 is < 9 or > 20) continue;
            for (var y = 1; y < Roof + WorldGenerationConfig.TowerParapetHeight; y++) chunk.SetBlockRaw(x, y, z, bricks, 0);
        }
        var towers = new TowerManager(null);
        var record = towers.Track(TowerRecord.Mirror((0, 0), Center, Center, Radius, [(0, Roof, 0, 0, true, [])],
            TowerAltarState.Defeated, TowerSceneConfig.HitSeconds));
        var camera = new Camera(null, null, new Vector3(Center, 6f, Center - 12f));
        var puffs = new FireParticleSystem();
        var tremor = new TowerTremorEffects(camera, towers, chunks, new WorldSounds(null, false), puffs, new BlockDebrisSystem(),
            () => 0d);

        tremor.Update(0.5f);
        Assert.Empty(puffs.Particles);
        Assert.Equal(TowerTremble.None, tremor.Shown);

        record.DomeSeconds = (TowerSceneConfig.ShowSeconds + TowerSceneConfig.EndSeconds) * 0.5f;
        tremor.Update(0.5f);
        Assert.NotEqual(TowerTremble.None, tremor.Shown);
        Assert.NotEmpty(puffs.Particles);
        // Every puff starts in the open, right beside a brick
        foreach (var puff in puffs.Particles)
        {
            var (x, y, z) = puff.Position.BlockCell();
            Assert.False(BlockType.IsSolid(chunks.GetBlockGlobal(x, y, z)));
            var beside = false;
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
                beside |= chunks.GetBlockGlobal(x + dx, y, z + dz) == bricks;
            Assert.True(beside, $"dust in the air at {puff.Position}");
        }

        var shed = puffs.Particles.Count;
        record.DomeSeconds = TowerSceneConfig.EndSeconds;
        tremor.Update(0.5f);
        Assert.Equal(shed, puffs.Particles.Count);
        Assert.Equal(TowerTremble.None, tremor.Shown);
    }
}
