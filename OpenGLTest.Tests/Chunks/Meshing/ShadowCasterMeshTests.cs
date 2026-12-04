using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// The depth-only shadow caster range (<see cref="ShadowCasterMesh"/>) must change nothing but the
/// shadow pass's vertex count: the camera range draws exactly the plain build's quads, and the caster
/// range covers exactly the surface the camera range does as the depth-only shadow program sees it
/// (positions, and the UV, slice and sway of any quad whose alpha test or wind can matter).
/// </summary>
[Collection("Leaf style")]
public sealed class ShadowCasterMeshTests
{
    public ShadowCasterMeshTests() => TestContent.EnsureLoaded();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    // A soup of everything the caster build treats differently: solid cubes of several textures (merged),
    // a biome-tinted overlay face (grass), cutout and fringed leaves, glass, cross plants (two-sided twins),
    // tree wood, pebbles and water
    private static (ChunkManager Manager, Chunk Center) Soup(int seed)
    {
        var (manager, center) = MeshTestWorld.WalledArea(new Vector3(0, 2, 0));
        var water = Block("water");
        ushort[] palette =
        [
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            Block("stone"), Block("stone"), Block("dirt"), Block("grass"), Block("cobblestone"),
            Block("oak_leaves"), Block("oak_leaves"), Block("glass"), Block("tall_grass"), Block("tall_grass"),
            Block("oak_log"), Block("pebble"), water,
        ];
        var rng = new Random(seed);
        foreach (var chunk in manager.Chunks.Values.OrderBy(c => c.Position.X).ThenBy(c => c.Position.Y).ThenBy(c => c.Position.Z))
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var id = palette[rng.Next(palette.Length)];
                chunk.SetBlockRaw(x, y, z, id, id == water ? FluidState.Source : (byte)0);
            }
        return (manager, center);
    }

    // The quads of indices [from, to): each quad's four vertices in index order
    private static IEnumerable<Vertex[]> Quads(ChunkMeshData mesh, int from, int to)
    {
        for (var i = from; i < to; i += 6)
        {
            var ids = new List<ushort>(4);
            for (var k = 0; k < 6; k++)
                if (!ids.Contains(mesh.Indices[i + k])) ids.Add(mesh.Indices[i + k]);
            Assert.Equal(4, ids.Count);
            yield return ids.Select(id => mesh.Vertices[id]).ToArray();
        }
    }

    private static int VisibleEnd(ChunkMeshData mesh) => mesh.Indices.Count - mesh.CasterIndexCount;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheCameraRangeIsThePlainBuild(int seed)
    {
        var (manager, center) = Soup(seed);
        var plain = center.GenerateMeshData(manager, greedy: true, shadowCasters: false)!;
        var casters = center.GenerateMeshData(manager, greedy: true, shadowCasters: true)!;
        // Under the ushort guard, where a full list legitimately drops its tail
        Assert.True(casters.Vertices.Count < 60000, $"{casters.Vertices.Count} opaque vertices");

        var expected = Quads(plain, 0, plain.Indices.Count).Select(Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var actual = Quads(casters, 0, VisibleEnd(casters)).Select(Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, actual);

        static string Key(Vertex[] quad) => string.Join(";", quad.Select(v => $"{v.Position}{v.Uv}{v.Layer}{v.PackedColor}{v.Normal}{v.Sun}{v.Block}{v.BlockTint}"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheShadowRangeCoversWhatTheCameraRangeCovers(int seed)
    {
        var (manager, center) = Soup(seed);
        var mesh = center.GenerateMeshData(manager, greedy: true, shadowCasters: true)!;
        Assert.True(mesh.CasterIndexCount > 0, "the soup's solid faces built no caster quads");

        var (cameraSolid, cameraOther) = Coverage(Quads(mesh, 0, VisibleEnd(mesh)));
        var (shadowSolid, shadowOther) = Coverage(Quads(mesh, mesh.CasterIndexStart, mesh.Indices.Count));

        Assert.Equal(cameraSolid.OrderBy(c => c), shadowSolid.OrderBy(c => c));
        // A non-solid quad lying wholly on solid cell faces (a grass side's cutout overlay) writes no new depth
        cameraOther.RemoveWhere(q => q.Cells != null && q.Cells.All(cameraSolid.Contains));
        shadowOther.RemoveWhere(q => q.Cells != null && q.Cells.All(cameraSolid.Contains));
        Assert.Equal(cameraOther.Select(q => q.Key).OrderBy(k => k, StringComparer.Ordinal),
            shadowOther.Select(q => q.Key).OrderBy(k => k, StringComparer.Ordinal));
        // ...and the shadow pass draws less: the solid faces merge across textures and the twins draw once
        Assert.True(mesh.Indices.Count - mesh.CasterIndexStart < VisibleEnd(mesh));
    }

    [Fact]
    public void ASolidFloorOfMixedBlocksCastsOneQuadPerSide()
    {
        var (manager, center) = MeshTestWorld.DarkRoofArea(MeshTestWorld.HighAbove);
        ushort[] blocks = [Block("stone"), Block("dirt"), Block("cobblestone")];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            center.SetBlockRaw(x, 4, z, blocks[(x + 2 * z) % blocks.Length], 0);

        var mesh = center.GenerateMeshData(manager, greedy: true, shadowCasters: true)!;
        var shadowTops = Quads(mesh, mesh.CasterIndexStart, mesh.Indices.Count).Count(q => (q[0].Normal & 7) == 4);
        var cameraTops = Quads(mesh, 0, VisibleEnd(mesh)).Count(q => (q[0].Normal & 7) == 4);
        Assert.Equal(1, shadowTops);
        Assert.True(cameraTops > shadowTops);
    }

    // Splits quads into the unit cell faces of solid axis-aligned quads (fully opaque slice, no sway: their alpha
    // test always passes, so only their position matters) and the rest, keyed by what the shadow program reads,
    // with the winding left out (the depth pass draws both). A rest quad on whole cell faces keeps its cells.
    private static (HashSet<(int, float, int, int)> Solid, HashSet<(string Key, (int, float, int, int)[]? Cells)> Other)
        Coverage(IEnumerable<Vertex[]> quads)
    {
        var solid = new HashSet<(int, float, int, int)>();
        var other = new HashSet<(string, (int, float, int, int)[]?)>(new KeyOnly());
        foreach (var quad in quads)
        {
            var cells = CellFaces(quad);
            var opaque = TextureAtlas.TileOpaque[quad[0].Layer] && !quad.Any(v => v.IsSwaying);
            if (cells != null && opaque)
            {
                solid.UnionWith(cells);
                continue;
            }
            var key = string.Join(";", quad
                .Select(v => $"{v.Position}{v.Uv}{v.Layer}{v.IsSwaying}{(v.IsSwaying ? v.PackedColor >> 24 : 0)}")
                .OrderBy(s => s, StringComparer.Ordinal));
            other.Add((key, cells));
        }
        return (solid, other);
    }

    // The unit cell faces (axis, plane, a, b) an axis-aligned quad with whole-cell corners covers, or null
    private static (int, float, int, int)[]? CellFaces(Vertex[] quad)
    {
        var min = quad.Aggregate(new Vector3(float.MaxValue), (m, v) => Vector3.Min(m, v.Position));
        var max = quad.Aggregate(new Vector3(float.MinValue), (m, v) => Vector3.Max(m, v.Position));
        var size = max - min;
        var axis = size.X == 0 ? 0 : size.Y == 0 ? 1 : size.Z == 0 ? 2 : -1;
        if (axis < 0 || quad.Any(v => Axis(v.Position, axis) != Axis(min, axis))) return null;
        int a0 = (axis + 1) % 3, b0 = (axis + 2) % 3;
        float aMin = Axis(min, a0), aMax = Axis(max, a0), bMin = Axis(min, b0), bMax = Axis(max, b0);
        if (aMin != MathF.Floor(aMin) || aMax != MathF.Floor(aMax) || bMin != MathF.Floor(bMin) || bMax != MathF.Floor(bMax))
            return null;
        var cells = new List<(int, float, int, int)>();
        for (var a = (int)aMin; a < (int)aMax; a++)
        for (var b = (int)bMin; b < (int)bMax; b++)
            cells.Add((axis, Axis(min, axis), a, b));
        return cells.ToArray();
    }

    private static float Axis(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };

    private sealed class KeyOnly : IEqualityComparer<(string Key, (int, float, int, int)[]? Cells)>
    {
        public bool Equals((string Key, (int, float, int, int)[]? Cells) x, (string Key, (int, float, int, int)[]? Cells) y) =>
            x.Key == y.Key;

        public int GetHashCode((string Key, (int, float, int, int)[]? Cells) obj) => obj.Key.GetHashCode();
    }
}
