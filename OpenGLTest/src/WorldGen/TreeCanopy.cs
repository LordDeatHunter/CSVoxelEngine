using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using VoxelEngine.Chunks;
using VoxelEngine.Lod;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The far-LOD canopy over the tree worldgen: the grown canopy tops per chunk column (the batch
/// canopy the first LOD ring reads), the species' crown proxies the farther rings read, and the
/// felled-canopy markers player edits leave (<see cref="PoisonCanopy"/>) and the crowns a reactive
/// growth added back (<see cref="SetCanopyAdded"/>), which the per-world LOD edit save carries. Lookups are safe from any thread; the markers are written on the main
/// thread. <see cref="TreeGenerator"/> forwards its public canopy queries here.
/// </summary>
internal static class TreeCanopy
{
    // Canopy tops per chunk column (index (x & mask) << shift | (z & mask)): the highest leaf
    // cell over each ground column, 0 where the sky is clear, plus the leaf block that owns
    // that top cell. The far LOD reads both instead of block data so distant forests show in the
    // right foliage. Entries are a pure function of the chunk column (BuildCanopyTops reads only
    // the cell batches, themselves a pure function of their cell), so eviction is always safe --
    // edits never enter here, they live in CanopyDisturbed, which the CALLERS consult.
    internal sealed class CanopyColumns(int[] tops, ushort[] leafBlocks)
    {
        public readonly int[] Tops = tops;
        public readonly ushort[] LeafBlocks = leafBlocks;
    }

    // Retained for canopy queries and compatibility tests. The LOD mesh now derives separate
    // per-tree prisms instead of raising its terrain shell to these column tops.
    private static readonly GenerationalCache<(int X, int Z), CanopyColumns> CanopyCache =
        new(WorldGenerationConfig.TreeCanopyCacheCapacity, WorldGenerationConfig.TreeCanopyCacheGenerations);

    // Static delegate, not a lambda at the call site: a closure would allocate on every call, hits
    // included, on the LOD builder thread (see BuildShapeFor).
    private static readonly Func<(int X, int Z), CanopyColumns> BuildCanopyFor =
        static key => BuildCanopyTops(key.X, key.Z);

    // The legacy column-query form of the species proxy, retained for API callers and tests.
    private static readonly GenerationalCache<(int X, int Z), CanopyColumns> ProxyCanopyCache =
        new(WorldGenerationConfig.TreeProxyCanopyCacheCapacity, WorldGenerationConfig.TreeProxyCanopyCacheGenerations);

    // Static delegate, not a lambda at the call site (see BuildShapeFor).
    private static readonly Func<(int X, int Z), CanopyColumns> BuildProxyCanopyFor =
        static key => BuildProxyCanopyTops(key.X, key.Z);

    // Fine columns whose canopy was edited by the player (mined wood/leaves, blasts, fells).
    // The static canopy above knows nothing of edits, so lookups here read 0 (no bump) rather
    // than resurrecting a chopped crown at long range. Entries are gameplay truth and are never
    // evicted: one bit per fine column, kept per chunk column (4 words of 64 bits, indexed like
    // the canopy arrays), so a fell costs a handful of 32-byte entries instead of a thousand
    // dictionary entries, and nothing is ever cleared wholesale. The words are set with an atomic
    // Or on the main thread and read lock-free by the LOD builders.
    // Process-global but per WORLD: WorldSeed.Apply resets it between worlds (ResetCanopyDisturbed),
    // and a save carries it across a restart through LodEditState (lod-edits.bin).
    private static readonly ConcurrentDictionary<(int X, int Z), ulong[]> CanopyDisturbed = new();

    private const int DisturbedWords = Chunk.Size * Chunk.Size / 64;

    // Static delegate, not a lambda at the call site (see BuildShapeFor).
    private static readonly Func<(int X, int Z), ulong[]> NewDisturbedWords = static _ => new ulong[DisturbedWords];

    // Canopy a reactive growth added (TreeGrowthWriter): per fine column, the grown tree's real top
    // cell, the tree run under it and the top cell's block, packed by PackAdded into a long,
    // LodSurface.None where none. The generated canopy knows nothing of a tree the player grew, so without this a grown
    // crown stays invisible at range until a reload. It wins over a disturbed marker (a grow
    // poisons its columns and then adds the real top back) and over the generated canopy, and
    // PoisonCanopy clears it, so a later mine, fell, blast or decay removes the grown crown again.
    // Gameplay truth like CanopyDisturbed, so it never enters a GenerationalCache; same publish
    // order as LodSurface (the bucket through the dictionary, each element by Volatile.Write).
    private static readonly ConcurrentDictionary<(int X, int Z), long[]> CanopyAdded = new();

    private static int _canopyAddedVersion;

    private static long[] NewAddedBucket()
    {
        var bucket = new long[Chunk.Size * Chunk.Size];
        Array.Fill(bucket, LodSurface.None);
        return bucket;
    }

    private static int FineIndex(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    // The run field's wood flag; the rest of its 16 bits is the run's height in cells less one
    private const int RunWoodBit = 0x8000;
    private const int MaxRunDepth = RunWoodBit - 1;

    /// <summary>
    /// An added record: the top cell (any int) in bits 32-63, the tree run under it in bits 16-31 (how many cells it
    /// reaches under the top, capped, with bit 31 set when the run holds wood) and the top cell's block in the low 16
    /// bits, where <see cref="LodSurface.Pack"/> keeps its block too, so the LOD edit save remaps both tables' blocks
    /// alike. Never <see cref="LodSurface.None"/>: that would need the top <see cref="int.MinValue"/>.
    /// </summary>
    internal static long PackAdded(int top, int bottom, bool hasWood, ushort block)
    {
        var depth = (int)Math.Clamp((long)top - bottom, 0, MaxRunDepth);
        return ((long)top << 32) | ((long)((hasWood ? RunWoodBit : 0) | depth) << 16) | block;
    }

    /// <summary>Inverse of <see cref="PackAdded"/>.</summary>
    internal static void UnpackAdded(long value, out int top, out int bottom, out bool hasWood, out ushort block)
    {
        top = (int)(value >> 32);
        var run = (int)((value >> 16) & 0xFFFF);
        hasWood = (run & RunWoodBit) != 0;
        bottom = top - (run & MaxRunDepth);
        block = (ushort)(value & 0xFFFF);
    }

    /// <summary>The grown tree over (x, z): its top cell, the bottom of the unbroken tree run under it, whether that run
    /// holds wood (a trunk), and the top cell's block (a leaf, or the wood of a bare top).</summary>
    internal static bool TryGetAdded(int x, int z, out int top, out int bottom, out bool hasWood, out ushort block)
    {
        top = bottom = 0;
        hasWood = false;
        block = BlockType.Air;
        if (!CanopyAdded.TryGetValue((x >> Chunk.SizeShift, z >> Chunk.SizeShift), out var bucket))
            return false;
        var value = Volatile.Read(ref bucket[FineIndex(x, z)]);
        if (value == LodSurface.None)
            return false;
        UnpackAdded(value, out top, out bottom, out hasWood, out block);
        // A tree standing on a sky island is above the far LOD's reach (it never draws the island)
        if (bottom >= WorldGenerationConfig.SkyIslandBottomY)
            return false;
        // A block this run no longer knows (a save read it back as air) is no tree at all
        return block != BlockType.Air;
    }

    // An added record's crown: its top and leaf, false when it has none (a bare trunk's wood top is no crown)
    private static bool TryGetAddedCrown(int x, int z, out int top, out ushort leaf) =>
        TryGetAdded(x, z, out top, out _, out _, out leaf) && TreeGenerator.IsLeaf(leaf);

    private static void ClearAdded(int x, int z)
    {
        if (!CanopyAdded.TryGetValue((x >> Chunk.SizeShift, z >> Chunk.SizeShift), out var bucket))
            return;
        ref var slot = ref bucket[FineIndex(x, z)];
        if (Volatile.Read(ref slot) == LodSurface.None)
            return;
        Volatile.Write(ref slot, LodSurface.None);
        Interlocked.Increment(ref _canopyAddedVersion);
    }

    internal static bool IsDisturbed(int x, int z)
    {
        if (!CanopyDisturbed.TryGetValue((x >> Chunk.SizeShift, z >> Chunk.SizeShift), out var words))
            return false;
        var i = FineIndex(x, z);
        return (Volatile.Read(ref words[i >> 6]) & (1UL << (i & 63))) != 0;
    }

    /// <summary>Whether a disturbed fine column falls in the half-open rectangle. Reads only
    /// the existing chunk buckets, including rectangles crossing negative chunk boundaries.</summary>
    internal static bool AnyDisturbed(int minX, int minZ, int maxX, int maxZ)
    {
        if (minX >= maxX || minZ >= maxZ) return false;
        var lastX = (maxX - 1) >> Chunk.SizeShift;
        var lastZ = (maxZ - 1) >> Chunk.SizeShift;
        for (var cx = minX >> Chunk.SizeShift; cx <= lastX; cx++)
        for (var cz = minZ >> Chunk.SizeShift; cz <= lastZ; cz++)
        {
            if (!CanopyDisturbed.TryGetValue((cx, cz), out var words)) continue;
            var x0 = cx == (minX >> Chunk.SizeShift) ? minX & Chunk.SizeMask : 0;
            var x1 = cx == lastX ? ((maxX - 1) & Chunk.SizeMask) + 1 : Chunk.Size;
            var z0 = cz == (minZ >> Chunk.SizeShift) ? minZ & Chunk.SizeMask : 0;
            var z1 = cz == lastZ ? ((maxZ - 1) & Chunk.SizeMask) + 1 : Chunk.Size;
            var zMask = ((1UL << (z1 - z0)) - 1) << z0;
            for (var x = x0; x < x1; x++)
            {
                var first = x << Chunk.SizeShift;
                if ((Volatile.Read(ref words[first >> 6]) & (zMask << (first & 63))) != 0) return true;
            }
        }
        return false;
    }

    private static void MarkDisturbed(int x, int z)
    {
        var words = CanopyDisturbed.GetOrAdd((x >> Chunk.SizeShift, z >> Chunk.SizeShift), NewDisturbedWords);
        var i = FineIndex(x, z);
        Interlocked.Or(ref words[i >> 6], 1UL << (i & 63));
    }

    internal static bool HasAdded => !CanopyAdded.IsEmpty;

    /// <summary>Drops the cached canopy tops (real and proxy); called by <see cref="TreeGenerator.ResetCaches"/> only.</summary>
    internal static void ResetCaches()
    {
        CanopyCache.Clear();
        ProxyCanopyCache.Clear();
    }

    /// <summary>
    /// Forgets every felled-canopy marker and every added grown crown, which belong to the previous
    /// world's edits; only <see cref="WorldSeed.Apply"/> calls it.
    /// </summary>
    internal static void ResetCanopyDisturbed()
    {
        CanopyDisturbed.Clear();
        CanopyAdded.Clear();
    }

    /// <summary>
    /// Highest canopy cell over the ground column (x, z), or 0 under open sky. Disturbed
    /// columns (see <see cref="PoisonCanopy"/>) read 0 unless a grown crown was added back over
    /// them (<see cref="SetCanopyAdded"/>). Safe to call from any thread.
    /// </summary>
    public static int CanopyTop(int x, int z)
    {
        if (TryGetAddedCrown(x, z, out var added, out _))
            return added;
        if (IsDisturbed(x, z))
            return 0;

        return GetCanopyTops(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            [((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
    }

    public static ushort CanopyLeafBlock(int x, int z)
    {
        if (TryGetAddedCrown(x, z, out _, out var addedLeaf))
            return addedLeaf;
        if (IsDisturbed(x, z))
            return BlockType.Air;

        TryGetCanopy(x, z, out _, out var leaf);
        return leaf;
    }

    /// <summary>The grown canopy over (x, z); see <see cref="TryGetCanopy(int, int, bool, out int, out ushort)"/>.</summary>
    public static bool TryGetCanopy(int x, int z, out int top, out ushort leaf) =>
        TryGetCanopy(x, z, proxy: false, out top, out leaf);

    /// <summary>
    /// The canopy top over the ground column (x, z) and the leaf block wearing it; false under
    /// open sky or where the canopy was disturbed (see <see cref="PoisonCanopy"/>). A grown crown
    /// added over the column (<see cref="SetCanopyAdded"/>) answers first, on every ring. With
    /// <paramref name="proxy"/> it reads the species' <c>lod</c> crown proxies instead of the
    /// grown trees, which never runs tree growth (the far rings, <see cref="LodLevelSpec.ProxyCanopy"/>).
    /// Safe to call from any thread.
    /// </summary>
    public static bool TryGetCanopy(int x, int z, bool proxy, out int top, out ushort leaf)
    {
        if (TryGetAddedCrown(x, z, out top, out leaf))
            return true;
        top = 0;
        leaf = BlockType.Air;
        if (IsDisturbed(x, z))
            return false;

        var entry = proxy
            ? GetProxyCanopyColumns(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            : GetCanopyColumns(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        top = entry.Tops[i];
        if (top <= 0)
            return false;
        leaf = entry.LeafBlocks[i];
        return true;
    }

    /// <summary>
    /// Marks the canopy columns within Chebyshev <paramref name="radius"/> of (x, z) as disturbed
    /// (see <see cref="CanopyTop"/>). A single mined or blasted wood or leaf cell passes
    /// <see cref="TreeGenerator.SingleEditPoisonRadius"/>; a felled tree passes <see cref="TreeGenerator.FellPoisonRadiusFor(ushort)"/>
    /// once at the break, which covers its whole canopy. It also clears any grown crown added over
    /// those columns (<see cref="SetCanopyAdded"/>): add after poisoning, never before.
    /// </summary>
    public static void PoisonCanopy(int x, int z, int radius)
    {
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
        {
            MarkDisturbed(x + dx, z + dz);
            ClearAdded(x + dx, z + dz);
        }

        Interlocked.Increment(ref _canopyEditVersion);
    }

    /// <summary>
    /// Records that a reactive growth left a tree over ground column (x, z) whose top cell is
    /// <paramref name="top"/> wearing <paramref name="block"/> (a leaf, or a bare top's wood), its unbroken run reaching
    /// down to <paramref name="bottom"/> (the top itself when omitted) and holding wood when <paramref name="hasWood"/>,
    /// so the far LOD draws its trunk and crown. Call after <see cref="PoisonCanopy"/> for the column, which is what
    /// clears an older record. Main thread. Returns false when the column already held exactly this record.
    /// </summary>
    public static bool SetCanopyAdded(int x, int z, int top, ushort block, int? bottom = null, bool hasWood = false)
    {
        var packed = PackAdded(top, bottom ?? top, hasWood, block);
        var bucket = CanopyAdded.GetOrAdd((x >> Chunk.SizeShift, z >> Chunk.SizeShift), static _ => NewAddedBucket());
        ref var slot = ref bucket[FineIndex(x, z)];
        if (Volatile.Read(ref slot) == packed)
            return false;

        Volatile.Write(ref slot, packed);
        Interlocked.Increment(ref _canopyAddedVersion);
        return true;
    }

    /// <summary>Bumped by every <see cref="SetCanopyAdded"/> or clear that changes a column, so a save can tell whether anything changed.</summary>
    internal static int CanopyAddedVersion => Volatile.Read(ref _canopyAddedVersion);

    /// <summary>A copy of every added-canopy bucket that holds a record, for the per-world LOD edit save (<c>LodEditState</c>). Main thread.</summary>
    internal static List<(int CX, int CZ, long[] Values)> ExportCanopyAdded()
    {
        var result = new List<(int CX, int CZ, long[] Values)>();
        foreach (var (key, bucket) in CanopyAdded)
        {
            var copy = new long[bucket.Length];
            var any = false;
            for (var i = 0; i < copy.Length; i++)
            {
                copy[i] = Volatile.Read(ref bucket[i]);
                any |= copy[i] != LodSurface.None;
            }

            if (any) result.Add((key.X, key.Z, copy));
        }

        return result;
    }

    /// <summary>
    /// Merges saved added-canopy records into the live table; a live record always wins, so an
    /// import never undoes a grow made first. Call before <c>LodManager.Start</c>. Leaves
    /// <see cref="CanopyAddedVersion"/> alone: the imported state is what the file holds.
    /// </summary>
    internal static void ImportCanopyAdded(IEnumerable<(int CX, int CZ, long[] Values)> buckets)
    {
        foreach (var (cx, cz, values) in buckets)
        {
            long[]? bucket = null;
            var n = Math.Min(values.Length, Chunk.Size * Chunk.Size);
            for (var i = 0; i < n; i++)
            {
                if (values[i] == LodSurface.None) continue;
                bucket ??= CanopyAdded.GetOrAdd((cx, cz), static _ => NewAddedBucket());
                if (Volatile.Read(ref bucket[i]) == LodSurface.None)
                    Volatile.Write(ref bucket[i], values[i]);
            }
        }
    }

    private static int _canopyEditVersion;

    /// <summary>Bumped once per <see cref="PoisonCanopy"/> call, so a save can tell whether anything changed.</summary>
    internal static int CanopyEditVersion => Volatile.Read(ref _canopyEditVersion);

    /// <summary>Every felled-canopy marker, for the per-world LOD edit save (<c>LodEditState</c>).</summary>
    internal static (int X, int Z)[] ExportCanopyDisturbed()
    {
        var columns = new List<(int X, int Z)>();
        foreach (var ((cx, cz), words) in CanopyDisturbed)
        for (var i = 0; i < Chunk.Size * Chunk.Size; i++)
        {
            if ((Volatile.Read(ref words[i >> 6]) & (1UL << (i & 63))) != 0)
                columns.Add(((cx << Chunk.SizeShift) + (i >> Chunk.SizeShift), (cz << Chunk.SizeShift) + (i & Chunk.SizeMask)));
        }
        return columns.ToArray();
    }

    /// <summary>
    /// Adds saved felled-canopy markers to the live set (a marker is a plain flag, so the union is
    /// the merge). Call before <c>LodManager.Start</c> so the first region builds see it. Leaves
    /// <see cref="CanopyEditVersion"/> alone: the imported markers are what the file holds.
    /// </summary>
    internal static void ImportCanopyDisturbed(IEnumerable<(int X, int Z)> columns)
    {
        foreach (var (x, z) in columns)
            MarkDisturbed(x, z);
    }

    internal static int[] GetCanopyTops(int chunkX, int chunkZ) => GetCanopyColumns(chunkX, chunkZ).Tops;

    internal static CanopyColumns GetCanopyColumns(int chunkX, int chunkZ) =>
        CanopyCache.GetOrAdd((chunkX, chunkZ), BuildCanopyFor);

    internal static CanopyColumns GetProxyCanopyColumns(int chunkX, int chunkZ) =>
        ProxyCanopyCache.GetOrAdd((chunkX, chunkZ), BuildProxyCanopyFor);

    // Raises each ground column under a nearby tree's leaf cells to the highest leaf cell above
    // it. Trunks up to ReachHorizontal outside the chunk column still overhang it. The canopy is
    // the BATCH canopy -- the same cell walk Stamp does, over the same TreeBatch shapes -- so it is
    // what the chunks stamp, and the first LOD ring agrees with the full-detail chunks that
    // replace it. The far rings never come here: they read the per-species proxy instead.
    private static CanopyColumns BuildCanopyTops(int chunkX, int chunkZ)
    {
        var r = TreeGenerator.ReachHorizontal;
        var x0 = chunkX * Chunk.Size;
        var z0 = chunkZ * Chunk.Size;
        var x1 = x0 + Chunk.Size;
        var z1 = z0 + Chunk.Size;
        var tops = new int[Chunk.Size * Chunk.Size];
        var leaves = new ushort[Chunk.Size * Chunk.Size];

        var cx0 = TreeGenerator.CellOf(x0 - r);
        var cx1 = TreeGenerator.CellOf(x1 - 1 + r);
        var cz0 = TreeGenerator.CellOf(z0 - r);
        var cz1 = TreeGenerator.CellOf(z1 - 1 + r);
        for (var cx = cx0; cx <= cx1; cx++)
        for (var cz = cz0; cz <= cz1; cz++)
        foreach (var shape in TreeBatches.BatchOf(cx, cz).Trees)
        {
            var species = shape.Species;
            if (!species.HasLeaves)
                continue;
            if (shape.X + r < x0 || shape.X - r >= x1 || shape.Z + r < z0 || shape.Z - r >= z1)
                continue;

            var cells = shape.Cells;
            for (var c = shape.WoodCount; c < cells.Length; c++)
            {
                var lx = cells[c].X - x0;
                var lz = cells[c].Z - z0;
                if ((uint)lx >= Chunk.Size || (uint)lz >= Chunk.Size)
                    continue;

                var i = (lx << Chunk.SizeShift) | lz;
                if (cells[c].Y > tops[i])
                {
                    tops[i] = cells[c].Y;
                    leaves[i] = species.LeavesId;
                }
            }
        }

        return new CanopyColumns(tops, leaves);
    }

    // The proxy canopy of a chunk column: every leafy trunk TryGetTree accepts within ProxyReach
    // (the ONE placement source, shared with the real path) raises the columns under its proxy
    // crown (LodCrownProxy) to base + offset, highest wins. Never calls ShapeOf or BatchOf, so the
    // far sweep runs no growth.
    private static CanopyColumns BuildProxyCanopyTops(int chunkX, int chunkZ)
    {
        var x0 = chunkX * Chunk.Size;
        var z0 = chunkZ * Chunk.Size;
        var tops = new int[Chunk.Size * Chunk.Size];
        var leaves = new ushort[Chunk.Size * Chunk.Size];

        for (var tx = x0 - TreeGenerator.ProxyReach; tx < x0 + Chunk.Size + TreeGenerator.ProxyReach; tx++)
        for (var tz = z0 - TreeGenerator.ProxyReach; tz < z0 + Chunk.Size + TreeGenerator.ProxyReach; tz++)
        {
            if (!TreeGenerator.TryGetTree(tx, tz, out var species, out var baseY) || !species.HasLeaves)
                continue;

            var height = TreeGenerator.CrownHeightOf(species, tx, tz);
            var radius = species.CrownRadius;
            for (var dx = -radius; dx <= radius; dx++)
            for (var dz = -radius; dz <= radius; dz++)
            {
                var lx = tx + dx - x0;
                var lz = tz + dz - z0;
                if ((uint)lx >= Chunk.Size || (uint)lz >= Chunk.Size)
                    continue;
                var offset = LodCrownProxy.TopOffset(species.LodProfile, height, radius, dx, dz);
                if (offset < 1)
                    continue;

                var i = (lx << Chunk.SizeShift) | lz;
                if (baseY + offset > tops[i])
                {
                    tops[i] = baseY + offset;
                    leaves[i] = species.LeavesId;
                }
            }
        }

        return new CanopyColumns(tops, leaves);
    }
}
