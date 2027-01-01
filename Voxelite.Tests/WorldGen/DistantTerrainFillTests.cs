using System;
using System.Numerics;
using VoxelEngine.Lod.Cells;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>The fill the outermost far-LOD ring reads (<see cref="DistantTerrainFill"/>) stands for the real one: seen a
/// chunk a block, the land it makes is the land that generates there.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DistantTerrainFillTests
{
    [Theory]
    [InlineData(200, 40)]
    [InlineData(-260, 120)]
    [InlineData(-400, -300)]
    public void AChunkSeenAsOneBlockIsSolidWhereTheRealOneIs(int baseCx, int baseCz)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
        int cells = 0, differ = 0;
        for (var cx = baseCx; cx < baseCx + 5; cx++)
        for (var cz = baseCz; cz < baseCz + 5; cz++)
        {
            var column = ColumnCache.Get(cx, cz);
            var top = (int)MathF.Floor(column.MaxHeight / (float)Chunk.Size);
            for (var cy = (int)MathF.Floor(column.LowestSurfaceY / (float)Chunk.Size); cy <= top + 1; cy++)
            {
                var real = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
                var distant = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
                real.GenerateBlockData();
                DistantTerrainFill.Fill(distant);
                cells++;
                if (Solid(real) != Solid(distant)) differ++;
            }
        }

        Assert.True(differ * 20 <= cells, $"{differ} of {cells} cells are not what generates there");
    }

    private static bool Solid(Chunk chunk) => LodChunkCells.FromBlocks(chunk.Storage)?.Whole(out _) is > 0;
}
