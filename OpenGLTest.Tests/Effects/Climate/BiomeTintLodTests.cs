using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using VoxelEngine.WorldGen;
using Xunit;
using static VoxelEngine.Tests.Support.LodTestRegions;

namespace VoxelEngine.Tests.Effects.Climate;

/// <summary>
/// The far LOD's biome tint over recorded blocks: tinted LOD vertices wear only tinted tiles, grass
/// and leaves sample the very tint lattice and palette the chunk mesher does (from the region's own
/// chunk columns, not one chunk off), and untinted blocks stay gray.
/// </summary>
public sealed class BiomeTintLodTests
{
    private const int Level = 0;
    private const int FloorTop = 8;

    public BiomeTintLodTests() => TestContent.EnsureLoaded();

    private static BlockType Grass => ContentRegistry.RequireBlock("grass");

    private static BiomeTintFaces GrassTint =>
        Grass.BiomeTint ?? throw new InvalidOperationException("grass declares no biomeTint");

    private static int RegionChunkSpan => LodRegion.Levels[Level].RegionBlocks / Chunk.Size;

    private static int FloorDiv(int a, int b) => (a >= 0 ? a : a - (b - 1)) / b;

    private static (byte R, byte G, byte B) Rgb(Vertex v) =>
        ((byte)(v.PackedColor & 0xFF), (byte)((v.PackedColor >> 8) & 0xFF), (byte)((v.PackedColor >> 16) & 0xFF));

    private static int Face(Vertex v) => v.Normal & 7;

    /// <summary>Whether the vertex rgb is shade * <paramref name="tint"/> for some AO level.</summary>
    private static bool MatchesSomeShade(Vertex v, int face, Vector3 tint)
    {
        var (vr, vg, vb) = Rgb(v);
        for (var ao = 0; ao < 4; ao++)
        {
            BiomeTint.Shade(ChunkFaceTables.ShadeLut[(face << 2) | ao], tint, out var r, out var g, out var b);
            if (Math.Abs(vr - r) <= 1 && Math.Abs(vg - g) <= 1 && Math.Abs(vb - b) <= 1) return true;
        }
        return false;
    }

    /// <summary>
    /// Level-0 regions whose first chunk-center probe is <paramref name="biome"/> on a non-beach
    /// column, nearest the origin first, each region once.
    /// </summary>
    private static IEnumerable<(int Rx, int Rz)> RegionsOver(Biome biome)
    {
        var seen = new HashSet<(int, int)>();
        for (var ring = 0; ring <= 64; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            if (TerrainGenerator.BiomeAt(cx * Chunk.Size + 8, cz * Chunk.Size + 8) != biome) continue;
            var height = ColumnCache.GetHeights(cx, cz)[(8 << Chunk.SizeShift) | 8];
            if (TerrainGenerator.IsBeachHeight(height)) continue;

            var region = (FloorDiv(cx, RegionChunkSpan), FloorDiv(cz, RegionChunkSpan));
            if (seen.Add(region)) yield return region;
        }
    }

    /// <summary>The chunk mesher's grass tint at a world position: the owning chunk's field.</summary>
    private static Vector3 ChunkMesherTint(BiomeTintPalette palette, float wx, float wz, int shiftChunks = 0)
    {
        var cx = FloorDiv((int)MathF.Floor(wx), Chunk.Size);
        var cz = FloorDiv((int)MathF.Floor(wz), Chunk.Size);
        return BiomeTint.FieldFor(palette, cx - shiftChunks, cz - shiftChunks)
            .Sample(wx - cx * Chunk.Size, wz - cz * Chunk.Size);
    }

    /// <summary>A grass floor with a sand stripe through it.</summary>
    private static ushort GrassAndSandFloor(int x, int y, int z) =>
        y >= FloorTop ? (ushort)0 : (x & 31) < 8 ? ContentRegistry.RequireBlock("sand").Id : Grass.Id;

    /// <summary>
    /// Region (<see cref="Level"/>, rx, rz) meshed from every column it covers recorded off <paramref name="block"/>,
    /// tinted from worldgen's climate the way a generated world's far LOD is.
    /// </summary>
    private static LodMeshData Build(int rx, int rz, Func<int, int, int, ushort> block)
    {
        var store = new LodCellStore();
        for (var cx = 0; cx < RegionChunkSpan; cx++)
        for (var cz = 0; cz < RegionChunkSpan; cz++)
            Record(store, rx * RegionChunkSpan + cx, rz * RegionChunkSpan + cz, 0, 0, block);
        return LodRegion.BuildMeshData(Level, rx, rz, store, GeneratedWorldSource.Instance)
               ?? throw new InvalidOperationException($"region ({rx}, {rz}) is missing a recorded column");
    }

