using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Map;
using VoxelEngine.Simulation.Fluids;
using Xunit;
using static VoxelEngine.Tests.Support.LodTestRegions;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// The far LOD's region mesher (<see cref="LodVoxelMesher"/>, plans/LOD.md): a region is the world's real blocks
/// grouped into cells, so a placed block wall reads as that block; it waits until every column it covers is recorded;
/// faces buried between cells are culled while the region's border keeps its faces; fluids are sheets at their real
/// surface and cutout blocks fill their holes; and its groups split the mesh into chunk-sized pieces, each square
/// block of columns one contiguous range.
/// </summary>
public sealed class LodVoxelMesherTests
{
    private const int Level = 0;
    private static readonly int Span = LodRegion.Levels[Level].RegionBlocks / Chunk.Size;
    private static readonly int RegionBlocks = LodRegion.Levels[Level].RegionBlocks;

    public LodVoxelMesherTests() => TestContent.EnsureLoaded();

    private static LodCellStore RegionStore(Func<int, int, int, ushort> block, int cyMax = 1) =>
        LodTestRegions.RegionStore(Level, block, cyMax);

    private static LodMeshData Build(LodCellStore store) =>
        LodVoxelMesher.Build(Level, 0, 0, store, Source()) ?? throw new InvalidOperationException("region incomplete");

    [Fact]
    public void SnowShowsOnTopOfItsGroundAndNotOnTheSides()
    {
        ushort ash = Id("ash"), snow = Id("snow");
        const int top = 9;
        // A block of ash inside one chunk (its border would add skirts, which wear the top's look) with a layer of snow on it
        var data = Build(RegionStore((x, y, z) =>
            x is < 4 or >= 12 || z is < 4 or >= 12 || y > top + 1 ? (ushort)0 : y > top ? snow : ash));

        var tops = 0;
        for (var i = 0; i < data.Vertices.Count; i += 4)
        {
            var quad = data.Vertices.GetRange(i, 4);
            var up = quad.All(v => v.Position.Y == top + 1);
            if (up) tops++;
            Assert.All(quad, v => Assert.Contains(v.Layer, TilesOf(up ? snow : ash)));
        }

        Assert.True(tops > 0, "the snowed top is missing");
    }

    private static byte Alpha(Vertex v) => (byte)(v.PackedColor >> 24);

    // Whether a quad lies in one of the region's four border planes
    private static bool OnBorder(List<Vertex> quad)
    {
        bool InPlane(Func<Vertex, float> axis, float at) => quad.All(v => axis(v) == at);
        return InPlane(v => v.Position.X, 0) || InPlane(v => v.Position.X, RegionBlocks) ||
               InPlane(v => v.Position.Z, 0) || InPlane(v => v.Position.Z, RegionBlocks);
    }

    // Every atlas tile a block's faces can wear, its biome-tinted quads' included
    private static HashSet<ushort> TilesOf(ushort id)
    {
        var block = BlockType.ById[id]!;
        var tiles = block.FaceTiles.ToHashSet();
        if (block.BiomeTint is { } tint)
            tiles.UnionWith(tint.Base.Concat(tint.Tinted).Where(t => t != BiomeTintFaces.NoTile));
        return tiles;
    }

    [Fact]
    public void APlacedWallFarAwayMeshesAsTheBlockItIsBuiltOf()
    {
        ushort stone = Id("stone"), ash = Id("ash");
        var store = RegionStore((x, y, z) =>
            y < 8 ? stone : x is >= 20 and < 28 && z is >= 20 and < 22 && y < 20 ? ash : (ushort)0);
        var mesh = Build(store);

        var ashTiles = TilesOf(ash);
        var ashVertices = mesh.Vertices.Where(v => ashTiles.Contains(v.Layer)).ToList();
        Assert.NotEmpty(ashVertices);
        Assert.All(ashVertices, v =>
        {
            Assert.InRange(v.Position.X, 20, 28);
            Assert.InRange(v.Position.Z, 20, 22);
            Assert.InRange(v.Position.Y, 8, 20);
        });
        // Its top stands where the real wall's does
        Assert.Equal(20f, ashVertices.Max(v => v.Position.Y));
    }

