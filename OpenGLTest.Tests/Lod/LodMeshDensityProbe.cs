using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Data;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// A MEASUREMENT HARNESS for the far LOD's mesh density, not a regression guard: it records a few regions of real
/// worldgen through the scanner and prints, per level, the vertices a region costs and what they are (faces by
/// direction, biome-tinted overlay quads, quads that stayed one cell because their corners are shaded), so a mesher
/// change can report its before/after vertex budget on the same terrain. The only assertion is anti-vacuity.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Category", "Probe")]
[Trait("Isolation", "Seed")]
public sealed class LodMeshDensityProbe(ITestOutputHelper output)
{
    [Fact]
    public void RealRegionsMeshDensity()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var manager = new ChunkManager(null!);
        var store = new LodCellStore();
        var scanner = new LodFarScanner(store, manager, new StreamingFocus(), () => true);
        var total = 0;
        foreach (var (level, rx, rz) in new[] { (0, 0, 0), (0, 5, -3), (0, -7, 4), (0, -10, 1), (0, -9, 0), (1, 0, 0), (1, 3, 2), (1, -5, 0), (2, 0, 0), (2, -3, 0) })
        {
            var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
            for (var ci = 0; ci < span; ci++)
            for (var cj = 0; cj < span; cj++)
                if (!store.TryGet(rx * span + ci, rz * span + cj, out _))
                    scanner.ScanColumn(rx * span + ci, rz * span + cj, () => false);

            var sw = Stopwatch.StartNew();
            var mesh = LodVoxelMesher.Build(level, rx, rz, store, manager.WorldSource)!;
            var ms = sw.Elapsed.TotalMilliseconds;
            total += mesh.Vertices.Count;
            output.WriteLine(Describe(level, rx, rz, mesh, ms));
            output.WriteLine("    top tiles: " + TopTiles(mesh));
        }

        Assert.True(total > 0);
    }

    private static string Describe(int level, int rx, int rz, LodMeshData mesh, double ms)
    {
        var cell = LodChunkCells.CellBlocks(level);
        int up = 0, down = 0, side = 0, tinted = 0, single = 0, shaded = 0;
        for (var q = 0; q + 3 < mesh.Vertices.Count; q += 4)
        {
            var quad = mesh.Vertices.GetRange(q, 4);
            var ys = quad.Select(v => v.Position.Y).Distinct().Count();
            var flatY = ys == 1;
            if (flatY && quad[0].Position.Y >= quad.Max(v => v.Position.Y)) up++;
            if (!flatY) side++;
            if (quad[0].IsBiomeTinted) tinted++;
            var extent = Extent(quad);
            if (extent <= cell * cell) single++;
            if (quad.Select(v => v.PackedColor & 0xFF).Distinct().Count() > 1) shaded++;
        }

        down = mesh.Vertices.Count / 4 - up - side;
        var quads = mesh.Vertices.Count / 4;
        return $"L{level} ({rx},{rz}) {ms,6:F1} ms  verts {mesh.Vertices.Count,6} quads {quads,5} " +
               $"water {mesh.WaterVertices.Count / 4,4} | flat {up + down,5} side {side,5} tinted {tinted,5} " +
               $"one-cell {single,5} ({100.0 * single / Math.Max(1, quads):F0}%) shaded {shaded,5} " +
               $"({100.0 * shaded / Math.Max(1, quads):F0}%) groups {mesh.Groups.Length}";
    }

    // The tiles that cost the most quads, named by the first block that shows them
    private static string TopTiles(LodMeshData mesh)
    {
        var names = new Dictionary<int, string>();
        foreach (var block in BlockType.ById)
        {
            if (block == null) continue;
            foreach (var tile in block.FaceTiles) names.TryAdd(tile, block.Name);
            if (block.BiomeTint is not { } tint) continue;
            foreach (var tile in tint.Base) names.TryAdd(tile, block.Name + "/base");
            foreach (var tile in tint.Tinted) names.TryAdd(tile, block.Name + "/tint");
        }

        var counts = new Dictionary<int, int>();
        for (var q = 0; q < mesh.Vertices.Count; q += 4)
            counts[mesh.Vertices[q].Layer] = counts.GetValueOrDefault(mesh.Vertices[q].Layer) + 1;
        return string.Join(", ", counts.OrderByDescending(kv => kv.Value).Take(6)
            .Select(kv => $"{names.GetValueOrDefault(kv.Key, kv.Key.ToString())} {kv.Value}"));
    }

    // The quad's area in blocks squared
    private static float Extent(List<Vertex> quad)
    {
        var min = quad.Aggregate(quad[0].Position, (m, v) => System.Numerics.Vector3.Min(m, v.Position));
        var max = quad.Aggregate(quad[0].Position, (m, v) => System.Numerics.Vector3.Max(m, v.Position));
        var d = max - min;
        var dims = new[] { d.X, d.Y, d.Z }.Where(x => x > 0).ToArray();
        return dims.Length < 2 ? 0 : dims[0] * dims[1];
    }
}
