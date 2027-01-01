using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Passages;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Passages;

/// <summary>The mountain passages' rules (<see cref="MountainPassages"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MountainPassagesTests
{
    private const int CellSpan = 4;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<MountainPassage> Sites()
    {
        var sites = new List<MountainPassage>();
        for (var gx = -CellSpan; gx < CellSpan; gx++)
        for (var gz = -CellSpan; gz < CellSpan; gz++)
            if (MountainPassages.SiteAt(gx, gz) is { } site) sites.Add(site);
        Assert.NotEmpty(sites);
        return sites;
    }

    private static (ColumnData Column, int Index) At(int x, int z) =>
        (ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift),
            ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));

    // Whether the finished land has rock in the cell
    private static bool IsRock(int x, int y, int z)
    {
        var (column, i) = At(x, z);
        return column.IsFilledSolid(i, y);
    }

    [Fact]
    public void ThePlayerWalksThroughFromFootToFootAcrossEveryChunkBorder()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites())
            {
                int? last = null;
                for (var along = site.FootA; along <= site.FootB; along += 0.5f)
                {
                    var (fx, fz) = site.PointAt(along);
                    var (x, z) = ((int)MathF.Floor(fx), (int)MathF.Floor(fz));
                    var ground = (int)site.FloorAt(along) + 3;
                    while (IsRock(x, ground, z)) ground++;
                    while (!IsRock(x, ground, z)) ground--;
                    if (last is { } before) Assert.InRange(ground, before - 1, before + 1);
                    last = ground;
                    for (var y = ground + 1; y <= ground + 4; y++) Assert.False(IsRock(x, y, z));
                }
            }
        });
    }

    [Fact]
    public void TheRoofIsWholeRockOfTheLeastThickness()
    {
        WithDynamic(() =>
        {
            var roofed = 0;
            foreach (var site in Sites())
            {
                var box = site.Box;
                for (var x = box.MinX; x <= box.MaxX; x++)
                for (var z = box.MinZ; z <= box.MaxZ; z++)
                {
                    var (column, i) = At(x, z);
                    if (column.Passages is not { } cells || cells[i].Part != PassagePart.Roofed) continue;
                    roofed++;
                    Assert.True(column.Heights[i] - cells[i].Top >= PassageConfig.MinRoof);
                    for (var y = 1; y <= PassageConfig.MinRoof; y++) Assert.True(IsRock(x, cells[i].Top + y, z));
                }
            }
            Assert.True(roofed > 0);
        });
    }
}
