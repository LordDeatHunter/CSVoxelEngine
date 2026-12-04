using System;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// Mud: dirt turns to mud on its own random tick (<c>randomTick "soak"</c>) when water stands on it and enough
/// water fills its 26-neighborhood, never on the fluid's tick, never from water beside it alone or from a single
/// cell, and mud never dries back; and worldgen stamps mud wherever its water touches dirt.
/// </summary>
public sealed class MudTests
{
    public MudTests() => TestContent.EnsureLoaded();

    /// <summary>One loaded chunk: a stone floor with one dirt cell on it at (8, 1, 8), and a random tick over it.</summary>
    private sealed class Basin
    {
        public readonly ChunkManager Chunks = new(null!);
        public readonly FluidManager Fluids = new();
        public readonly RandomTickManager Ticks;
        public readonly Chunk Chunk = new(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        public readonly ushort Dirt = ContentRegistry.RequireBlock("dirt").Id;
        public readonly ushort Mud = ContentRegistry.RequireBlock("mud").Id;
        public readonly ushort Water = ContentRegistry.RequireBlock("water").Id;
        public readonly ushort Stone = ContentRegistry.RequireBlock("stone").Id;

        public Basin()
        {
            Chunks.Chunks[Vector3.Zero] = Chunk;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                Chunk.SetBlockRaw(x, 0, z, Stone, 0);
            Chunk.SetBlockRaw(8, 1, 8, Dirt, 0);
            Ticks = new RandomTickManager(new DropManager(), Fluids, new LeafDecayManager(), new FallingBlockManager(),
                new Random(5));
        }

        /// <summary>Fills (or empties) the 3x3 of sources over the dirt.</summary>
        public void Flood(bool present)
        {
            for (var x = 7; x <= 9; x++)
            for (var z = 7; z <= 9; z++)
                Chunk.SetBlockRaw(x, 2, z, present ? Water : BlockType.Air, present ? FluidState.Source : (byte)0);
        }

        public void TickDirt() => Ticks.ForceTick(Chunks, 8, 1, 8);

        public ushort DirtCell => Chunk.GetLocalBlock(8, 1, 8);
    }

    [Fact]
    public void SubmergedDirtTurnsToMudOnItsRandomTick()
    {
        var basin = new Basin();
        basin.Flood(true);

        basin.TickDirt();

        Assert.Equal(basin.Mud, basin.DirtCell);
    }

    [Fact]
    public void TheFluidTickNoLongerTurnsDirtToMud()
    {
        var basin = new Basin();
        basin.Flood(true);
        for (var x = 7; x <= 9; x++)
        for (var z = 7; z <= 9; z++)
            basin.Fluids.ScheduleAround(x, 2, z);

        for (var i = 0; i < 4; i++)
            basin.Fluids.Update(1f, basin.Chunks, new DropManager());

        Assert.Equal(basin.Dirt, basin.DirtCell);
    }

    [Fact]
    public void ASingleWaterCellOverDirtNeverTurnsIt()
    {
        var basin = new Basin();
        basin.Chunk.SetBlockRaw(8, 2, 8, basin.Water, FluidState.Source);
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (dx == 0 && dz == 0) continue;
            basin.Chunk.SetBlockRaw(8 + dx, 1, 8 + dz, basin.Stone, 0);
            basin.Chunk.SetBlockRaw(8 + dx, 2, 8 + dz, basin.Stone, 0);
        }

        for (var i = 0; i < 8; i++) basin.TickDirt();

        Assert.Equal(basin.Dirt, basin.DirtCell);
    }

    [Fact]
    public void WaterBesideDirtOpenToTheAirNeverTurnsIt()
    {
        var basin = new Basin();
        basin.Chunk.SetBlockRaw(9, 1, 8, basin.Water, FluidState.Source);
        basin.Chunk.SetBlockRaw(9, 2, 8, basin.Water, FluidState.Source);
        basin.Chunk.SetBlockRaw(7, 1, 8, basin.Water, FluidState.Source);

        for (var i = 0; i < 8; i++) basin.TickDirt();

        Assert.Equal(basin.Dirt, basin.DirtCell);
    }

    [Fact]
    public void MudStaysMudAfterTheWaterIsGone()
    {
        var basin = new Basin();
        basin.Flood(true);
        basin.TickDirt();
        Assert.Equal(basin.Mud, basin.DirtCell);

        basin.Flood(false);
        for (var i = 0; i < 8; i++) basin.TickDirt();

        Assert.Equal(basin.Mud, basin.DirtCell);
    }

