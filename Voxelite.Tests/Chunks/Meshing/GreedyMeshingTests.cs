using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>The binary greedy mesher must be invisible.</summary>
public sealed class GreedyMeshingTests
{
    public GreedyMeshingTests() => TestContent.EnsureLoaded();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    // ---------------------------------------------------------------- differential equivalence

    /// <summary>What one unit cell face looks like once rendered, independent of how many
    /// quads it was drawn with: attributes plus the shade, sun and lamp light, decoded lamp tint
    /// color and UV interpolated at its four corners. <c>Flags</c> is the packed normal above the face index
    /// (submerged bit 3, biome tint bit 4, sway bit 5, ...), so comparing it compares IsBiomeTinted too.</summary>
    private sealed record CellFace(int Face, int Flags, int Alpha, int Layer, bool Sway, int WaterSurface, int List,
        Vector3[] Shade, float[] Sun, float[] Block, Vector3[] Tint, float[] U, float[] V);

    private static float Bilinear(float[,] c, float s, float t) =>
        c[0, 0] * (1 - s) * (1 - t) + c[1, 0] * s * (1 - t) + c[0, 1] * (1 - s) * t + c[1, 1] * s * t;

    private static Vector3 Bilinear(Vector3[,] c, float s, float t) =>
        c[0, 0] * ((1 - s) * (1 - t)) + c[1, 0] * (s * (1 - t)) + c[0, 1] * ((1 - s) * t) + c[1, 1] * (s * t);

    private static Vector3 DecodeTint(Vertex v) => LightTint.Decode(v.BlockTint, BlockLightPalette.Linear);

    private static float Axis(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };

    private static bool IsInteger(float f) => MathF.Abs(f - MathF.Round(f)) < 1e-4f;

