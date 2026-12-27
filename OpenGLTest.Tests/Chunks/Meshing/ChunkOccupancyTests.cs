using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Effects.Flora;
using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>The occlusion cull tests only the boxes <see cref="ChunkOccupancy"/> marks, so an unmarked box that holds
/// geometry would be a hole in the world.</summary>
[Collection("Leaf style")]
public sealed class ChunkOccupancyTests
{
    public ChunkOccupancyTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryPointARunDrawsLiesInOneOfItsMarkedBoxesHoweverTheWindMovesIt(int seed)
    {
        var (manager, center) = ShadowCasterMeshTests.Soup(seed);
        var mesh = center.GenerateMeshData(manager, greedy: true, shadowCasters: true)!;
        var ranges = ChunkIndexRanges.Of(mesh);
        var rng = new Random(seed);
        Span<int> firsts = stackalloc int[ChunkIndexRanges.MaxFacingRuns];
        Span<int> counts = stackalloc int[ChunkIndexRanges.MaxFacingRuns];
        for (var trial = 0; trial < 12; trial++)
        {
            var eye = center.WorldMin + new Vector3(rng.Next(-30, 46), rng.Next(-30, 46), rng.Next(-30, 46));
            var runs = ranges.FacingRuns(ranges.CameraIndexCount(fins: true, spread: true), eye, center.WorldMin, firsts, counts);
            for (var r = 0; r < runs; r++)
            {
                var boxes = Marked(mesh.Occupancy, mesh.Occupancy.MaskOf(firsts[r], counts[r], ranges.SolidEnds));
                for (var i = firsts[r]; i < firsts[r] + counts[r]; i += 3)
                {
                    var p = PointOf(mesh, i, rng);
                    Assert.Contains(boxes, b => Vector3.Min(p, b.A) == b.A && Vector3.Max(p, b.B) == b.B);
                }
            }
        }
    }

    [Fact]
    public void TheAirAroundALoneCubeIsNotMarked()
    {
        var quad = new List<Vertex>();
        foreach (var (x, y) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) })
            quad.Add(new Vertex { Position = new Vector3(x, y, 0f) });
        // The same quad again at the chunk's far corner, so the bounds span the whole chunk
        for (var i = 0; i < 4; i++) quad.Add(quad[i] with { Position = quad[i].Position + new Vector3(15f) });
        uint[] indices = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7];

        var occupancy = ChunkOccupancy.Of(CollectionsMarshal.AsSpan(quad), indices, indices.Length, default);

        var boxes = Marked(occupancy, occupancy.MaskOf(0, indices.Length, default));
        Assert.Equal(2, boxes.Count);
        Assert.DoesNotContain(boxes, b => Vector3.Min(new Vector3(8f), b.A) == b.A && Vector3.Max(new Vector3(8f), b.B) == b.B);
    }

    // The boxes a mask names, cut from the bounds as the cull cuts them
    private static List<(Vector3 A, Vector3 B)> Marked(in ChunkOccupancy occupancy, ulong mask)
    {
        var boxes = new List<(Vector3, Vector3)>();
        const int n = ChunkOccupancy.Grid;
        for (var i = 0; i < 64; i++)
        {
            if ((mask >> i & 1) == 0) continue;
            HizOcclusion.SubBox(ChunkOccupancy.Corner(occupancy.PackedMin), ChunkOccupancy.Corner(occupancy.PackedMax), n,
                i / (n * n), i / n % n, i % n, out var a, out var b);
            boxes.Add((a, b));
        }

        return boxes;
    }

    // A random point of the triangle at index i, its swaying corners blown a random way as far as the wind can and a
    // plant's also pushed by a body that stands somewhere by it
    private static Vector3 PointOf(ChunkMeshData mesh, int i, Random rng)
    {
        var middle = mesh.Vertices[(int)mesh.Indices[i]].Position;
        Vector4[] at = [new Vector4(middle + new Vector3(rng.NextSingle() - 0.5f, 0f, rng.NextSingle() - 0.5f) * 2f, 0.3f)];
        Vector4[] body = [new Vector4(1.8f, 1f, 0f, 0f)];
        float u = rng.NextSingle(), v = rng.NextSingle();
        if (u + v > 1f) (u, v) = (1f - u, 1f - v);
        return Corner(0) * (1f - u - v) + Corner(1) * u + Corner(2) * v;

        Vector3 Corner(int k)
        {
            var vertex = mesh.Vertices[(int)mesh.Indices[i + k]];
            var blown = new Vector3(rng.Next(-1, 2), rng.Next(-1, 2), rng.Next(-1, 2)) * ShadowCasterCull.SwayReachBlocks;
            if (vertex.IsRooted) blown += FloraPush.Offset(vertex.Position, Vector3.Zero, vertex.SwayWeight, vertex.WaterSurface, at, body);
            return vertex.IsSwaying ? vertex.Position + blown : vertex.Position;
        }
    }
}