    private static ChunkManager SubmergedStack(out ushort dirt, out ushort mud, out ushort water,
        out int centerX, out int centerY, out int centerZ)
    {
        dirt = ContentRegistry.RequireBlock("dirt").Id;
        mud = ContentRegistry.RequireBlock("mud").Id;
        water = ContentRegistry.RequireBlock("water").Id;

        centerX = 0;
        centerY = -1;
        centerZ = 0;
        var found = false;
        for (var r = 0; r <= 24 && !found; r++)
        for (var cx = -r; cx <= r && !found; cx++)
        for (var cz = -r; cz <= r && !found; cz++)
        {
            if (cx != -r && cx != r && cz != -r && cz != r) continue;
            var column = ColumnCache.Get(cx, cz);
            for (var i = 0; i < column.Heights.Length && !found; i++)
            {
                var lx = i >> Chunk.SizeShift;
                var lz = i & Chunk.SizeMask;
                var x = cx * Chunk.Size + lx;
                var z = cz * Chunk.Size + lz;
                var h = column.Heights[i];

                // A wet floor that is actually dirt: a lake or river bed in a forest. An ocean
                // floor wears sand and gravel instead, so it never turns to mud, and the bed has to
                // keep its water cell in the same chunk for the in-chunk neighbor test to see it.
                if ((h & Chunk.SizeMask) == Chunk.SizeMask) continue;
                if (column.DirtDepth[i] == 0) continue;
                if (column.Biomes[i] is not (Biome.Forest or Biome.Taiga)) continue;
                if (TerrainGenerator.IsBeachHeight(h)) continue;
                if (!TerrainGenerator.IsWaterColumn(x, z, column.Bed[i])) continue;

                found = true;
                centerX = cx;
                centerY = h >> Chunk.SizeShift;
                centerZ = cz;
            }
        }
        Assert.True(found, "No muddy sea floor near the origin.");

        var manager = new ChunkManager(null!);
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            manager.QueueChunk(new Vector3(centerX + dx, centerY, centerZ + dz));
        return manager;
    }

    /// <summary>
    /// How many of the 26 neighbors hold water. Ice counts: the snow pass runs after the mud pass,
    /// so a cold pond's single surface cell was water when the mud was stamped and only froze later.
    /// </summary>
    private static int CountWaterAround(ChunkManager manager, int x, int y, int z, ushort water, ushort ice)
    {
        var count = 0;
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (dx == 0 && dy == 0 && dz == 0) continue;
            var id = manager.GetBlockGlobal(x + dx, y + dy, z + dz);
            if (id == water || id == ice) count++;
        }
        return count;
    }

    [Fact]
    public void WorldgenSpawnsWaterTouchingDirtAsMud()
    {
        var manager = SubmergedStack(out var dirt, out var mud, out var water,
            out var cx, out var cy, out var cz);
        var mudCount = 0;
        var dirtCount = 0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var wx = cx * Chunk.Size + x;
            var wy = cy * Chunk.Size + y;
            var wz = cz * Chunk.Size + z;
            var id = manager.GetBlockGlobal(wx, wy, wz);
            if (id == mud)
            {
                mudCount++;
                if (y > 0 && y < Chunk.Size - 1)
                    Assert.True(CountWaterAround(manager, wx, wy, wz, water, TerrainGenerator.IceBlock) > 0);
            }
            else if (id == dirt)
            {
                dirtCount++;
            }
        }
        Assert.True(mudCount > 0, "No mud spawned on the sea floor.");
    }

    [Fact]
    public void WorldgenTurnsAllInteriorWaterTouchingDirtToMud()
    {
        var manager = SubmergedStack(out var dirt, out _, out var water,
            out var cx, out var cy, out var cz);
        var chunk = manager.Chunks[new Vector3(cx, cy, cz)];
        for (var x = 1; x < Chunk.Size - 1; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 1; z < Chunk.Size - 1; z++)
        {
            if (chunk.GetLocalBlock(x, y, z) != dirt) continue;
            Assert.Equal(0, CountWaterAround(manager,
                cx * Chunk.Size + x, cy * Chunk.Size + y, cz * Chunk.Size + z, water,
                TerrainGenerator.IceBlock));
        }
    }
}