    /// <summary>
    /// Splits a mesh into unit cell faces. Every axis-aligned quad with integer corners is cut
    /// into the 1x1 cells it covers (keyed by the voxel it belongs to and its face), with shade,
    /// light and UV evaluated by bilinear interpolation at the cell's corners. Anything else (sub-cell
    /// boxes, sloped fluid tops) is kept verbatim in <paramref name="raw"/>: the two paths emit
    /// those with the same code, so they must match byte for byte.
    /// </summary>
    private static void Rasterize(List<Vertex> vertices, List<uint> indices, int list,
        Dictionary<(int X, int Y, int Z, int Face, int Layer), CellFace> cells, List<string> raw)
    {
        Assert.Equal(0, indices.Count % 6);
        Assert.Equal(vertices.Count, indices.Count / 6 * 4);

        for (var q = 0; q < indices.Count; q += 6)
        {
            var o = (int)indices[q];
            Assert.Equal(new[] { o, o + 1, o + 2, o, o + 2, o + 3 }, indices.Skip(q).Take(6).Select(i => (int)i));
            var quad = new[] { vertices[o], vertices[o + 1], vertices[o + 2], vertices[o + 3] };
            var v0 = quad[0];
            foreach (var v in quad)
            {
                // Bits 0-5 (face, submerged, biome tint, sway) are per quad; the tint code above them is
                // per corner and is compared through the rasterized corners instead
                Assert.Equal(v0.Normal & 0x3F, v.Normal & 0x3F);
                Assert.Equal(v0.Layer, v.Layer);
                Assert.Equal(v0.IsSwaying, v.IsSwaying);
                // A fluid quad (alpha 254) carries its flow code per corner by design, so only the
                // falling bit (bit 14) has to be per quad; everything else keeps one value per quad
                if (v0.PackedColor >> 24 == 254)
                    Assert.Equal(v0.WaterSurface >> 14, v.WaterSurface >> 14);
                else
                    Assert.Equal(v0.WaterSurface, v.WaterSurface);
                Assert.Equal(v0.PackedColor >> 24, v.PackedColor >> 24);
            }

            var face = v0.Normal & 7;
            var plane = face switch { 0 or 1 => 2, 2 or 3 => 0, _ => 1 };
            var min = quad.Aggregate(quad[0].Position, (m, v) => Vector3.Min(m, v.Position));
            var max = quad.Aggregate(quad[0].Position, (m, v) => Vector3.Max(m, v.Position));
            var extent = max - min;

            var a = plane == 0 ? 1 : 0;
            var b = plane == 2 ? 1 : 2;
            // Grid-aligned: flat on its plane, whole cells wide, and every corner on the
            // rectangle (a sloped fluid side has an integer bounding box but a mid-height corner)
            var gridAligned = Axis(extent, plane) == 0f
                              && Axis(extent, a) >= 1f && Axis(extent, b) >= 1f
                              && IsInteger(min.X) && IsInteger(min.Y) && IsInteger(min.Z)
                              && IsInteger(max.X) && IsInteger(max.Y) && IsInteger(max.Z)
                              && quad.All(v => (Axis(v.Position, a) == Axis(min, a) || Axis(v.Position, a) == Axis(max, a))
                                               && (Axis(v.Position, b) == Axis(min, b) || Axis(v.Position, b) == Axis(max, b)));
            if (!gridAligned)
            {
                raw.Add(string.Join(" | ", quad.Select(v =>
                    $"{v.Position} {v.PackedColor:X8} {v.Uv} {v.Sun} {v.Block} {v.Normal & 0x3F} {v.IsSwaying} {v.BlockTint} {v.Layer} {v.WaterSurface}")) + $" list {list}");
                continue;
            }

            var shade = new Vector3[2, 2];
            var sun = new float[2, 2];
            var block = new float[2, 2];
            var tint = new Vector3[2, 2];
            var us = new float[2, 2];
            var vs = new float[2, 2];
            var seen = new bool[2, 2];
            foreach (var v in quad)
            {
                var s = (Axis(v.Position, a) - Axis(min, a)) / Axis(extent, a);
                var t = (Axis(v.Position, b) - Axis(min, b)) / Axis(extent, b);
                Assert.True(s is 0f or 1f && t is 0f or 1f, $"corner not on the quad's rectangle: {v.Position}");
                seen[(int)s, (int)t] = true;
                shade[(int)s, (int)t] = new Vector3(v.PackedColor & 0xFF, (v.PackedColor >> 8) & 0xFF, (v.PackedColor >> 16) & 0xFF);
                sun[(int)s, (int)t] = v.Sun;
                block[(int)s, (int)t] = v.Block;
                tint[(int)s, (int)t] = DecodeTint(v);
                us[(int)s, (int)t] = v.Uv.X;
                vs[(int)s, (int)t] = v.Uv.Y;
            }
            Assert.True(seen[0, 0] && seen[1, 0] && seen[0, 1] && seen[1, 1], "quad does not span its rectangle");

            var ea = (int)Axis(extent, a);
            var eb = (int)Axis(extent, b);
            var positive = face is 1 or 3 or 4;
            for (var i = 0; i < ea; i++)
            for (var j = 0; j < eb; j++)
            {
                var cell = new int[3];
                cell[plane] = (int)MathF.Round(Axis(min, plane)) - (positive ? 1 : 0);
                cell[a] = (int)MathF.Round(Axis(min, a)) + i;
                cell[b] = (int)MathF.Round(Axis(min, b)) + j;

                var cornerShade = new Vector3[4];
                var cornerSun = new float[4];
                var cornerBlock = new float[4];
                var cornerTint = new Vector3[4];
                var cornerU = new float[4];
                var cornerV = new float[4];
                for (var c = 0; c < 4; c++)
                {
                    var s = (i + (c & 1)) / (float)ea;
                    var t = (j + (c >> 1)) / (float)eb;
                    cornerShade[c] = Bilinear(shade, s, t);
                    cornerSun[c] = Bilinear(sun, s, t);
                    cornerBlock[c] = Bilinear(block, s, t);
                    cornerTint[c] = Bilinear(tint, s, t);
                    cornerU[c] = Bilinear(us, s, t);
                    cornerV[c] = Bilinear(vs, s, t);
                }

                // Keyed by layer too: a biome-tint overlay is a second, coplanar quad over its base (grass
                // side: dirt, then the tinted band), not the same cell face drawn twice
                var key = (cell[0], cell[1], cell[2], face, (int)v0.Layer);
                Assert.False(cells.ContainsKey(key), $"cell face {key} drawn twice");
                cells[key] = new CellFace(face, (v0.Normal & 0x3F) >> 3, (int)(v0.PackedColor >> 24), v0.Layer, v0.IsSwaying, v0.WaterSurface, list,
                    cornerShade, cornerSun, cornerBlock, cornerTint, cornerU, cornerV);
            }
        }
    }

    private static (Dictionary<(int, int, int, int, int), CellFace> Cells, List<string> Raw) Rasterize(ChunkMeshData mesh)
    {
        var cells = new Dictionary<(int, int, int, int, int), CellFace>();
        var raw = new List<string>();
        Rasterize(mesh.Vertices, mesh.Indices, 0, cells, raw);
        Rasterize(mesh.TranslucentVertices, mesh.TranslucentIndices, 1, cells, raw);
        raw.Sort(StringComparer.Ordinal);
        return (cells, raw);
    }

