using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace VoxelEngine.Chunks;

/// <summary>A simulation's cell access for one frame: reads and writes through a direct-mapped chunk cache and collects the chunks the writes touch for one MarkDirty batch. Each simulation owns its own instance (the fluid tick through <c>FluidCells</c>, the leaf decay directly), cleared by its own <see cref="BeginFrame"/> and flushed by its own <see cref="FlushDirty"/>, so neither ever sees the other's cache or dirty set. Main thread only.</summary>
internal sealed class ChunkCellCache
{
    // Chunks touched by this frame's writes, remeshed by FlushDirty. Packed chunk keys (ChunkKey)
    // rather than Vector3 so the set never pays the float-vector hashing tax.
    private readonly HashSet<long> _dirtyChunks = [];

    // The cells this frame's writes changed light or shadow in, as one box of chunk-local bounds per chunk holding
    // them: FlushDirty relights the reach of each box once, however many writes of the frame fell in it (a lava front
    // that steps through a chunk relights its neighbors once a tick, not once a cell)
    private readonly Dictionary<long, CellBox> _relit = [];

    private struct CellBox(int x, int y, int z)
    {
        public int MinX = x, MinY = y, MinZ = z, MaxX = x, MaxY = y, MaxZ = z;

        public void Add(int x, int y, int z)
        {
            MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y); MinZ = Math.Min(MinZ, z);
            MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y); MaxZ = Math.Max(MaxZ, z);
        }
    }

    // The manager this frame's reads and writes go through; set by BeginFrame before the ticks run
    private ChunkManager _chunks = null!;

    // Direct-mapped chunk-lookup cache for one frame. Every simulation cell read goes through
    // TryGetCell; without this each read is a Vector3 hash lookup in the chunk dictionary. A
    // slope search spans at most a handful of chunks, so 16 slots hold every key it can reach,
    // validated by the packed chunk key (always non-negative, so -1 is a safe empty sentinel).
    // The keys are cleared by every BeginFrame: an unload can replace a chunk between
    // frames, and a cached reference must never outlive that. Only the Chunk is cached, never
    // its block storage or state array — SetBlockRaw swaps in a fresh state array on the first
    // non-zero write and a fresh storage on a mode upgrade, so a cached one would miss later writes.
    private const int ChunkCacheSize = 16;
    private const int ChunkCacheMask = ChunkCacheSize - 1;
    private readonly Chunk?[] _chunkCache = new Chunk?[ChunkCacheSize];
    private readonly long[] _chunkCacheKeys = new long[ChunkCacheSize];

    /// <summary>The manager this frame's reads and writes go through.</summary>
    internal ChunkManager Chunks => _chunks;

    /// <summary>Binds the frame's chunk manager and empties the chunk cache; called by the owner before any tick runs.</summary>
    internal void BeginFrame(ChunkManager chunks)
    {
        _chunks = chunks;

        // The chunk cache is valid for one frame only: an unload can replace a chunk between
        // frames, and a reference cached before it must never be handed back
        _chunkCacheKeys.AsSpan().Fill(-1L);
    }

    /// <summary>Marks every chunk this frame's writes touched dirty, once each, plus the light reach of the cells
    /// whose light or shadow they changed (<see cref="ChunkManager.MarkLightDirty"/>), then forgets them.</summary>
    internal void FlushDirty(ChunkManager chunks)
    {
        foreach (var key in _dirtyChunks)
            chunks.MarkDirty(ChunkKey.ToVector3(key));
        _dirtyChunks.Clear();

        foreach (var (key, box) in _relit)
        {
            var origin = ChunkKey.ToVector3(key) * Chunk.Size;
            chunks.MarkLightDirty(origin + new Vector3(box.MinX, box.MinY, box.MinZ),
                origin + new Vector3(box.MaxX, box.MaxY, box.MaxZ));
        }
        _relit.Clear();
    }

    /// <summary>
    /// The loaded chunk owning a cell, through the frame's direct-mapped cache. A miss probes
    /// the chunk dictionary once and stores the reference; because the keys are cleared every
    /// frame, a hit can never hand back a chunk an unload has since replaced. Only the
    /// <see cref="Chunk"/> is cached, never its block storage or state array: <see cref="Chunk.SetBlockRaw"/>
    /// swaps in a fresh state array on the first non-zero write and a fresh storage on a mode
    /// upgrade, so a cached one would miss later writes. The miss path goes through <see cref="ChunkManager.ChunkAt"/>, which keeps
    /// the tests' contract that a chunk without ready block data reads as unloaded.
    /// </summary>
    private bool TryGetChunk(int x, int y, int z, out Chunk? chunk)
    {
        var key = ChunkKey.PackBlock(x, y, z);
        var slot = (int)((key ^ (key >> 32)) & ChunkCacheMask);

        if (_chunkCacheKeys[slot] != key)
        {
            _chunkCacheKeys[slot] = key;
            chunk = _chunks.ChunkAt(x, y, z);
            _chunkCache[slot] = chunk;
        }
        else
        {
            chunk = _chunkCache[slot];
        }

        return chunk != null;
    }

    /// <summary>
    /// Reads a world cell's block id and state through the frame's chunk cache. The contract
    /// matches <see cref="ChunkManager.TryGetCell"/>: false means the chunk is not loaded, and
    /// an unloaded cell must never read as air.
    /// </summary>
    internal bool TryGetCell(int x, int y, int z, out ushort id, out byte state)
    {
        if (!TryGetChunk(x, y, z, out var chunk))
        {
            id = 0;
            state = 0;
            return false;
        }

        var lx = x & Chunk.SizeMask;
        var ly = y & Chunk.SizeMask;
        var lz = z & Chunk.SizeMask;
        id = chunk!.GetLocalBlock(lx, ly, lz);
        state = chunk.GetLocalState(lx, ly, lz);
        return true;
    }

    /// <summary>
    /// Writes a cell's id and state through the frame's chunk cache with no remesh of its own; false
    /// means the chunk is not loaded and nothing was written. With <paramref name="remesh"/> true it
    /// queues the chunks whose mesh the change shows up in for the <see cref="FlushDirty"/> batch:
    /// the cell's own chunk, the chunks across a border it touches, the chunks a heater's reach climbs into
    /// (<see cref="AddHeatedChunks"/>), and when the swap changes light
    /// or shadow (<see cref="ChangesLightOrShadow"/>: lava flowing or hardening, a glowing leaf
    /// decaying, never water) every chunk in its light reach. A leaf decay hydration rewrite passes
    /// false: the mesher never reads <c>LeafState</c>.
    /// </summary>
    internal bool Write(int x, int y, int z, ushort id, byte state, bool remesh)
    {
        if (!TryGetChunk(x, y, z, out var chunk)) return false;

        var lx = x & Chunk.SizeMask;
        var ly = y & Chunk.SizeMask;
        var lz = z & Chunk.SizeMask;
        var previous = chunk!.SetBlockRaw(lx, ly, lz, id, state);
        if (!remesh) return true;

        AddTouchedChunks(x, y, z, _dirtyChunks);
        AddHeatedChunks(x, y, z, previous, id, _dirtyChunks);
        if (!ChangesLightOrShadow(previous, id)) return true;
        ref var box = ref CollectionsMarshal.GetValueRefOrAddDefault(_relit, ChunkKey.PackBlock(x, y, z), out var known);
        if (known) box.Add(lx, ly, lz);
        else box = new CellBox(lx, ly, lz);
        return true;
    }

    /// <summary>Adds to <paramref name="into"/> the chunks over a cell whose water tops a <c>heatsWater</c> block placed
    /// there, or removed from there, starts or stops heating: those its reach climbs into
    /// (<see cref="BlockType.HeatsWaterReachOf"/>); nothing for any other swap.</summary>
    internal static void AddHeatedChunks(int x, int y, int z, ushort previous, ushort id, HashSet<long> into)
    {
        var reach = Math.Max(BlockType.HeatsWaterReachOf(previous), BlockType.HeatsWaterReachOf(id));
        var cx = x >> Chunk.SizeShift;
        var cz = z >> Chunk.SizeShift;
        for (var cy = (y + 1) >> Chunk.SizeShift; cy <= (y + reach) >> Chunk.SizeShift; cy++)
            into.Add(ChunkKey.Pack(cx, cy, cz));
    }

    /// <summary>Adds the chunk owning a cell, plus the face-adjacent chunk on every axis where
    /// the cell sits on a chunk border, to <paramref name="into"/> as packed chunk keys. A cell on a
    /// Y border and an X or Z border one also adds the edge-diagonal chunk across both: a beveled
    /// tree-wood shell's cap reads the vertical neighbor's horizontal neighbors, so an edit there
    /// changes the mesh of a chunk no face-adjacent rule reaches.</summary>
    internal static void AddTouchedChunks(int x, int y, int z, HashSet<long> into)
    {
        var cx = x >> Chunk.SizeShift;
        var cy = y >> Chunk.SizeShift;
        var cz = z >> Chunk.SizeShift;
        into.Add(ChunkKey.Pack(cx, cy, cz));

        var lx = x & Chunk.SizeMask;
        var ly = y & Chunk.SizeMask;
        var lz = z & Chunk.SizeMask;

        var dx = lx == 0 ? -1 : lx == Chunk.SizeMask ? 1 : 0;
        var dy = ly == 0 ? -1 : ly == Chunk.SizeMask ? 1 : 0;
        var dz = lz == 0 ? -1 : lz == Chunk.SizeMask ? 1 : 0;

        if (dx != 0) into.Add(ChunkKey.Pack(cx + dx, cy, cz));
        if (dy != 0) into.Add(ChunkKey.Pack(cx, cy + dy, cz));
        if (dz != 0) into.Add(ChunkKey.Pack(cx, cy, cz + dz));

        if (dy == 0) return;
        if (dx != 0) into.Add(ChunkKey.Pack(cx + dx, cy + dy, cz));
        if (dz != 0) into.Add(ChunkKey.Pack(cx, cy + dy, cz + dz));
    }

    /// <summary>Whether swapping block <paramref name="a"/> for <paramref name="b"/> in a cell can change a mesh
    /// beyond the chunks <see cref="AddTouchedChunks"/> names: the voxel light (emission, color slot, whether light
    /// passes) reaches every chunk in light radius, and the ambient occlusion and face culling around the cell are
    /// recomputed with it. The light flood reads nothing else of a cell, so when this is false every other chunk's
    /// mesh comes out the same and only the touched ones need rebuilding.</summary>
    internal static bool ChangesLightOrShadow(ushort a, ushort b) =>
        BlockType.Emission[a] != BlockType.Emission[b]
        || BlockType.LightSlot[a] != BlockType.LightSlot[b]
        || BlockType.PassesLightById[a] != BlockType.PassesLightById[b]
        || BlockType.CastsAoById[a] != BlockType.CastsAoById[b]
        || BlockType.OccludesById[a] != BlockType.OccludesById[b];
}
