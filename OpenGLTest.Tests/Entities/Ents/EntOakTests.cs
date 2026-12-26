using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Entities.Ents;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.Entities.Ents;

/// <summary>
/// The oak a sleeping ent passes for (<see cref="EntOak"/>): a grown one on the ent's own cell, the same for everybody who
/// looks at it, with a bare trunk where the ent's tells lie; its crown leaves room for what already stands there; and its
/// mesh (<see cref="EntOakMesh"/>) is the chunk mesher's, tinted by the columns of the world it is drawn in.
/// </summary>
public sealed class EntOakTests
{
    // On a chunk corner, inside one, and below zero
    private static readonly (int X, int Y, int Z)[] Feet = [(0, 64, 0), (8, 71, 9), (-37, 66, 122), (1205, 80, -911)];

    public EntOakTests() => TestContent.EnsureLoaded();

    private static bool IsWood(TreeCell cell) => BlockType.IsTreeWood(cell.Block);

    [Fact]
    public void ItIsOneOakPerCellGrownFromTheGroundUp()
    {
        var shapes = new HashSet<string>();
        foreach (var (x, y, z) in Feet)
        {
            var oak = EntOak.Grow(x, y, z);
            Assert.Equal(oak, EntOak.Grow(x, y, z));
            Assert.Contains(oak, IsWood);
            Assert.Contains(oak, cell => !IsWood(cell));
            Assert.All(oak, cell => Assert.True(cell.Y >= y, "nothing of it lies in the ground"));
            // The site search kept this much sky clear over the ground it stands on
            Assert.True(oak.Max(cell => cell.Y) - (y - 1) <= ForestEntConfig.CrownTop);
            shapes.Add(string.Join(';', oak.Select(cell => (cell.X - x, cell.Y - y, cell.Z - z))));
        }
        Assert.True(shapes.Count > 1, "every ent would be the same tree");
    }

    [Fact]
    public void TheTrunkIsABareFullLogWhereItsTellsLie()
    {
        foreach (var (x, y, z) in Feet)
        {
            var low = EntOak.Grow(x, y, z).Where(cell => cell.Y < y + ForestEntConfig.TellBlocks).ToList();
            Assert.Equal(ForestEntConfig.TellBlocks, low.Count);
            Assert.All(low, cell =>
            {
                Assert.True(IsWood(cell));
                Assert.Equal((x, z), (cell.X, cell.Z));
                Assert.True(WoodState.IsFullCube(cell.State));
            });
        }
    }

    [Fact]
    public void ItsLeavesLeaveRoomForWhatStandsInTheirCellsAndItsWoodDoesNot()
    {
        var oak = EntOak.Grow(8, 64, 8);
        var chunks = new ChunkManager(null!);
        // Nothing loaded: the whole tree
        Assert.Equal(oak, EntOak.Standing(oak, chunks));

        foreach (var at in oak.Select(cell => new Vector3(cell.X >> Chunk.SizeShift, cell.Y >> Chunk.SizeShift, cell.Z >> Chunk.SizeShift)).Distinct())
            chunks.Chunks[at] = new Chunk(null!, at, generateBlockData: false) { IsBlockDataReady = true };
        Assert.Equal(oak, EntOak.Standing(oak, chunks));

        var stone = ContentRegistry.RequireBlock("stone").Id;
        var leaf = oak.First(cell => !IsWood(cell));
        var wood = oak.Last(IsWood);
        foreach (var cell in (TreeCell[]) [leaf, wood])
            chunks.ChunkAt(cell.X, cell.Y, cell.Z)!.SetBlockRaw(cell.X & Chunk.SizeMask, cell.Y & Chunk.SizeMask,
                cell.Z & Chunk.SizeMask, stone, 0);
        Assert.Equal(oak.Where(cell => cell != leaf), EntOak.Standing(oak, chunks));
    }

