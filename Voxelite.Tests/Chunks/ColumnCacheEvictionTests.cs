using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Chunks;

/// <summary>
/// Item D2's output-preservation fact: a cache is a cache, so the same column must generate the same
/// blocks whether it was served as a hit, a miss or after an eviction. The gate looks for ZERO
/// difference: one FNV-1a fold over a lattice of probe columns and two generated surface chunks
/// (which run the composed path: the carvers, <c>WormCarver.Carve</c>, the water fill and the
/// trees) must be bit-identical before and after every column is dropped and regenerated.
///
/// <para><b>How the eviction is forced.</b> <see cref="ColumnCache.Reset"/> drops every cached
/// column at once, as <c>WorldSeed.Apply</c> and <c>WorldSeed.EndWorld</c> do. Sweeping more
/// columns than the cache holds would also age the probe out, but at a cost of twice the capacity
/// in column generations, and the generational eviction policy itself (rotation, promotion,
/// concurrent admission) is <c>GenerationalCacheTests</c>' job; what this fact owns is that a
/// regenerated column, and every chunk built from it, is the one that was dropped. The lattice and
/// the chunks are regenerated on <see cref="RegenThreads"/> threads at once, so the recompute runs
/// under the concurrency production has. Anti-vacuity is REFERENCE IDENTITY: the probe column
/// re-fetched after the reset must be a different instance.</para>
///
/// <para><b>A CellCache eviction test is deliberately absent.</b> <c>WormCarver.CellCache</c>'s
/// policy coverage is <c>GenerationalCacheTests</c>; its output coverage is the two generated
/// chunks folded into the hash below, which run <c>WormCarver.Carve</c> for real.</para>
/// </summary>
public sealed class ColumnCacheEvictionTests
{
    private readonly ITestOutputHelper _out;

    public ColumnCacheEvictionTests(ITestOutputHelper output)
    {
        _out = output;
        TestContent.EnsureLoaded();
    }

    /// <summary>The threads the regeneration after the reset runs on, the game's chunk-generation
    /// worker count as of 2026-09-19 (fixed, not read from <c>StreamingConfig</c>).</summary>
    private const int RegenThreads = 4;

    // The probe area, disjoint from every other test class's coordinates. The lattice is 8x8
    // columns on a stride of 3 (64 columns), anchored on the probe column itself.
    private const int ProbeX = 3100;
    private const int ProbeZ = -3100;
    private const int LatticeSide = 8;
    private const int LatticeStride = 3;

    private static readonly (int X, int Z)[] ChunkColumns = [(ProbeX, ProbeZ), (ProbeX + 5, ProbeZ + 7)];

    [Fact]
    public void WorldgenSurvivesForcedCacheEviction()
    {
        // 1. ANTI-VACUITY ON THE PROBE ITSELF, before anything else. A legitimately flat or
        //    uniform probe would compare equal trivially and this fact would pass while proving
        //    nothing about the generator.
        var probeBefore = ColumnCache.Get(ProbeX, ProbeZ);
        Assert.True(probeBefore.MinHeight != probeBefore.MaxHeight,
            $"probe column ({ProbeX}, {ProbeZ}) is flat (MinHeight == MaxHeight == " +
            $"{probeBefore.MinHeight}); pick another column - a flat probe cannot show a " +
            "generation difference");

        var probeChunk = SurfaceChunk(ProbeX * Chunk.Size + 8, ProbeZ * Chunk.Size + 8);
        var distinct = new HashSet<ushort>();
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
            distinct.Add(probeChunk.GetLocalBlock(x, y, z));
        Assert.True(distinct.Count >= 2,
            $"probe chunk holds only {distinct.Count} distinct block id(s); a uniform chunk " +
            "cannot show a generation difference");

        // 2. BEFORE: one fold over the whole composed worldgen path.
        var preHash = FoldEverything(SurfaceChunks());

        // 3. EVICT every column, then regenerate the lattice and the chunks concurrently.
        ColumnCache.Reset();
        var chunks = RegenerateConcurrently();

        // 4. AFTER: the eviction really happened...
        var probeAfter = ColumnCache.Get(ProbeX, ProbeZ);
        Assert.False(ReferenceEquals(probeBefore, probeAfter),
            "the probe column survived the reset, so nothing was evicted and this gate proved nothing");

        // ...and the regenerated column is element-wise identical, so a failure names the array
        // that moved instead of only reporting that a 64-bit fold moved.
        AssertColumnsIdentical(probeBefore, probeAfter);

        var postHash = FoldEverything(chunks);
        Assert.Equal(preHash, postHash);
        _out.WriteLine($"[hash] pre=0x{preHash:x16} post=0x{postHash:x16} threads={RegenThreads}");
    }

    private static Chunk[] SurfaceChunks() =>
        Array.ConvertAll(ChunkColumns, c => SurfaceChunk(c.X * Chunk.Size + 8, c.Z * Chunk.Size + 8));