    [Fact]
    public void ARegionWaitsUntilEveryColumnItCoversIsRecorded()
    {
        var stone = Id("stone");
        Func<int, int, int, ushort> floor = (_, y, _) => y < 8 ? stone : (ushort)0;
        var store = new LodCellStore();
        for (var cx = 0; cx < Span; cx++)
        for (var cz = 0; cz < Span; cz++)
            if (cx != Span - 1 || cz != Span - 1)
                Record(store, cx, cz, 0, 0, floor);

        Assert.Null(LodVoxelMesher.Build(Level, 0, 0, store, Source()));
        Record(store, Span - 1, Span - 1, 0, 0, floor);
        Assert.NotNull(LodVoxelMesher.Build(Level, 0, 0, store, Source()));
    }

    [Fact]
    public void AFlatFloorShowsOnlyItsTopAndSurfaceSkirtsExceptOnTheRegionBorder()
    {
        var stone = Id("stone");
        var cell = LodChunkCells.CellBlocks(Level);
        var mesh = Build(RegionStore((_, y, _) => y < 8 ? stone : (ushort)0));

        Assert.NotEmpty(mesh.Vertices);
        var top = Enumerable.Range(0, mesh.Vertices.Count / 4).Select(q => mesh.Vertices.GetRange(q * 4, 4))
            .First(quad => quad.All(v => v.Position.Y == 8f))[0];
        var skirts = 0;
        for (var q = 0; q < mesh.Vertices.Count; q += 4)
        {
            var quad = mesh.Vertices.GetRange(q, 4);
            if (quad.All(v => v.Position.Y == quad[0].Position.Y))
            {
                // The only horizontal face is the floor's top, never a bottom under the band
                Assert.Equal(8f, quad[0].Position.Y);
                continue;
            }

            if (OnBorder(quad)) continue;
            // Inside the region a side face is only a skirt: on a chunk-column border, covering the surface cell
            // alone, where a hidden neighbor's real ground lower than the rounded-up cell would leave a slit
            bool OnChunkBorder(Func<Vertex, float> axis) =>
                quad.All(v => axis(v) % Chunk.Size == 0 && axis(v) == axis(quad[0]));
            Assert.True(OnChunkBorder(v => v.Position.X) || OnChunkBorder(v => v.Position.Z),
                $"an inner side face off the chunk grid at {quad[0].Position}");
            Assert.Equal(8f - cell, quad.Min(v => v.Position.Y));
            Assert.Equal(8f, quad.Max(v => v.Position.Y));
            // It stands in for ground, so it is lit as the floor's top: no dark side strip along the chunk grid
            Assert.All(quad, v =>
            {
                Assert.Equal(top.Normal, v.Normal);
                Assert.Equal(top.PackedColor, v.PackedColor);
            });
            skirts++;
        }

        Assert.True(skirts > 0);
    }

    [Fact]
    public void AFluidIsASheetAtItsRealSurface()
    {
        ushort stone = Id("stone"), water = Id("water");
        const int surface = 13; // the highest water block
        var mesh = Build(RegionStore((_, y, _) => y < 8 ? stone : y <= surface ? water : (ushort)0));

        Assert.NotEmpty(mesh.WaterVertices);
        Assert.All(mesh.WaterVertices, v =>
        {
            Assert.Equal(surface + FluidState.SourceHeight, v.Position.Y, 3);
            Assert.Equal(254, Alpha(v));
        });
        // The fluid's cells are not opaque: nothing opaque stands above the bed, and no opaque vertex carries the fluid
        // flag (the opaque LOD pass draws through a program compiled without the water shading)
        Assert.All(mesh.Vertices, v => Assert.True(v.Position.Y <= 8f));
        Assert.All(mesh.Vertices, v => Assert.NotEqual(254, Alpha(v)));
    }

