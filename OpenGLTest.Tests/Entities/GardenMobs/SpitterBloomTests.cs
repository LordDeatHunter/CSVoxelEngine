using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>The spitter bloom's rules: it grows only where a block holds it, never leaves its spot, shuts after each spit
/// and is harder to hurt while shut, and dies with the block it grows from.</summary>
public sealed class SpitterBloomTests
{
    private const float Dt = 1f / 60f;

    private readonly ChunkManager _chunks;
    private readonly GardenMobManager _manager;
    private readonly DropManager _drops = new();

    public SpitterBloomTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        _manager = new GardenMobManager(_chunks, EntityRegistry.TryGet);
    }

    private SpitterBloom CeilingBloom()
    {
        _chunks.Chunks[Vector3.Zero].SetBlockRaw(8, 6, 8, ContentRegistry.RequireBlock("stone").Id, 0);
        Assert.True(_manager.TrySpawn(SpitterBloom.EntityName, new Vector3(8.5f, 5f, 8.5f), out var mob));
        return Assert.IsType<SpitterBloom>(mob);
    }

    [Fact]
    public void ItGrowsFromWhateverHoldsItAndNowhereInOpenAir()
    {
        Assert.False(_manager.TrySpawn(SpitterBloom.EntityName, new Vector3(8.5f, 5f, 8.5f)));
        Assert.Empty(_manager.Mobs);

        var hanging = CeilingBloom();
        Assert.Equal(GardenFace.Ceiling, hanging.Face);
        Assert.True(hanging.HeadPoint.Y < 6f, "a hanging bloom's head is under the block it grows from");
    }

    [Fact]
    public void ItSpitsThenShutsHarderToHurtAndOpensAgainWithoutEverMoving()
    {
        Assert.True(_manager.TrySpawn(SpitterBloom.EntityName, new Vector3(8.5f, 1f, 8.5f), out var mob));
        var bloom = Assert.IsType<SpitterBloom>(mob);
        var target = new StubTarget(StubTarget.EyeAt(new Vector3(16.5f, 1f, 8.5f)));
        var at = bloom.Position;
        var open = bloom.ScaleDamage(100, target.Eye);

        bool spat = false, shut = false, reopened = false;
        for (var t = 0f; t < 12f && !reopened; t += Dt)
        {
            _manager.Update(Dt, _drops, [target]);
            spat |= _manager.Seeds.Count > 0;
            Assert.True(Vector3.Distance(at, bloom.Position) < 1e-3f, "a rooted bloom moved");
            if (bloom.IsShut)
            {
                Assert.True(spat, "it shut before it spat");
                Assert.True(bloom.ScaleDamage(100, target.Eye) < open);
                shut = true;
            }
            else
            {
                reopened = shut;
            }
        }
        Assert.True(reopened, $"spat {spat}, shut {shut}, never opened again");
        Assert.Equal(open, bloom.ScaleDamage(100, target.Eye));
    }

    [Fact]
    public void ItDiesWithTheBlockItGrowsFrom()
    {
        var bloom = CeilingBloom();
        var watcher = new StubTarget(StubTarget.EyeAt(new Vector3(20.5f, 1f, 8.5f))) { IsFlying = true };
        for (var t = 0f; t < 1f; t += Dt) _manager.Update(Dt, _drops, [watcher]);
        Assert.False(bloom.IsDying);

        _chunks.Chunks[Vector3.Zero].SetBlockRaw(8, 6, 8, 0, 0);
        for (var t = 0f; t < 1f; t += Dt) _manager.Update(Dt, _drops, [watcher]);
        Assert.True(bloom.IsDying);
    }
}