    [Fact]
    public void TintedLodVerticesWearOnlyTintedTiles()
    {
        var mesh = Build(0, 0, GrassAndSandFloor);
        var tintedTiles = BlockType.ById
            .Where(b => b?.BiomeTint != null)
            .SelectMany(b => Enumerable.Range(0, 6).Where(b!.BiomeTint!.IsTinted).Select(f => b!.BiomeTint!.Tinted[f]))
            .ToHashSet();
        var grassTinted = Enumerable.Range(0, 6).Where(GrassTint.IsTinted).Select(f => GrassTint.Tinted[f]).ToHashSet();
        Assert.Contains(mesh.Vertices, v => grassTinted.Contains(v.Layer));

        foreach (var v in mesh.Vertices.Concat(mesh.WaterVertices))
        {
            if (v.IsBiomeTinted)
                Assert.Contains(v.Layer, tintedTiles);
            if (grassTinted.Contains(v.Layer))
                Assert.True(v.IsBiomeTinted, $"a vertex wearing grass's tinted tile {v.Layer} is unflagged");
        }
    }

    [Fact]
    public void LodTintMatchesTheChunkMesherField()
    {
        var grass = Grass.Id;
        AssertTintMatchesTheChunkMesherField((_, y, _) => y < FloorTop ? grass : (ushort)0, GrassTint.Tinted[4],
            BiomeTintPalette.Grass, BiomeTintPalette.Foliage);
    }

    [Fact]
    public void LodLeavesCarryTheFoliageField()
    {
        var leaves = BlockType.ById.First(b => b?.BiomeTint is { Palette: BiomeTintPalette.Foliage } t && t.IsTinted(4))!;
        var leafId = leaves.Id;
        AssertTintMatchesTheChunkMesherField((_, y, _) => y < FloorTop ? leafId : (ushort)0, leaves.BiomeTint!.Tinted[4],
            BiomeTintPalette.Foliage, BiomeTintPalette.Grass);
    }

    [Fact]
    public void UntintedLodBlocksStayGray()
    {
        var sand = ContentRegistry.RequireBlock("sand");
        Assert.Null(sand.BiomeTint);
        var sandTiles = sand.FaceTiles.ToHashSet();

        var mesh = Build(0, 0, GrassAndSandFloor);
        Assert.Contains(mesh.Vertices, v => sandTiles.Contains(v.Layer));

        foreach (var v in mesh.Vertices.Concat(mesh.WaterVertices))
        {
            if (v.IsBiomeTinted) continue;
            var (r, g, b) = Rgb(v);
            Assert.True(r == g && g == b, $"untinted LOD vertex on tile {v.Layer} is colored {Rgb(v)}");
        }

        Assert.DoesNotContain(mesh.Vertices, v => v.IsBiomeTinted && sandTiles.Contains(v.Layer));
    }

    /// <summary>
    /// Every top vertex wearing <paramref name="tile"/> over a floor of forest regions is shade * the chunk mesher's
    /// <paramref name="palette"/> field there, and some of them tell that field apart from both a lattice read one
    /// chunk off and the <paramref name="other"/> palette.
    /// </summary>
    private static void AssertTintMatchesTheChunkMesherField(Func<int, int, int, ushort> floor, ushort tile,
        BiomeTintPalette palette, BiomeTintPalette other)
    {
        var regionBlocks = LodRegion.Levels[Level].RegionBlocks;
        var shiftCaught = 0;
        var paletteCaught = 0;
        var checkedVertices = 0;
        foreach (var (rx, rz) in RegionsOver(Biome.Forest).Take(16))
        {
            var mesh = Build(rx, rz, floor);
            foreach (var v in mesh.Vertices)
            {
                if (v.Layer != tile || Face(v) != 4) continue;
                Assert.True(v.IsBiomeTinted);

                var wx = rx * regionBlocks + v.Position.X;
                var wz = rz * regionBlocks + v.Position.Z;
                var expected = ChunkMesherTint(palette, wx, wz);
                Assert.True(MatchesSomeShade(v, 4, expected),
                    $"LOD {palette} top at ({wx}, {wz}) is {Rgb(v)}, not shade * the chunk mesher's tint {expected}");
                checkedVertices++;

                // A lattice read one chunk off, or the wrong palette, would have produced this tint instead; count
                // the vertices where that would have been caught.
                if (!MatchesSomeShade(v, 4, ChunkMesherTint(palette, wx, wz, shiftChunks: 1)))
                    shiftCaught++;
                if (!MatchesSomeShade(v, 4, ChunkMesherTint(other, wx, wz)))
                    paletteCaught++;
            }

            if (shiftCaught > 0 && paletteCaught > 0) break;
        }

        Assert.True(checkedVertices > 0, $"no tinted LOD {palette} top found");
        Assert.True(shiftCaught > 0, "no checked vertex would tell a one-chunk lattice shift apart");
        Assert.True(paletteCaught > 0, $"no checked vertex would tell {palette} from {other} apart");
    }
}