    /// <summary>
    /// Regenerates the lattice columns and the surface chunks on <see cref="RegenThreads"/>
    /// dedicated threads pulling work from one shared counter, and returns the chunks. Failures are
    /// funneled into a <see cref="ConcurrentBag{T}"/> because an xUnit assertion thrown on a worker
    /// thread is swallowed and would let this fact pass silently, and every thread is joined before
    /// anything is asserted.
    /// </summary>
    private static Chunk[] RegenerateConcurrently()
    {
        var failures = new ConcurrentBag<string>();
        var chunks = new Chunk[ChunkColumns.Length];
        var jobs = LatticeSide * LatticeSide + ChunkColumns.Length;
        var next = -1;
        var threads = new Thread[RegenThreads];
        for (var t = 0; t < RegenThreads; t++)
        {
            threads[t] = new Thread(() =>
            {
                try
                {
                    for (var i = Interlocked.Increment(ref next); i < jobs; i = Interlocked.Increment(ref next))
                    {
                        if (i < ChunkColumns.Length)
                        {
                            var (cx, cz) = ChunkColumns[i];
                            chunks[i] = SurfaceChunk(cx * Chunk.Size + 8, cz * Chunk.Size + 8);
                            continue;
                        }

                        var cell = i - ChunkColumns.Length;
                        ColumnCache.Get(ProbeX + cell / LatticeSide * LatticeStride, ProbeZ + cell % LatticeSide * LatticeStride);
                    }
                }
                catch (Exception e)
                {
                    failures.Add(e.ToString());
                }
            })
            {
                IsBackground = true,
                Name = $"ColumnCacheRegen-{t}",
            };
            threads[t].Start();
        }

        foreach (var thread in threads) thread.Join();
        Assert.Empty(failures);
        return chunks;
    }

    /// <summary>
    /// Folds every generated byte this gate covers into one FNV-1a 64: the full
    /// <see cref="ColumnData"/> of a fixed lattice of probe columns and the block ids of the
    /// generated surface <paramref name="chunks"/>.
    /// </summary>
    private static ulong FoldEverything(Chunk[] chunks)
    {
        var h = Fnv.Init;

        for (var i = 0; i < LatticeSide; i++)
        for (var j = 0; j < LatticeSide; j++)
            h = FoldColumn(h, ColumnCache.Get(ProbeX + i * LatticeStride, ProbeZ + j * LatticeStride));

        foreach (var chunk in chunks)
            h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<ushort>(chunk.Storage.ToDense())));

        return h;
    }

    private static ulong FoldColumn(ulong h, ColumnData c)
    {
        h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<int>(c.Heights)));
        h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<byte>(c.DirtDepth)));
        h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<float>(c.EntranceWeight)));
        h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<float>(c.CaveIntensity)));
        h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<Biome>(c.Biomes)));
        h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<int>(c.Bed)));
        h = Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<int>(c.WaterLevel)));
        var scalars = new[] { c.MinHeight, c.MaxHeight, c.MaxWaterLevel };
        return Fnv.Add(h, MemoryMarshal.AsBytes(new ReadOnlySpan<int>(scalars)));
    }

    /// <summary>Exact, tolerance-free element-wise comparison of the probe column, so a
    /// regression reports WHICH array and WHICH index moved.</summary>
    private static void AssertColumnsIdentical(ColumnData before, ColumnData after)
    {
        AssertSame("Heights", before.Heights, after.Heights);
        AssertSame("DirtDepth", before.DirtDepth, after.DirtDepth);
        AssertSame("EntranceWeight", before.EntranceWeight, after.EntranceWeight);
        AssertSame("CaveIntensity", before.CaveIntensity, after.CaveIntensity);
        AssertSame("Biomes", before.Biomes, after.Biomes);
        AssertSame("Bed", before.Bed, after.Bed);
        AssertSame("WaterLevel", before.WaterLevel, after.WaterLevel);
        Assert.True(before.MinHeight == after.MinHeight,
            $"probe MinHeight changed across eviction: {before.MinHeight} -> {after.MinHeight}");
        Assert.True(before.MaxHeight == after.MaxHeight,
            $"probe MaxHeight changed across eviction: {before.MaxHeight} -> {after.MaxHeight}");
        Assert.True(before.MaxWaterLevel == after.MaxWaterLevel,
            $"probe MaxWaterLevel changed across eviction: {before.MaxWaterLevel} -> " +
            $"{after.MaxWaterLevel}");
    }

    private static void AssertSame<T>(string name, T[] before, T[] after) where T : struct
    {
        Assert.True(before.Length == after.Length,
            $"probe {name} length changed across eviction: {before.Length} -> {after.Length}");
        for (var i = 0; i < before.Length; i++)
            Assert.True(before[i].Equals(after[i]),
                $"probe {name}[{i}] changed across eviction: {before[i]} -> {after[i]}");
    }

    /// <summary>The surface chunk of a world column - the <c>BiomeTests</c> idiom, copied rather
    /// than shared (that helper is a private static on that class and there is no shared test
    /// helper type beyond <c>TestContent</c>).</summary>
    private static Chunk SurfaceChunk(int x, int z)
    {
        var height = ColumnCache.GetHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            [((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
        var cy = height >> Chunk.SizeShift;
        return new Chunk(null!, new Vector3(x >> Chunk.SizeShift, cy, z >> Chunk.SizeShift),
            generateBlockData: true);
    }

    private static class Fnv
    {
        internal const ulong Init = 14695981039346656037UL;
        private const ulong Prime = 1099511628211UL;

        internal static ulong Add(ulong h, ReadOnlySpan<byte> bytes)
        {
            foreach (var b in bytes) h = unchecked((h ^ b) * Prime);
            return h;
        }
    }
}
