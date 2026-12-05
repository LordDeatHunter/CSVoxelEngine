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
/// (the area of every solid rectangle, and the positions, UV, slice and sway of any quad whose alpha test or wind
/// can matter).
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
        Assert.True(mesh.CasterIndexCount > 0, "the soup built no caster quads");

        var (cameraSolid, cameraOther) = Classify(Quads(mesh, 0, VisibleEnd(mesh)));
        var (shadowSolid, shadowOther) = Classify(Quads(mesh, mesh.CasterIndexStart, mesh.Indices.Count));

        // Per plane, the solid rectangles of both ranges cut on every edge any rectangle in that plane has: the two
        // ranges must cover the same pieces
        var planes = cameraSolid.Concat(shadowSolid).Concat(cameraOther.Concat(shadowOther).Where(o => o.Rect != null)
                .Select(o => o.Rect!.Value))
            .GroupBy(r => (r.Axis, r.Plane)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var (plane, rects) in planes)
        {
            var aCuts = rects.SelectMany(r => new[] { r.A0, r.A1 }).Distinct().Order().ToArray();
            var bCuts = rects.SelectMany(r => new[] { r.B0, r.B1 }).Distinct().Order().ToArray();
            var camera = Pieces(cameraSolid.Where(r => (r.Axis, r.Plane) == plane), aCuts, bCuts);
            var shadow = Pieces(shadowSolid.Where(r => (r.Axis, r.Plane) == plane), aCuts, bCuts);
            Assert.True(camera.SetEquals(shadow), $"plane {plane}: the ranges cover different solid areas");

            // A non-solid quad lying wholly on solid area (a grass side's cutout overlay) writes no new depth
            cameraOther.RemoveWhere(o => o.Rect is { } r && (r.Axis, r.Plane) == plane
                && Pieces([r], aCuts, bCuts).IsSubsetOf(camera));
            shadowOther.RemoveWhere(o => o.Rect is { } r && (r.Axis, r.Plane) == plane
                && Pieces([r], aCuts, bCuts).IsSubsetOf(camera));
        }
        Assert.Equal(cameraOther.Select(o => o.Key).Order(StringComparer.Ordinal),
            shadowOther.Select(o => o.Key).Order(StringComparer.Ordinal));
        // ...and the shadow pass draws less: solid faces and boxes merge across textures and the twins draw once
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

    // An axis-aligned rectangle in plane `Plane` across axis `Axis`, spanning [A0, A1] x [B0, B1] on the two others
    private readonly record struct Rect(int Axis, float Plane, float A0, float A1, float B0, float B1);

    // Splits quads into solid axis-aligned rectangles (fully opaque slice, no sway: their alpha test always passes,
    // so only their area matters) and the rest, keyed by what the shadow program reads with the winding left out (the
    // depth pass draws both); a rest quad that is an axis-aligned rectangle keeps it
    private static (List<Rect> Solid, HashSet<(string Key, Rect? Rect)> Other) Classify(IEnumerable<Vertex[]> quads)
    {
        var solid = new List<Rect>();
        var other = new HashSet<(string, Rect?)>(new KeyOnly());
        foreach (var quad in quads)
        {
            var rect = RectOf(quad);
            if (rect != null && TextureAtlas.TileOpaque[quad[0].Layer] && !quad.Any(v => v.IsSwaying))
            {
                solid.Add(rect.Value);
                continue;
            }
            var key = string.Join(";", quad
                .Select(v => $"{v.Position}{v.Uv}{v.Layer}{v.IsSwaying}{(v.IsSwaying ? v.PackedColor >> 24 : 0)}")
                .OrderBy(s => s, StringComparer.Ordinal));
            other.Add((key, rect));
        }
        return (solid, other);
    }

    // The rectangle whose four corners a quad is, or null
    private static Rect? RectOf(Vertex[] quad)
    {
        var min = quad.Aggregate(new Vector3(float.MaxValue), (m, v) => Vector3.Min(m, v.Position));
        var max = quad.Aggregate(new Vector3(float.MinValue), (m, v) => Vector3.Max(m, v.Position));
        var size = max - min;
        var axis = size.X == 0 ? 0 : size.Y == 0 ? 1 : size.Z == 0 ? 2 : -1;
        if (axis < 0) return null;
        int a = (axis + 1) % 3, b = (axis + 2) % 3;
        if (quad.Select(v => (Axis(v.Position, a), Axis(v.Position, b))).Distinct().Count() != 4) return null;
        return new Rect(axis, Axis(min, axis), Axis(min, a), Axis(max, a), Axis(min, b), Axis(max, b));
    }

    // The grid pieces (between consecutive cuts) the rectangles cover
    private static HashSet<(int, int)> Pieces(IEnumerable<Rect> rects, float[] aCuts, float[] bCuts)
    {
        var pieces = new HashSet<(int, int)>();
        foreach (var r in rects)
            for (var i = Array.IndexOf(aCuts, r.A0); i < Array.IndexOf(aCuts, r.A1); i++)
            for (var j = Array.IndexOf(bCuts, r.B0); j < Array.IndexOf(bCuts, r.B1); j++)
                pieces.Add((i, j));
        return pieces;
    }

    private static float Axis(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };

    private sealed class KeyOnly : IEqualityComparer<(string Key, Rect? Rect)>
    {
        public bool Equals((string Key, Rect? Rect) x, (string Key, Rect? Rect) y) => x.Key == y.Key;

        public int GetHashCode((string Key, Rect? Rect) obj) => obj.Key.GetHashCode();
    }
}
