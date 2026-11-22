using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// Where a fire wisp may rise (<see cref="MobSpawner.TryFindLavaSpawn"/>): only over lava open to the air within the
/// search height of the player's feet, at that lava's top cell; never over dry ground or water.
/// </summary>
public sealed class FireWispSpawnTests
{
    public FireWispSpawnTests() => TestContent.EnsureLoaded();

    private const int Tries = 256;
    private const int HalfHeight = 12;

    // Pours `depth` cells of a fluid onto every column of the surface world whose pool and the air above it stay
    // inside the chunk that holds its ground
    private static ChunkManager Flooded(string fluid, int depth)
    {
        var chunks = MobTestWorld.Surface();
        var id = ContentRegistry.RequireBlock(fluid).Id;
        for (var cx = -3; cx <= 3; cx++)
        for (var cz = -3; cz <= 3; cz++)
        {
            var heights = ColumnCache.GetHeights(cx, cz);
            for (var lx = 0; lx < Chunk.Size; lx++)
            for (var lz = 0; lz < Chunk.Size; lz++)
            {
                var height = heights[(lx << Chunk.SizeShift) | lz];
                var local = height & Chunk.SizeMask;
                if (local + depth + 1 > Chunk.SizeMask) continue;
                var chunk = chunks.Chunks[new Vector3(cx, height >> Chunk.SizeShift, cz)];
                for (var y = 1; y <= depth; y++)
                    chunk.SetBlockRaw(lx, local + y, lz, id, 0);
            }
        }
        return chunks;
    }

    private static Vector3 Origin => new(8.5f, ColumnCache.GetHeights(0, 0)[(8 << Chunk.SizeShift) | 8] + 3f, 8.5f);

    [Fact]
    public void AWispRisesOnlyOverLavaAndAtItsTopCell()
    {
        var lava = Flooded("lava", depth: 2);
        Assert.True(MobSpawner.TryFindLavaSpawn(lava, Origin, 2f, 40f, Tries, HalfHeight, out var x, out var top, out var z));
        var heights = ColumnCache.GetHeights(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
        var ground = heights[VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
        Assert.Equal(ground + 2, top);
        Assert.True(BlockType.IsFluid(lava.GetBlockGlobal(x, top, z)));
        Assert.Equal(0, lava.GetBlockGlobal(x, top + 1, z));
    }

    [Fact]
    public void DryGroundAndWaterRaiseNone()
    {
        Assert.False(MobSpawner.TryFindLavaSpawn(MobTestWorld.Surface(), Origin, 2f, 40f, Tries, HalfHeight, out _, out _, out _));
        Assert.False(MobSpawner.TryFindLavaSpawn(Flooded("water", depth: 2), Origin, 2f, 40f, Tries, HalfHeight, out _, out _, out _));
    }

    // The wisps the wildlife manager raises by itself around a player standing at the origin for five minutes
    private static FireWisp[] RaisedOver(ChunkManager chunks)
    {
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require));
        var drops = new DropManager();
        var player = new StubTarget(Origin);
        const float dt = 1f / 20f;
        for (var t = 0f; t < 300f; t += dt)
            manager.Update(dt, chunks, drops, [player]);
        return manager.Mobs.OfType<FireWisp>().ToArray();
    }

    [Fact]
    public void TheManagerRaisesWispsOverOpenLavaAndTheyMakeItTheirHome()
    {
        var lava = Flooded("lava", depth: 2);
        var wisps = RaisedOver(lava);
        Assert.NotEmpty(wisps);
        foreach (var wisp in wisps)
        {
            // Lava lies under the spot it calls home, within its spawn lift
            var (x, y, z) = wisp.Home.BlockCell();
            var over = false;
            for (var down = 0; down <= 4 && !over; down++)
                over = lava.TryGetCell(x, y - down, z, out var id, out _) && BlockType.IsFluid(id);
            Assert.True(over, $"a wisp's home at {wisp.Home} is not over lava");
        }
    }

    [Fact]
    public void WithNoLavaAboutTheManagerRaisesNoWisp() => Assert.Empty(RaisedOver(MobTestWorld.Surface()));

    [Fact]
    public void LavaFartherAboveOrBelowThanTheSearchHeightRaisesNone()
    {
        var lava = Flooded("lava", depth: 2);
        foreach (var lift in new[] { 200f, -200f })
            Assert.False(MobSpawner.TryFindLavaSpawn(lava, Origin + new Vector3(0f, lift, 0f), 2f, 40f, Tries, HalfHeight,
                out _, out _, out _));
    }
}
