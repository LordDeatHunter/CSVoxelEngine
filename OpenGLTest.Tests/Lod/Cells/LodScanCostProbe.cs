using System;
using System.Diagnostics;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Lod.Cells;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Lod.Cells;

/// <summary>
/// A MEASUREMENT HARNESS for the far LOD's scanner, not a regression guard: it records a spread of real worldgen
/// columns the way <see cref="LodFarScanner"/> does on its thread (the ground band, then the sky band) and prints the
/// milliseconds a column cost, plus a hash of every recorded cell, so a scanner or worldgen change can report its
/// before/after cost per column and prove it recorded the very same cells. Run it with
/// <c>DOTNET_TieredCompilation=0</c> for the optimized code a long session settles on. The only assertion is
/// anti-vacuity.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Category", "Probe")]
[Trait("Isolation", "Seed")]
public sealed class LodScanCostProbe(ITestOutputHelper output)
{
    [Fact]
    public void ColumnScanCost()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var manager = new ChunkManager(null!);
        var store = new LodCellStore();
        var scanner = new LodFarScanner(store, manager, new StreamingFocus(), () => true);

        // Four 6x6 patches far apart (a spawn-side one, two mid-ring, one at the outer ring), each scanned in the
        // scanner's own neighbor order so the worldgen caches warm the way they do in game
        (int X, int Z)[] patches = [(0, 0), (40, -25), (-60, 30), (120, 70)];
        // FNV-1a, not HashCode: that one is seeded per process, and the hash must compare across runs
        var hash = 14695981039346656037UL;
        void Mix(int value) => hash = (hash ^ (uint)value) * 1099511628211UL;
        var columns = 0;
        var sw = Stopwatch.StartNew();
        foreach (var (px, pz) in patches)
        for (var dx = 0; dx < 6; dx++)
        for (var dz = 0; dz < 6; dz++)
        {
            scanner.ScanColumn(px + dx, pz + dz, () => false);
            columns++;
        }

        var ms = sw.Elapsed.TotalMilliseconds;
        var filled = 0;
        Span<ushort> cells = stackalloc ushort[LodChunkCells.CellCount];
        Span<byte> tops = stackalloc byte[LodChunkCells.CellCount];
        foreach (var (px, pz) in patches)
        for (var dx = 0; dx < 6; dx++)
        for (var dz = 0; dz < 6; dz++)
        {
            Assert.True(store.TryGet(px + dx, pz + dz, out var record));
            Mix(record.CyMin);
            for (var cy = record.CyMin; cy <= record.CyMax; cy++)
            {
                var chunk = record.Get(cy);
                Mix(cy);
                if (chunk == null) continue;
                filled++;
                chunk.CopyTo(cells, tops);
                foreach (var c in cells) Mix(c);
                foreach (var t in tops) Mix(t);
            }
        }

        output.WriteLine($"{columns} columns in {ms:F0} ms: {ms / columns:F2} ms a column, {filled} filled chunks, " +
                         $"cell hash {hash:X16}");
        Assert.True(filled > 0);
    }
}
