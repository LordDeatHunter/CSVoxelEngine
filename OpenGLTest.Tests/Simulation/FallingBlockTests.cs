using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

public sealed class FallingBlockTests
{
    public FallingBlockTests() => TestContent.EnsureLoaded();

    private static (ChunkManager Chunks, FluidManager Fluids, DropManager Drops,
        FallingBlockManager Falling, ushort Stone, ushort Sand) Setup()
    {
        var chunks = new ChunkManager(null!);
        chunks.Chunks[Vector3.Zero] = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunks.Chunks[Vector3.Zero].IsBlockDataReady = true;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var sand = ContentRegistry.RequireBlock("sand").Id;
        return (chunks, new FluidManager(), new DropManager(),
            new FallingBlockManager(), stone, sand);
    }

    private static void SettleAll(FallingBlockManager falling, ChunkManager chunks,
        DropManager drops, FluidManager fluids)
    {
        for (var i = 0; i < 600 && falling.Falling.Count > 0; i++)
            falling.Update(1f / 60f, chunks, drops, fluids);
    }

    [Fact]
    public void ToppledSandFallsAndLandsOnTheFloor()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < 3; x++)
        for (var z = 0; z < 3; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(1, 3, 1, sand, 0);

        Assert.True(falling.TryTopple(chunks, fluids, 1, 3, 1));
        Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(1, 3, 1));
        Assert.Single(falling.Falling);

        SettleAll(falling, chunks, drops, fluids);

        Assert.Empty(falling.Falling);
        Assert.Equal(sand, chunks.GetBlockGlobal(1, 1, 1));
    }

    [Fact]
    public void ADisturbedSheetOfHangingGravelAllComesDownButWhatStandsStays()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        // A sheet hanging at y = 6 around a corner, one of its columns reaching a block lower and higher
        (int X, int Z)[] sheet = [(3, 3), (4, 3), (5, 3), (6, 3), (6, 4), (6, 5), (7, 5)];
        foreach (var (x, z) in sheet) chunk.SetBlockRaw(x, 6, z, sand, 0);
        chunk.SetBlockRaw(6, 5, 3, sand, 0);
        chunk.SetBlockRaw(6, 7, 3, sand, 0);
        // The next cell on stands on a stone post, and nothing past it is reached
        for (var y = 1; y <= 5; y++) chunk.SetBlockRaw(8, y, 5, stone, 0);
        chunk.SetBlockRaw(8, 6, 5, sand, 0);
        chunk.SetBlockRaw(9, 6, 5, sand, 0);

        // The block that was broken stood beside the sheet's first cell
        falling.Disturb(chunks, fluids, 2, 6, 3);
        for (var i = 0; i < 600; i++) falling.Update(1f / 60f, chunks, drops, fluids);

        foreach (var (x, z) in sheet) Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(x, 6, z));
        Assert.Equal(sand, chunks.GetBlockGlobal(8, 6, 5));
        Assert.Equal(sand, chunks.GetBlockGlobal(9, 6, 5));
        Assert.Empty(falling.Falling);

        // Nothing is lost on the way: every cube lies on the floor or dropped as an item
        var landed = 0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 1; y < 5; y++)
        for (var z = 0; z < Chunk.Size; z++)
            if (chunks.GetBlockGlobal(x, y, z) == sand) landed++;
        Assert.Equal(sheet.Length + 2, landed + drops.Drops.Count);
    }

    [Fact]
    public void ACollapseWaitsWhileTheAirIsFullOfCubes()
    {
        var (chunks, fluids, drops, falling, _, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 14, z, sand, 0);

        // Every cube touched off falls slowly out of the chunk, so none lands to make room
        falling.Disturb(chunks, fluids, 7, 13, 7);
        var most = 0;
        for (var i = 0; i < 40; i++)
        {
            falling.Update(1f / 60f, chunks, drops, fluids);
            most = System.Math.Max(most, falling.Falling.Count);
        }
        Assert.InRange(most, 2, SimulationConfig.FallCascadeMaxCubes);
    }

    [Fact]
    public void ARingOverItsFrameBudgetGoesOnNextFrameAndLosesNothing()
    {
        // The same hanging sheet with all the time it wants and with none: only how long it takes may differ
        var (freeFrames, freeMost, freeLeft, freeKept) = Collapse(System.TimeSpan.MaxValue);
        var (tightFrames, tightMost, tightLeft, tightKept) = Collapse(System.TimeSpan.Zero);

        Assert.True(freeMost > 1, "the sheet has no ring of several blocks, so nothing was over budget");
        Assert.Equal(1, tightMost);
        Assert.True(tightFrames > freeFrames);
        Assert.Equal(0, freeLeft);
        Assert.Equal(0, tightLeft);
        Assert.Equal(freeKept, tightKept);
    }

    // Brings down a hanging 9x9 sheet: the frames until its last block came loose, the most that came loose in one
    // frame, the blocks still hanging, and the blocks on the floor plus those that popped into drops
    private static (int Frames, int Most, int Left, int Kept) Collapse(System.TimeSpan budget)
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        falling.Cascade.FrameBudget = budget;
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        for (var x = 3; x < 12; x++)
        for (var z = 3; z < 12; z++)
            chunk.SetBlockRaw(x, 10, z, sand, 0);

        falling.Disturb(chunks, fluids, 7, 9, 7);
        var hanging = Count(10);
        int frames = 0, most = 0;
        for (var i = 1; i <= 1200; i++)
        {
            falling.Update(1f / 60f, chunks, drops, fluids);
            var now = Count(10);
            if (now < hanging) frames = i;
            most = System.Math.Max(most, hanging - now);
            hanging = now;
        }
        Assert.Empty(falling.Falling);
        var kept = drops.Drops.Count;
        for (var y = 1; y < 10; y++) kept += Count(y);
        return (frames, most, hanging, kept);

        int Count(int y)
        {
            var count = 0;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                if (chunks.GetBlockGlobal(x, y, z) == sand) count++;
            return count;
        }
    }

    [Fact]
    public void SandSlidesOffALonePillar()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < 5; x++)
        for (var z = 0; z < 5; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(2, 1, 2, stone, 0);
        chunk.SetBlockRaw(2, 3, 2, sand, 0);

        Assert.True(falling.TryTopple(chunks, fluids, 2, 3, 2));

        SettleAll(falling, chunks, drops, fluids);

        // A lone pillar always slides (0 of 8 neighbors): the cube must end up beside the
        // pillar on the floor, on an orthogonal side or a corner
        Assert.Empty(falling.Falling);
        Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(2, 3, 2));
        var landed = chunks.GetBlockGlobal(1, 1, 2) == sand ? (1, 1, 2)
            : chunks.GetBlockGlobal(3, 1, 2) == sand ? (3, 1, 2)
            : chunks.GetBlockGlobal(2, 1, 1) == sand ? (2, 1, 1)
            : chunks.GetBlockGlobal(2, 1, 3) == sand ? (2, 1, 3)
            : chunks.GetBlockGlobal(1, 1, 1) == sand ? (1, 1, 1)
            : chunks.GetBlockGlobal(3, 1, 1) == sand ? (3, 1, 1)
            : chunks.GetBlockGlobal(1, 1, 3) == sand ? (1, 1, 3)
            : (3, 1, 3);
        Assert.Equal(sand, chunks.GetBlockGlobal(landed.Item1, landed.Item2, landed.Item3));
    }

    [Fact]
    public void ToppledTowerConservesEveryCube()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < 7; x++)
        for (var z = 0; z < 7; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(3, 1, 3, sand, 0);
        chunk.SetBlockRaw(3, 2, 3, sand, 0);
        chunk.SetBlockRaw(3, 3, 3, sand, 0);

        // Mine the bottom cube out from under the tower, like RemoveBlock does
        Assert.True(chunk.RemoveBlockAt(new Vector3(3, 1, 3), chunks));
        Assert.True(falling.TryTopple(chunks, fluids, 3, 2, 3));
        Assert.Equal(2, falling.Falling.Count);

        SettleAll(falling, chunks, drops, fluids);

        // Two cubes toppled together: the batch is flagged a chain collapse, so the upper
        // stacks on the sand base and the tower rebuilds exactly with nothing lost
        Assert.Empty(falling.Falling);
        Assert.Empty(drops.Drops);
        Assert.Equal(sand, chunks.GetBlockGlobal(3, 1, 3));
        Assert.Equal(sand, chunks.GetBlockGlobal(3, 2, 3));
        var placed = 0;
        for (var x = 0; x < 7; x++)
        for (var y = 1; y < 6; y++)
        for (var z = 0; z < 7; z++)
        {
            if (chunks.GetBlockGlobal(x, y, z) != sand) continue;
            placed++;
            Assert.True(BlockType.IsSolid(chunks.GetBlockGlobal(x, y - 1, z)),
                $"sand at ({x},{y},{z}) stands on air");
        }
        Assert.Equal(2, placed);
    }

    [Fact]
    public void SevenTowerChainRebuildsFullyWithNoDrops()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < 9; x++)
        for (var z = 0; z < 9; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        for (var y = 1; y <= 7; y++)
            chunk.SetBlockRaw(4, y, 4, sand, 0);

        // Mine the base: the six cubes above come down as one flagged batch, so every one
        // stacks and the column rebuilds at y 1..6 with nothing avalanching or popping out
        Assert.True(chunk.RemoveBlockAt(new Vector3(4, 1, 4), chunks));
        Assert.True(falling.TryTopple(chunks, fluids, 4, 2, 4));
        Assert.Equal(6, falling.Falling.Count);
        Assert.All(falling.Falling, cube => Assert.True(cube.ChainCollapse));

        SettleAll(falling, chunks, drops, fluids);

        Assert.Empty(falling.Falling);
        Assert.Empty(drops.Drops);
        for (var y = 1; y <= 6; y++)
            Assert.Equal(sand, chunks.GetBlockGlobal(4, y, 4));
        Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(4, 7, 4));
    }

    [Fact]
    public void SandSlidesOffSandPillarLikeStone()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < 5; x++)
        for (var z = 0; z < 5; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(2, 1, 2, sand, 0);
        chunk.SetBlockRaw(2, 2, 2, sand, 0);
        chunk.SetBlockRaw(2, 3, 2, sand, 0);

        // Mine the middle out: the top cube drops onto a lone sand support ringed by
        // air, which always slides — sand slumps like stone instead of stacking
        Assert.True(chunk.RemoveBlockAt(new Vector3(2, 2, 2), chunks));
        Assert.True(falling.TryTopple(chunks, fluids, 2, 3, 2));

        // A lone grain is not a chain collapse, so it must slide rather than stack
        var lone = Assert.Single(falling.Falling);
        Assert.False(lone.ChainCollapse);

        SettleAll(falling, chunks, drops, fluids);

        Assert.Empty(falling.Falling);
        Assert.Empty(drops.Drops);
        Assert.Equal(sand, chunks.GetBlockGlobal(2, 1, 2));
        Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(2, 2, 2));
        var landed = chunks.GetBlockGlobal(1, 1, 2) == sand ? (1, 1, 2)
            : chunks.GetBlockGlobal(3, 1, 2) == sand ? (3, 1, 2)
            : chunks.GetBlockGlobal(2, 1, 1) == sand ? (2, 1, 1)
            : chunks.GetBlockGlobal(2, 1, 3) == sand ? (2, 1, 3)
            : chunks.GetBlockGlobal(1, 1, 1) == sand ? (1, 1, 1)
            : chunks.GetBlockGlobal(3, 1, 1) == sand ? (3, 1, 1)
            : chunks.GetBlockGlobal(1, 1, 3) == sand ? (1, 1, 3)
            : (3, 1, 3);
        Assert.Equal(sand, chunks.GetBlockGlobal(landed.Item1, landed.Item2, landed.Item3));
    }

    [Fact]
    public void SupportedSandNeverTopples()
    {
        var (chunks, fluids, _, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        chunk.SetBlockRaw(1, 0, 1, stone, 0);
        chunk.SetBlockRaw(1, 1, 1, sand, 0);

        Assert.False(falling.TryTopple(chunks, fluids, 1, 1, 1));
        Assert.Empty(falling.Falling);
        Assert.Equal(sand, chunks.GetBlockGlobal(1, 1, 1));
    }

    [Fact]
    public void LiveCubeBlocksItsCellForPlacement()
    {
        var (_, _, _, falling, _, sand) = Setup();
        falling.Spawn(new Vector3(2, 2, 2), sand);

        Assert.True(falling.OverlapsAny(2, 2, 2));
        Assert.False(falling.OverlapsAny(5, 5, 5));
    }

    [Fact]
    public void FallingCubeShovesPlayerAsideOneWay()
    {
        var (chunks, _, _, _, _, sand) = Setup();
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(1.5f, 1f, 1.5f), yaw: 0f, pitch: 0f);
        var cube = new FallingBlock(new Vector3(1.5f, 0.5f, 1.5f), sand);

        camera.PushOutOf(cube.Position, FallingBlock.HalfExtent, chunks);

        // Eye tied with the cube center goes -X by the full expulsion, clearing the body
        Assert.True(camera.Position.X < 1.5f);
        Assert.True(camera.Position.X + 0.3f <= 1.5f - FallingBlock.HalfExtent + 1e-4f);
        Assert.Equal(new Vector3(1.5f, 0.5f, 1.5f), cube.Position);
    }

    [Fact]
    public void WedgedCubeBreaksIntoDropsInsteadOfHovering()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        chunks.Chunks[Vector3.Zero].SetBlockRaw(1, 1, 1, stone, 0);
        falling.Spawn(new Vector3(1, 1, 1), sand);

        for (var i = 0; i < 400 && falling.Falling.Count > 0; i++)
            falling.Update(1f / 60f, chunks, drops, fluids);

        Assert.Empty(falling.Falling);
        var drop = Assert.Single(drops.Drops);
        Assert.Equal(sand, drop.BlockId);
    }

    [Fact]
    public void BeachBandRingsSeaLevel()
    {
        var sea = WorldGenerationConfig.SeaLevel;
        Assert.True(TerrainGenerator.IsBeachHeight(sea));
        Assert.True(TerrainGenerator.IsBeachHeight(sea + WorldGenerationConfig.BeachAboveSeaLevel));
        Assert.True(TerrainGenerator.IsBeachHeight(sea - WorldGenerationConfig.BeachBelowSeaLevel));
        Assert.False(TerrainGenerator.IsBeachHeight(sea + WorldGenerationConfig.BeachAboveSeaLevel + 1));
        Assert.False(TerrainGenerator.IsBeachHeight(sea - WorldGenerationConfig.BeachBelowSeaLevel - 1));
    }

    // Pure picker tests: a fake solidity grid around rest (0,2,0) on support (0,1,0),
    // so direction choice and clearance rules are pinned without running any physics.
    private static System.Func<int, int, int, bool> Grid(
        System.Collections.Generic.HashSet<(int X, int Y, int Z)> solid) =>
        (x, y, z) => solid.Contains((x, y, z));

    [Fact]
    public void BuriedSupportNeverSlides()
    {
        var solid = new System.Collections.Generic.HashSet<(int, int, int)>();
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            solid.Add((dx, 1, dz));
        Assert.Null(FallingBlock.PickSlideDirection(0, 2, 0, null, Grid(solid), new System.Random(1)));
    }

    [Fact]
    public void CommittedDirectionIsKeptWhileClear()
    {
        var solid = new System.Collections.Generic.HashSet<(int, int, int)> { (0, 1, 0), (0, 0, 0) };
        Assert.Equal((1, 0), FallingBlock.PickSlideDirection(
            0, 2, 0, (1, 0), Grid(solid), new System.Random(1)));
    }

    [Fact]
    public void CommittedDiagonalIsKeptWhileClear()
    {
        var solid = new System.Collections.Generic.HashSet<(int, int, int)> { (0, 1, 0), (0, 0, 0) };
        Assert.Equal((1, 1), FallingBlock.PickSlideDirection(
            0, 2, 0, (1, 1), Grid(solid), new System.Random(1)));
    }

    [Fact]
    public void HalfChanceSlidesAboutHalfTheTime()
    {
        // Four solid ring neighbors: every pick is a 50/50 roll, and every success lands on
        // a corner (the orthogonal below-sides are the solid ring itself)
        var solid = new System.Collections.Generic.HashSet<(int, int, int)>
            { (0, 1, 0), (1, 1, 0), (-1, 1, 0), (0, 1, 1), (0, 1, -1) };
        var rng = new System.Random(42);
        var slides = 0;
        for (var i = 0; i < 2000; i++)
        {
            var pick = FallingBlock.PickSlideDirection(0, 2, 0, null, Grid(solid), rng);
            if (pick.HasValue)
            {
                slides++;
                Assert.True(pick.Value.X != 0 && pick.Value.Z != 0);
            }
        }
        Assert.InRange(slides, 850, 1150);
    }

    [Fact]
    public void DiagonalNeedsItsNeighboringSidesClear()
    {
        // Only the (1,1) corner has an open target, but its neighboring side is walled and
        // every other side is shut: nothing may move
        var solid = new System.Collections.Generic.HashSet<(int, int, int)>
        {
            (0, 1, 0),
            (1, 2, 0), (-1, 2, 0), (0, 2, 1), (0, 2, -1), // orthogonal targets shut
            (-1, 2, 1), (-1, 2, -1), (1, 2, -1),          // other corner targets shut
        };
        Assert.Null(FallingBlock.PickSlideDirection(0, 2, 0, null, Grid(solid), new System.Random(1)));
    }

    [Fact]
    public void DiagonalNeedsHeadroomAboveTheMove()
    {
        // (1,1) is the only open corner target with clear sides, but a block hangs over it
        var solid = new System.Collections.Generic.HashSet<(int, int, int)>
        {
            (0, 1, 0),
            (1, 2, 0), (-1, 2, 0), (0, 2, 1), (0, 2, -1),
            (-1, 2, 1), (-1, 2, -1), (1, 2, -1),
            (1, 3, 1),
        };
        Assert.Null(FallingBlock.PickSlideDirection(0, 2, 0, null, Grid(solid), new System.Random(1)));
    }
}