    [Fact]
    public void ItsPartsHoldEveryVisibleQuadOfTheChunkMesherOnceAboutItsFoot()
    {
        var oak = EntOak.Grow(0, 64, 0);
        var columns = new UniformColumns(0.5f, 0.5f);
        var origin = new Vector3(0.5f, 64f, 0.5f);
        var mesh = EntOakMesh.Build(oak, origin, columns);
        var chunks = CellBatchMesher.Build(oak, columns);

        EntOakMesh.Part[] parts = [mesh.Wood, mesh.Leaves, mesh.Fins];
        var visible = chunks.SelectMany(chunk => chunk.Indices.Take(chunk.Indices.Count - chunk.CasterIndexCount)
            .Select(index => chunk.Vertices[(int)index].Position - origin));
        var drawn = parts.SelectMany(part => part.Indices.Select(index => part.Vertices[(int)index].Position));
        Assert.Equal(Sorted(visible), Sorted(drawn));

        // The wood stays when the leaves shrink away, so neither may hold any of the other
        Assert.NotEmpty(mesh.Wood.Indices);
        Assert.NotEmpty(mesh.Leaves.Indices);
        Assert.All(mesh.Wood.Vertices, vertex => Assert.False(vertex.IsSwaying || vertex.IsBiomeTinted));
        Assert.All(mesh.Leaves.Vertices.Concat(mesh.Fins.Vertices), vertex => Assert.True(vertex.IsSwaying && vertex.IsBiomeTinted));
        Assert.All(mesh.Leaves.Vertices, vertex => Assert.False(BlockType.IsFringeLayer(vertex.Layer)));
    }

    private static List<Vector3> Sorted(IEnumerable<Vector3> points) =>
        points.OrderBy(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z).ToList();

    [Fact]
    public void ItsLeavesTakeTheirColorFromTheColumnsOfItsWorldAndWaitForThem()
    {
        var oak = EntOak.Grow(8, 64, 8);
        var (cold, warm) = (new UniformColumns(0.1f, 0.9f), new UniformColumns(0.9f, 0.1f));
        Assert.True(EntOak.HasColumns(oak, cold));
        Assert.False(EntOak.HasColumns(oak, new UniformColumns(0.1f, 0.9f) { Missing = (0, 0) }));
        // A neighbor column the crown does not reach still tints its edge
        Assert.False(EntOak.HasColumns(oak, new UniformColumns(0.1f, 0.9f) { Missing = (1, 1) }));

        Assert.True(BiomeTint.TryCellTint(cold, BiomeTintPalette.Foliage, 8, 8, out var coldTint));
        Assert.True(BiomeTint.TryCellTint(warm, BiomeTintPalette.Foliage, 8, 8, out var warmTint));
        Assert.True(Vector3.Distance(coldTint, warmTint) > 0.02f);
        var (coldLeaves, warmLeaves) = (Color(cold), Color(warm));
        // The same shade on both, so the two crowns differ as the two climates do, but for the rounding of a color byte
        for (var channel = 0; channel < 3; channel++)
            Assert.InRange(coldLeaves[channel] / warmLeaves[channel] / (coldTint[channel] / warmTint[channel]), 0.9f, 1.1f);

        Vector3 Color(IColumnSource columns)
        {
            var leaves = EntOakMesh.Build(oak, Vector3.Zero, columns).Leaves.Vertices;
            var sum = leaves.Aggregate(Vector3.Zero, (total, vertex) => total + new Vector3(vertex.PackedColor & 0xFF,
                vertex.PackedColor >> 8 & 0xFF, vertex.PackedColor >> 16 & 0xFF));
            return sum / leaves.Count;
        }
    }

    // Level ground under one climate everywhere, as a client holds it, with one column that may not have arrived
    private sealed class UniformColumns(float warmth, float wetness) : IColumnSource
    {
        public (int X, int Z)? Missing { get; init; }

        public bool IsReady(int chunkX, int chunkZ) => Missing != (chunkX, chunkZ);

        public bool TryGet(int chunkX, int chunkZ, out ColumnTerrain terrain)
        {
            var heights = new int[Chunk.Size * Chunk.Size];
            Array.Fill(heights, 63);
            var water = new int[Chunk.Size * Chunk.Size];
            Array.Fill(water, VoxelEngine.WorldGen.TerrainGenerator.NoWater);
            terrain = new ColumnTerrain(heights, water, warmth, wetness);
            return IsReady(chunkX, chunkZ);
        }
    }
}