    [Fact]
    public void AFloorUnderAFluidIsWetUpToItsOwnSurfaceAndADryFloorIsNot()
    {
        // Two pools of different depth side by side, then dry floor: the far floor must darken under water exactly as
        // the real floor beside it does, so each face carries the surface of the water over it
        ushort stone = Id("stone"), water = Id("water");
        const int deepSurface = 13, shallowSurface = 11, half = 16;
        var mesh = Build(RegionStore((x, y, _) =>
            y < 8 ? stone
            : x < half && y <= deepSurface ? water
            : x is >= half and < 2 * half && y <= shallowSurface ? water
            : (ushort)0));

        var floorQuads = Enumerable.Range(0, mesh.Vertices.Count / 4)
            .Select(q => mesh.Vertices.GetRange(q * 4, 4))
            .Where(quad => quad.All(v => v.Position.Y == 8f))
            .ToList();
        Assert.NotEmpty(floorQuads);
        foreach (var quad in floorQuads)
        {
            var minX = quad.Min(v => v.Position.X);
            var maxX = quad.Max(v => v.Position.X);
            int? surface = maxX <= half ? deepSurface : minX >= half && maxX <= 2 * half ? shallowSurface
                : minX >= 2 * half ? null
                : throw new Xunit.Sdk.XunitException($"a floor face merged across pools: x {minX}..{maxX}");
            Assert.All(quad, v =>
            {
                Assert.Equal(surface != null, v.IsSubmerged);
                if (surface is { } s)
                    Assert.Equal(s + FluidState.SourceHeight, Vertex.DecodeWaterSurface(v.WaterSurface),
                        1f / Vertex.WaterSurfaceStepsPerBlock);
                else
                    Assert.Equal(0, v.WaterSurface);
            });
        }
    }

    [Fact]
    public void ACutoutBlockFillsItsHoles()
    {
        var stone = Id("stone");
        var cutout = (ushort)Array.FindIndex(BlockType.ById,
            b => b is { Cutout: true, Translucent: false } && MapColors.KindOf(b.Id) == MapCellKind.Solid);
        Assert.True(cutout > 0, "no solid cutout block in the content");
        var mesh = Build(RegionStore((x, y, z) =>
            y < 8 ? stone : x is >= 16 and < 24 && z is >= 16 and < 24 && y < 16 ? cutout : (ushort)0));

        var cutoutTiles = TilesOf(cutout);
        var faces = mesh.Vertices.Where(v => v.Position.Y > 8 && cutoutTiles.Contains(v.Layer)).ToList();
        Assert.NotEmpty(faces);
        Assert.All(faces, v => Assert.Equal(253, Alpha(v)));
    }

    [Fact]
    public void GroupsSplitTheMeshInOrderAndEachQuadrantIsOneRangeOfItsPiece()
    {
        ushort stone = Id("stone"), water = Id("water");
        var mesh = Build(RegionStore((x, y, z) =>
            y < 8 + (x * 7 + z * 3) % 9 ? stone : y < 14 ? water : (ushort)0, cyMax: 1));

        // Each group's quads lie in its volume and, but for the fluid's, look its way
        int opaque = 0, fluid = 0;
        foreach (var g in mesh.Groups)
        {
            var wet = g.Face == LodGroup.Water;
            var quads = (wet ? mesh.WaterVertices : mesh.Vertices).GetRange(wet ? fluid : opaque, g.Quads * 4);
            if (wet) fluid += quads.Count;
            else opaque += quads.Count;
            var low = new Vector3(g.Ci, g.Cy, g.Cj) * Chunk.Size;
            Assert.All(quads, v => Assert.Equal(low, Vector3.Clamp(low, v.Position - new Vector3(Chunk.Size), v.Position)));
            if (wet) continue;
            for (var q = 0; q < quads.Count; q += 4)
            {
                var winding = Vector3.Cross(quads[q + 1].Position - quads[q].Position, quads[q + 2].Position - quads[q].Position);
                Assert.True(Vector3.Dot(winding, Chunk.CubeFaces[g.Face].normal) > 0);
            }
        }

        Assert.Equal(mesh.Vertices.Count, opaque);
        Assert.Equal(mesh.WaterVertices.Count, fluid);

        // Every quadrant's groups sit side by side, so a finer region standing in for it hides one range
        var half = Span / 2;
        var quadrants = mesh.Groups.Select(g => (g.Cy * Chunk.Size / LodRegion.SlabBlocks, g.Face, g.Ci / half * 2 + g.Cj / half)).ToList();
        var seen = new HashSet<(int, byte, int)>();
        for (var i = 0; i < quadrants.Count; i++)
        {
            if (i > 0 && quadrants[i] == quadrants[i - 1]) continue;
            Assert.True(seen.Add(quadrants[i]), $"quadrant {quadrants[i]} split into two ranges");
        }
    }