    private static void FillRandom(Chunk chunk, Random rng, ushort[] palette, ushort water)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var id = palette[rng.Next(palette.Length)];
            // Tree wood gets a random graph state, so thin, full and detached cells and every
            // parent direction all turn up next to each other
            var state = id == water ? FluidState.Source
                : BlockType.IsTreeWood(id) ? (byte)rng.Next(256)
                : (byte)0;
            chunk.SetBlockRaw(x, y, z, id, state);
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 8)]
    public void GreedyMeshDrawsExactlyWhatThePerQuadPathDraws(int seed, int chunkY)
    {
        // Random soup of every kind of block, in the center and in the six neighbors (so halo
        // culling and cross-border AO are exercised), at chunk heights where sunlight varies
        var centerPosition = new Vector3(0, chunkY, 0);
        var (manager, center) = MeshTestWorld.WalledArea(centerPosition);
        var water = Block("water");
        // Half air, so a mismatch names few cells
        ushort[] palette =
        [
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            Block("stone"), Block("stone"), Block("dirt"), Block("grass"), Block("oak_log"),
            Block("glass"), Block("glass"), Block("oak_leaves"), Block("oak_leaves"), Block("lamp"), Block("blue_lamp"),
            Block("pebble"), Block("branch_pile"), Block("spruce_log"), water,
        ];
        var rng = new Random(seed);
        // Fill in a fixed order: the dictionary's enumeration order changes per process
        foreach (var chunk in manager.Chunks.Values.OrderBy(c => c.Position.X).ThenBy(c => c.Position.Y).ThenBy(c => c.Position.Z))
            FillRandom(chunk, rng, palette, water);

        AssertGreedyMatchesPerQuad(manager, center);
    }

    /// <summary>Meshes <paramref name="center"/> both ways and requires the two outputs to draw
    /// the same unit cell faces with the same attributes. Returns the per-quad cells.</summary>
    private static Dictionary<(int, int, int, int, int), CellFace> AssertGreedyMatchesPerQuad(ChunkManager manager, Chunk center)
    {
        var greedy = center.GenerateMeshData(manager, greedy: true);
        var scalar = center.GenerateMeshData(manager, greedy: false);
        Assert.NotNull(greedy);
        Assert.NotNull(scalar);
        Assert.Equal(scalar.HasWater, greedy.HasWater);

        var (gCells, gRaw) = Rasterize(greedy);
        var (sCells, sRaw) = Rasterize(scalar);

        Assert.Equal(sRaw, gRaw);
        Assert.Equal(sCells.Count, gCells.Count);
        foreach (var (key, expected) in sCells)
        {
            Assert.True(gCells.TryGetValue(key, out var actual), $"greedy mesh lacks cell face {key}");
            Assert.Equal(expected.Face, actual!.Face);
            Assert.Equal(expected.Alpha, actual.Alpha);
            Assert.Equal(expected.Layer, actual.Layer);
            Assert.Equal(expected.Sway, actual.Sway);
            Assert.Equal(expected.Flags, actual.Flags);
            Assert.Equal(expected.WaterSurface, actual.WaterSurface);
            Assert.Equal(expected.List, actual.List);
            for (var c = 0; c < 4; c++)
            {
                // All three channels: a biome-tinted face carries shade * tint per channel, so a
                // tint bug in one channel must not hide behind the others
                var ds = Vector3.Abs(expected.Shade[c] - actual.Shade[c]);
                Assert.True(ds.X <= 1.01f && ds.Y <= 1.01f && ds.Z <= 1.01f,
                    $"cell face {key} corner {c}: rgb {expected.Shade[c]} vs {actual.Shade[c]}");
                Assert.True(MathF.Abs(expected.Sun[c] - actual.Sun[c]) <= 1.01f,
                    $"cell face {key} corner {c}: sun {expected.Sun[c]} vs {actual.Sun[c]}");
                Assert.True(MathF.Abs(expected.Block[c] - actual.Block[c]) <= 1.01f,
                    $"cell face {key} corner {c}: block light {expected.Block[c]} vs {actual.Block[c]}");
                var dt = Vector3.Abs(expected.Tint[c] - actual.Tint[c]);
                Assert.True(dt.X <= 1e-3f && dt.Y <= 1e-3f && dt.Z <= 1e-3f,
                    $"cell face {key} corner {c}: tint {expected.Tint[c]} vs {actual.Tint[c]}");
                // A merged quad's UV runs past 1, so the two agree modulo whole tiles
                var du = actual.U[c] - expected.U[c];
                var dv = actual.V[c] - expected.V[c];
                Assert.True(IsInteger(du) && IsInteger(dv),
                    $"cell face {key} corner {c}: uv ({expected.U[c]}, {expected.V[c]}) vs ({actual.U[c]}, {actual.V[c]})");
            }
        }

        // Same picture from no more quads. Random soup merges almost nothing (a few quads in ten
        // thousand, sometimes none at all), so this is a bound, not a count; the slab, floor and
        // wall tests above pin the merging itself.
        Assert.True(greedy.Vertices.Count <= scalar.Vertices.Count,
            $"opaque vertices greedy {greedy.Vertices.Count} vs per-quad {scalar.Vertices.Count}");
        Assert.True(greedy.TranslucentVertices.Count <= scalar.TranslucentVertices.Count,
            $"translucent vertices greedy {greedy.TranslucentVertices.Count} vs per-quad {scalar.TranslucentVertices.Count}");
        return sCells;
    }
}
