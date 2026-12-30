using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Prows;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Prows;

/// <summary>The cliff prows' rules (<see cref="CliffProwSites"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CliffProwTests : IDisposable
{
    private const int CellSpan = 5;
    private const int SitesChecked = 4;

    public CliffProwTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static List<CliffProw> Prows()
    {
        var prows = new List<CliffProw>();
        for (var gx = -CellSpan; gx < CellSpan && prows.Count < SitesChecked; gx++)
        for (var gz = -CellSpan; gz < CellSpan && prows.Count < SitesChecked; gz++)
            if (CliffProwSites.SiteAt(gx, gz) is { } prow) prows.Add(prow);
        Assert.NotEmpty(prows);
        return prows;
    }

    [Fact]
    public void AProwHangsTogetherAcrossItsChunksAndReachesOverOpenAir()
    {
        foreach (var prow in Prows())
        {
            var (minX, minZ, maxX, maxZ) = prow.Box;
            var (sizeX, sizeZ) = (maxX - minX + 1, maxZ - minZ + 1);
            var low = (int)(prow.Shape.Top - prow.Shape.FootDepth) - 40;
            var sizeY = (int)prow.Shape.Top + 40 - low;
            var solid = new bool[sizeX, sizeY, sizeZ];
            var overAir = 0;
            for (var x = 0; x < sizeX; x++)
            for (var z = 0; z < sizeZ; z++)
            {
                var column = ColumnCache.Get((minX + x) >> Chunk.SizeShift, (minZ + z) >> Chunk.SizeShift);
                var i = (((minX + x) & Chunk.SizeMask) << Chunk.SizeShift) | ((minZ + z) & Chunk.SizeMask);
                var banded = column.Funky is { } bands && bands.Solid[i] != UInt128.Zero;
                for (var y = 0; y < sizeY; y++)
                    solid[x, y, z] = banded ? FunkyColumns.IsSolid(column.Funky!.Base[i], column.Funky.Solid[i], low + y)
                        : low + y <= column.Heights[i];
                if (banded && column.Funky!.Cover?[i] == BandCover.Turf
                    && FunkyColumns.SolidBelow(column.Funky.Base[i], column.Funky.Solid[i], column.Heights[i]) != int.MaxValue)
                    overAir++;
            }
            Assert.True(overAir > prow.Shape.Reach, $"the prow at ({prow.Shape.X}, {prow.Shape.Z}) hangs over nothing");
            AssertGrounded(solid, prow);
        }
    }

    // Every solid cell joins the ground by its faces
    private static void AssertGrounded(bool[,,] solid, CliffProw prow)
    {
        var (sizeX, sizeY, sizeZ) = (solid.GetLength(0), solid.GetLength(1), solid.GetLength(2));
        var reached = new bool[sizeX, sizeY, sizeZ];
        var queue = new Queue<(int X, int Y, int Z)>();
        void Visit(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= sizeX || y >= sizeY || z >= sizeZ || !solid[x, y, z] || reached[x, y, z]) return;
            reached[x, y, z] = true;
            queue.Enqueue((x, y, z));
        }
        for (var x = 0; x < sizeX; x++)
        for (var z = 0; z < sizeZ; z++)
            Visit(x, 0, z);
        while (queue.TryDequeue(out var c))
        {
            Visit(c.X - 1, c.Y, c.Z);
            Visit(c.X + 1, c.Y, c.Z);
            Visit(c.X, c.Y - 1, c.Z);
            Visit(c.X, c.Y + 1, c.Z);
            Visit(c.X, c.Y, c.Z - 1);
            Visit(c.X, c.Y, c.Z + 1);
        }
        for (var x = 0; x < sizeX; x++)
        for (var y = 0; y < sizeY; y++)
        for (var z = 0; z < sizeZ; z++)
            Assert.True(!solid[x, y, z] || reached[x, y, z],
                $"rock floats at ({x}, {y}, {z}) of the prow at ({prow.Shape.X}, {prow.Shape.Z})");
    }

    [Fact]
    public void ALonePointUnderAProwAnswersWhatItsColumnHolds()
    {
        var points = new List<(int X, int Z)>();
        foreach (var prow in Prows())
            for (var along = -8f; along < prow.Shape.Reach + 8f; along += 11f)
            {
                var (x, z) = prow.At(along, 3f);
                points.Add(((int)MathF.Floor(x), (int)MathF.Floor(z)));
            }
        // With nothing known yet, so the answer is the point's own
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var heights = points.ConvertAll(p => GroundPoints.HeightAt(p.X, p.Z));
        for (var i = 0; i < points.Count; i++)
        {
            var (x, z) = points[i];
            var column = ColumnCache.GetHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            Assert.Equal(column[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)], heights[i]);
        }
    }
}