    [Fact]
    public void APassSkipsOnlyFacesThatLookAwayOrLieOutOfView()
    {
        // Hills with a floating slab high over them, so some eyes stand under faces and some between the slabs
        var stone = Id("stone");
        var mesh = Build(RegionStore((x, y, z) =>
            y < 8 + (x * 7 + z * 3) % 9 || (y is >= 300 and < 310 && x is >= 16 and < 48) ? stone : (ushort)0, cyMax: 20));
        var region = new LodRegion(null, mesh with { Vertices = [], Indices = [], WaterVertices = [], WaterIndices = [] });
        var set = new LodRegionSet(new ConcurrentDictionary<(int, int, int), LodRegion>(), []);
        set.AddRegion((Level, 0, 0), region);
        new LodCoverPass(set).UpdateCoverFlags(new ChunkManager(null!), new Vector3(1000, 0, 1000));

        var runs = new LodDrawRuns();
        var rng = new Random(5);
        var skipped = 0;
        for (var i = 0; i < 60; i++)
        {
            var eye = new Vector3(rng.Next(-300, 300), rng.Next(-20, 500), rng.Next(-300, 300));
            var ahead = Vector3.Normalize(new Vector3(rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f));
            var view = Matrix4x4.CreateLookAt(eye, eye + ahead, Vector3.UnitY)
                       * Matrix4x4.CreatePerspectiveFieldOfView(1.2f, 1.7f, 0.1f, 4096f);
            region.CollectOpaqueRuns(runs, new Frustum(view), eye);
            var drawn = new bool[mesh.Indices.Count / 6];
            for (var r = 0; r < runs.Count; r++) Array.Fill(drawn, true, runs.First(r) / 6, runs.Length(r) / 6);
            for (var q = 0; q < drawn.Length; q++)
            {
                if (drawn[q]) continue;
                skipped++;
                var corners = mesh.Vertices.GetRange(q * 4, 4).Select(v => v.Position).ToList();
                var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
                var facesEye = Vector3.Dot(normal, eye - corners[0]) > 0;
                var inView = corners.Any(c => Vector4.Transform(new Vector4(c, 1f), view) is var p
                                              && Math.Abs(p.X) < p.W && Math.Abs(p.Y) < p.W && p.Z > 0);
                Assert.False(facesEye && inView, $"quad {q} went missing from {eye}");
            }
        }

        Assert.True(skipped > 0, "nothing was ever skipped");
    }

    [Fact]
    public void ConcurrentBuildsOfOneRegionAreIdentical()
    {
        // The mesher's grids are per thread, so builds on several LodGen workers at once never see each other's cells
        ushort stone = Id("stone"), water = Id("water");
        var store = RegionStore((x, y, z) => y < 6 + (x * 5 + z * 11) % 13 ? stone : y < 12 ? water : (ushort)0);
        var reference = Build(store);

        var builds = new LodMeshData[8];
        Parallel.For(0, builds.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => builds[i] = Build(store));

        Assert.All(builds, b =>
        {
            Assert.True(reference.Vertices.SequenceEqual(b.Vertices));
            Assert.True(reference.Indices.SequenceEqual(b.Indices));
            Assert.True(reference.WaterVertices.SequenceEqual(b.WaterVertices));
            Assert.Equal(reference.Groups, b.Groups);
        });
    }

    [Fact]
    public void TheZOrderWalkVisitsEveryColumnOnce()
    {
        var visited = new HashSet<(int, int)>();
        for (var m = 0; m < Span * Span; m++)
        {
            var (ci, cj) = LodVoxelMesher.ColumnOfZOrder(m);
            Assert.InRange(ci, 0, Span - 1);
            Assert.InRange(cj, 0, Span - 1);
            Assert.True(visited.Add((ci, cj)));
        }
    }
}
