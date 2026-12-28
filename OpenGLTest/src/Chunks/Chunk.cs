using System;
using Silk.NET.OpenGL;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using VoxelEngine.Chunks.Culling;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Interaction;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Chunks;

/// <summary>
/// Represents a 16x16x16 chunk of blocks in the world.
/// </summary>
public class Chunk : IDisposable
{
    public const int Size = 16;
    public const int SizeShift = 4; // log2(Size), for shift/mask coordinate math
    public const int SizeMask = Size - 1;
    public const int BlockCount = Size * Size * Size;

    // Meshing reads a snapshot of this chunk plus a 1-block border from neighbors
    internal const int Padded = Size + 2;
    internal const int PaddedSq = Padded * Padded;
    internal const int PaddedCount = Padded * PaddedSq;

    // Voxel light travels up to LightPropagationRadius blocks through air, so it is
    // computed over a wider volume centered on this chunk: a lamp just across the
    // border must still light this chunk's faces. The 3x3x3 neighbor chunks cover it
    // (LightBorder < Size). A padded-snapshot index (px,py,pz) maps to light index
    // (px+LightBorder-1, py+LightBorder-1, pz+LightBorder-1).
    internal const int LightBorder = LightingConfig.LightPropagationRadius;
    internal const int LightSize = Size + LightBorder * 2;
    internal const int LightSq = LightSize * LightSize;
    internal const int LightCount = LightSize * LightSq;

    // Tile layout lives on TextureAtlas (set once when the atlas is stitched at startup);
    // meshing only reads it, so background mesh threads need no synchronization.

    // The block ids, palette-compressed (ChunkBlocks); index = (x << 8) | (y << 4) | z. One writer
    // (the generation worker before IsBlockDataReady, the main thread after); mesh and light
    // workers read the reference ONCE per use, lock-free. An in-mode write mutates the object in
    // place, the palette entry stored before the index; a mode upgrade publishes a new object with
    // one volatile swap, and a reader still holding the old one misses only that write, the same
    // tolerated race as before (the edit's own remesh wins after).
    private volatile ChunkBlocks _blocks = ChunkBlocks.Air;

    // Per-block state byte in Idx order, lazily allocated: null means "all zero",
    // which is what every non-fluid cell and every generated sea cell reads as (see
    // FluidState). Written on the main thread only; mesh threads copy the field to a local and
    // treat null as zeros, the same tolerated race as _blocks (an edit's own remesh wins after).
    private volatile byte[]? _state;

    // The light the current mesh was baked with, one byte per cell packed sun << 4 | block in
    // Idx order (see ChunkMeshData.Light). Published on the main thread by UpdateMesh, read on
    // the main thread by entity draws (EntityLight), never mutated after publish and swapped
    // by reference, so a reader sees one whole snapshot. Null = no snapshot (not meshed yet,
    // or an all-air/fully-enclosed chunk whose build skipped the light flood).
    private volatile byte[]? _light;

    /// <summary>The block ids (<see cref="ChunkBlocks"/>, <see cref="Idx"/> order), read once per use by the
    /// mesh and light builds. Set only by the worldgen fill's finish (<see cref="ChunkTerrainFill"/>) and by
    /// <see cref="ChunkRestore"/>, before <see cref="IsBlockDataReady"/>; an edit goes through <see cref="SetBlockRaw"/>.</summary>
    internal ChunkBlocks Storage
    {
        get => _blocks;
        set
        {
            _blocks = value;
            foreach (var id in value.IdSpan) NoteSwept(id);
        }
    }

    // Whether this chunk may hold a block the palette sweeps look for (BlockType.SweptById): set by the storage or a
    // write that brings one, cleared by a sweep that found none left (SweptChunks.Prune)
    private volatile bool _swept;

    /// <summary>The swept-chunk index of the map this chunk is registered in (<see cref="ChunkMap"/>), told when the
    /// chunk gains a swept block; null while it is in no map.</summary>
    internal SweptChunks? SweptIndex { get; private set; }

    // The cave cull's window of the map this chunk is registered in, told of every mesh; null while it is in no map
    private MeshedChunkWindow? _meshedIndex;

    /// <summary>The chunk is being registered in <paramref name="map"/>: it reports to the map's indexes from now on, and
    /// joins the sweep index at once when its blocks already hold a swept id. Called before the chunk is published, so
    /// a write on another thread that found the chunk in the table always reports.</summary>
    internal void JoinMap(ChunkMap map)
    {
        SweptIndex = map.Swept;
        if (_swept) SweptIndex.Add(this);
        _meshedIndex = map.Meshed;
        if (IsMeshed) _meshedIndex.Set(this);
    }

    /// <summary>The chunk left its map: it leaves the map's indexes and reports nowhere.</summary>
    internal void LeaveMap()
    {
        SweptIndex?.Remove(this);
        SweptIndex = null;
        if (IsMeshed) _meshedIndex?.Clear(this);
        _meshedIndex = null;
    }

    internal void ClearSwept() => _swept = false;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NoteSwept(ushort id)
    {
        if (_swept || !BlockType.SweptById[id]) return;
        _swept = true;
        SweptIndex?.Add(this);
    }

    /// <summary>One plain read or write of the volatile state array (null = all zero), for the worldgen
    /// fill's round trip around the tree stamps and the mesh build's once-per-chunk read.</summary>
    internal byte[]? StateArray { get => _state; set => _state = value; }

    // Counts non-air cells, water included: its only consumer is the all-air mesh fast path,
    // and a chunk holding nothing but sea water still has a surface to draw.
    private int _solidCount;

    /// <summary>
    /// The non-air cell count (see <c>_solidCount</c>): recounted by the worldgen fill, read by
    /// the mesh build's all-air fast path and by ChunkManager, and pinned by a test against a
    /// scalar oracle walking <see cref="GetLocalBlock"/>.
    /// </summary>
    internal int SolidCount { get => _solidCount; set => _solidCount = value; }

    private volatile bool _mayHaveSkyCover;

    /// <summary>
    /// Legacy tower-brick marker (<see cref="BlockType.CoversSkyById"/>), retained for content
    /// diagnostics and restore checks. It no longer gates the light flood: every opaque cell
    /// in the light volume is scanned regardless of this sticky flag.
    /// </summary>
    internal bool MayHaveSkyCover { get => _mayHaveSkyCover; set => _mayHaveSkyCover = value; }

    private int _litWithMissingNeighbor;

    /// <summary>
    /// True when this chunk's last mesh build lit it while an edge or corner chunk of its
    /// 3x3x3 neighborhood was absent and read as air (a roof slab there let the sky in), so
    /// <see cref="ChunkManager"/> re-dirties it when such a neighbor arrives. The build sets it
    /// before resolving the neighborhood and settles it afterwards (<see cref="Interlocked"/>,
    /// full fence), so an arrival racing the resolve either is seen by it or sees the flag.
    /// </summary>
    internal bool LitWithMissingNeighbor
    {
        get => Volatile.Read(ref _litWithMissingNeighbor) != 0;
        set => Interlocked.Exchange(ref _litWithMissingNeighbor, value ? 1 : 0);
    }

    /// <summary>When the last scheduled mesh build started, on <see cref="RemeshPacer"/>'s clock. Main thread only.</summary>
    internal long MeshStartedAt { get; set; }

    /// <summary>Whether the next mesh build grows the crystals and ore rocks (<see cref="Meshing.ClusterReach"/>). The
    /// scheduler sets it before it hands the chunk to a build, which reads it once.</summary>
    internal bool GrowsClusters { get; set; } = true;

    /// <summary>Seconds since the chunk first had something to draw, up to the end of its fade-in at
    /// <see cref="MAX_LIFETIME"/>; <see cref="ChunkRenderLists.AdvanceFades"/> moves it.</summary>
    public double lifetime = 0.0f;

    /// <summary>Whether the chunk is in the list <see cref="ChunkRenderLists.AdvanceFades"/> walks.</summary>
    internal bool IsFading { get; set; }

    public const float MAX_LIFETIME = 0.5f;

    public Vector3 Position { get; }

    /// <summary>World-space corners of this chunk's cell, computed once (PERF_TODO R11).
    /// <see cref="Position"/> is get-only and set only in the constructor, so these never
    /// need invalidating. Four render passes frustum-test these every frame.</summary>
    public Vector3 WorldMin { get; }

    /// <inheritdoc cref="WorldMin"/>
    public Vector3 WorldMax { get; }

    /// <summary>
    /// Where this chunk's opaque geometry lives in the render manager's opaque
    /// <see cref="ChunkGeometryPool"/>, or <c>null</c> when there is nothing to draw.
    /// The chunk passes turn these into <c>glMultiDrawElementsIndirect</c> commands.
    /// </summary>
    public GeometrySlice? OpaqueSlice { get; private set; }

    /// <summary>Which of <see cref="OpaqueSlice"/>'s indices each chunk pass draws: the camera and the mirror from its
    /// first up to the depth-only shadow caster quads, the shadow cascades from its caster range on, either with or
    /// without the leaf fringe fins (<see cref="ChunkMeshData.CasterIndexStart"/>, <see cref="ChunkMeshData.FinIndexStart"/>).</summary>
    public ChunkIndexRanges IndexRanges { get; private set; }

    /// <summary>Where the opaque slice's camera geometry lies, for the occlusion cull. Main thread only.</summary>
    internal ChunkOccupancy Occupancy { get; private set; }

    /// <summary>
    /// Where this chunk's fluid and glass geometry lives in the render manager's translucent
    /// <see cref="ChunkGeometryPool"/>, or <c>null</c> when there is nothing to draw. Fluid
    /// surfaces live apart from the opaque geometry so the terrain passes can draw them blended,
    /// after everything opaque (see TerrainPasses.RenderWorldTranslucent).
    /// </summary>
    public GeometrySlice? TranslucentSlice { get; private set; }

    // The pools the two slices came from, so Dispose can hand the space back without an
    // unload having to thread a pool reference in.
    private ChunkGeometryPool? _opaquePool;
    private ChunkGeometryPool? _translucentPool;

    /// <summary>
    /// Whether block data has been fully generated and is ready for meshing.
    /// </summary>
    public volatile bool IsBlockDataReady;

    /// <summary>
    /// Whether this chunk has an uploaded, non-empty mesh worth drawing.
    /// </summary>
    public bool HasMesh => OpaqueSlice != null;

    /// <summary>
    /// Whether this chunk has an uploaded fluid mesh for the blended pass. An ocean chunk
    /// holding nothing but water has one of these and no opaque mesh at all.
    /// </summary>
    public bool HasTranslucentMesh => TranslucentSlice != null;

    /// <summary>
    /// Whether this chunk's translucent mesh actually holds fluid. Glass shares that mesh, so
    /// <see cref="HasTranslucentMesh"/> cannot answer this, and the water-only work — the
    /// planar reflection and the scene color/depth copies — keys on this instead.
    /// </summary>
    public bool HasWaterMesh { get; private set; }

    /// <summary>Whether that fluid includes water, the one fluid that samples the planar reflection
    /// (<see cref="ChunkMeshData.HasMirror"/>); an oil or lava pool alone never renders the mirror.</summary>
    public bool HasMirrorMesh { get; private set; }

    /// <summary>
    /// Whether a mesh has been applied at least once, even an empty one (all air, or solid with
    /// no exposed face). Main-thread only. The LOD uses it to tell "chunk is drawn" apart from
    /// "chunk has nothing to draw", which <see cref="HasMesh"/> cannot.
    /// </summary>
    public bool IsMeshed { get; private set; }

    /// <summary>Which of this chunk's faces see each other through its open cells, from its last mesh
    /// (<see cref="ChunkVisibility"/>); every pair before the first. Main thread only.</summary>
    public ulong Visibility { get; private set; } = ChunkVisibility.All;

    /// <summary>Whether any of this chunk's cells held sky light at its last mesh, or null when that build ran no light
    /// flood (<see cref="ChunkMeshData.HasSkyLight"/>). Read by the cave cull. Main thread only.</summary>
    public bool? HasSkyLight { get; private set; }

    private int _edits;

    /// <summary>How many cell writes this chunk has taken. A write done on the main thread is in the chunk's picture once
    /// <see cref="ShownEdits"/> reaches the count right after it.</summary>
    internal int Edits => Volatile.Read(ref _edits);

    /// <summary>The <see cref="Edits"/> the applied mesh was built from. Main thread only.</summary>
    internal int ShownEdits { get; private set; }

    private long _meshRevision;

    /// <summary>Generation advanced by synchronous remesh requests to invalidate older worker output.</summary>
    internal long MeshRevision => Volatile.Read(ref _meshRevision);

    /// <summary>Invalidates older worker results when a synchronous remesh is requested.</summary>
    internal void AdvanceMeshRevision() => Interlocked.Increment(ref _meshRevision);

    /// <summary>
    /// This chunk's index in <see cref="ChunkManager.Renderable"/>, or -1 while it is not in
    /// that list (no mesh at all, or unloaded). Maintained by <see cref="ChunkManager"/> on
    /// the main thread only.
    /// </summary>
    public int RenderIndex = -1;

    /// <summary>
    /// This chunk's index in <see cref="ChunkManager.TranslucentRenderable"/>, or -1 while
    /// it is not in that list (no translucent mesh, or unloaded). Same contract as
    /// <see cref="RenderIndex"/>.
    /// </summary>
    public int TranslucentRenderIndex = -1;

    /// <summary>
    /// This chunk's index in <see cref="ChunkManager.ChestChunks"/>, or -1 while it is not in that list (no chest
    /// cell in its last mesh, or unloaded). Same contract as <see cref="RenderIndex"/>.
    /// </summary>
    public int ChestRenderIndex = -1;

    /// <summary>
    /// This chunk's index in <see cref="ChunkManager.PartChunks"/>, or -1 while it is not in that list (no cell with
    /// moving parts in its last mesh, or unloaded). Same contract as <see cref="RenderIndex"/>.
    /// </summary>
    public int PartRenderIndex = -1;

    /// <summary>
    /// This chunk's index in <see cref="ChunkManager.EmitterChunks"/>, or -1 while it is not in that list. Same contract
    /// as <see cref="RenderIndex"/>.
    /// </summary>
    public int EmitterRenderIndex = -1;

    /// <summary>
    /// The lowest terrain-surface height (<see cref="ColumnData.MinHeight"/>: ravines already
    /// cut in, caves not — carvers only remove blocks) anywhere in this chunk's 16x16 column.
    /// Nothing in a chunk whose top is below this can be lit by the sun, which is what the
    /// shadow pass uses it for. Recorded while the block data is generated, where the column
    /// data is already in hand, so no per-frame cache lookup is needed;
    /// <c>int.MinValue</c> on a chunk built without block data (never rendered).
    /// </summary>
    public int SurfaceMinY { get; internal set; } = int.MinValue;

    /// <summary>
    /// The fluid cells inside this chunk that could already move when it loads (local block
    /// indices as <see cref="Idx"/> produces them), or <c>null</c> when there are none.
    /// Generated sea water is static source blocks, so a cave carved into the sea floor leaves
    /// water standing against worldgen air that nothing would ever schedule; this is the list
    /// <see cref="FluidManager.WakeLoadedChunks"/> uses to make it pour in the moment the chunk
    /// loads. Generated water keeps the carved rule: open air above the terrain is not a cavity
    /// (see <see cref="FluidWakeRules.IsWakeTarget"/>), so a ravine, beach or hillside never wakes
    /// the sea. A restored chunk can hold fluid the player poured, so a non-source (mid-flow)
    /// cell always counts, and so does a source above both its column's terrain top and water
    /// level (only ever poured) wherever it has a replaceable neighbor. Written once by the
    /// generation worker before <see cref="IsBlockDataReady"/> goes true and read once on the
    /// main thread afterwards, so it needs no locking.
    /// </summary>
    internal ushort[]? FluidFrontier { get; set; }

    /// <summary>
    /// Whether a block edit has changed this chunk since it was generated, restored or last
    /// snapshotted (<see cref="TakeSnapshot"/>). Set by the three raw writers every edit goes
    /// through — <see cref="SetBlockRaw"/> (which <see cref="PlaceBlockAt"/>,
    /// <see cref="SetStateAt"/> and the fluid tick use), <see cref="RemoveBlockAt"/> and
    /// <see cref="ClearBlockAt"/> — and never by generation, so an untouched chunk is never
    /// written to disk and simply regenerates. Main thread only, like the edits.
    /// </summary>
    public bool ModifiedSinceSave { get; private set; }

    /// <summary>
    /// Whether this chunk's blocks came from a snapshot (<see cref="RestoreFrom(ChunkSnapshot)"/>) — a save, or
    /// a world source that supplies chunks itself (<see cref="IWorldSource.Supplies"/>) — instead
    /// of worldgen. A restored chunk can hold fluid anywhere (poured water, or an imported map's),
    /// which is what makes the fluid wake scan its borders whatever height it sits at, and its
    /// <see cref="RestoredPlayerPlaced"/> may be null. Restoring never sets
    /// <see cref="ModifiedSinceSave"/>; only the raw writers do.
    /// </summary>
    public bool IsRestored { get; internal set; }

    /// <summary>
    /// The player-placed cells (chunk-local <see cref="Idx"/> indices) a restored chunk brought
    /// back that the chunk manager has not yet adopted into its own player-placed set, or null.
    /// Set by <see cref="RestoreFrom(ChunkSnapshot)"/> on the generation worker, cleared on the main thread
    /// once adopted.
    /// </summary>
    internal ushort[]? RestoredPlayerPlaced { get; set; }

    /// <summary>Lamp level bits of a <c>blockLight</c> byte (see <see cref="ChunkLighting.ComputeLight"/>).</summary>
    internal const int BlockLevelMask = 15;

    /// <summary>Flat index of a chunk-local block; shared with the WorldGen carvers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Idx(int x, int y, int z) => (x << (2 * SizeShift)) | (y << SizeShift) | z;

    /// <summary>The inverse of <see cref="Idx"/>: the cell-local position a local block index names.</summary>
    internal static Vector3 LocalOfIdx(int idx) =>
        new(idx >> (2 * SizeShift), (idx >> SizeShift) & (Size - 1), idx & (Size - 1));

    /// <summary>
    /// Whether a fluid cell is a hot fluid open to the air above it — an ember and smoke spawn
    /// point. "Hot" is keyed off the block's <c>light.emission</c>, never its name, so any
    /// glowing fluid qualifies; the cell above must be neither fluid, solid nor occluding.
    /// </summary>
    internal static bool IsHotFluidVent(ushort id, ushort above) =>
        BlockType.IsFluid(id) && BlockType.Emission[id] > 0
        && !BlockType.IsFluid(above) && !BlockType.IsSolid(above) && !BlockType.Occludes(above);

    // gl is retained for signature stability only: every call site (and the headless tests)
    // still constructs a chunk with the context, but a chunk owns no GL object any more —
    // its geometry lives in the render manager's ChunkGeometryPools.
    public Chunk(GL gl, Vector3 position, bool generateBlockData = true)
    {
        _ = gl;
        Position = position;
        WorldMin = position * Size;
        WorldMax = WorldMin + new Vector3(Size);

        if (generateBlockData)
        {
            GenerateBlockData();
        }
    }

    /// <summary>
    /// Fills this fresh chunk's blocks from worldgen (<see cref="ChunkTerrainFill.GenerateBlockData"/>).
    /// Runs on a generation worker thread.
    /// </summary>
    public void GenerateBlockData() => ChunkTerrainFill.GenerateBlockData(this);

    public int LowerBoundY => (int)Position.Y * Size;
    public int UpperBoundY => (int)Position.Y * Size + Size;

    /// <summary>
    /// Reads a block using chunk-local coordinates. Coordinates must be in [0, Size).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort GetLocalBlock(int x, int y, int z) => _blocks.Get(Idx(x, y, z));

    /// <summary>
    /// Reads a cell's state byte using chunk-local coordinates; 0 when no state array exists
    /// yet. Coordinates must be in [0, Size). See <see cref="FluidState"/> for the encoding.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte GetLocalState(int x, int y, int z) => _state?[Idx(x, y, z)] ?? 0;

    /// <summary>Hands the light snapshot of the mesh just applied to entity queries (main thread).</summary>
    internal void PublishLight(byte[]? packed) => _light = packed;

    /// <summary>An array holding <paramref name="packed"/> (the layout of <see cref="ChunkMeshData.Light"/>) to publish: the
    /// published one when nothing changed, as in a third of the rebuilds while streaming, one shared by every chunk no light
    /// reaches, or a fresh copy. Any thread; a published array is never written again.</summary>
    internal byte[] LightArrayOf(ReadOnlySpan<byte> packed)
    {
        if (_light is { } light && packed.SequenceEqual(light)) return light;
        return packed.SequenceEqual(Dark) ? Dark : packed.ToArray();
    }

    private static readonly byte[] Dark = new byte[BlockCount];

    /// <summary>
    /// Sun and block light (0..15) of a chunk-local cell from the snapshot the current mesh
    /// was baked with. False, with both levels 0, when no snapshot has been published.
    /// </summary>
    public bool TryGetLocalLight(int x, int y, int z, out byte sun, out byte block) =>
        TryGetLocalLight(x, y, z, out sun, out block, out _);

    /// <summary>
    /// <see cref="TryGetLocalLight(int, int, int, out byte, out byte)"/> plus the block light's
    /// color slot (<see cref="BlockLightPalette"/>). Only a chunk that had a tinted seed publishes
    /// the slot half (the snapshot is then twice as long), so every other chunk answers slot 0.
    /// </summary>
    public bool TryGetLocalLight(int x, int y, int z, out byte sun, out byte block, out byte slot)
    {
        // One read of the reference, so both halves come from the same published snapshot
        var light = _light;
        if (light == null)
        {
            sun = 0;
            block = 0;
            slot = 0;
            return false;
        }
        var i = Idx(x, y, z);
        var packed = light[i];
        sun = (byte)(packed >> 4);
        block = (byte)(packed & 0xF);
        slot = light.Length > BlockCount ? light[BlockCount + i] : (byte)0;
        return true;
    }

    /// <summary>
    /// Writes a block and its state with no remeshing, no player-placed bookkeeping and no
    /// scheduling, returning the previous id. The fluid simulation edits hundreds of cells per
    /// tick and batches the remeshes itself (<see cref="ChunkManager.MarkDirty"/>), so the
    /// per-edit work of <see cref="PlaceBlockAt"/> would hitch. Main thread only, like every
    /// other block edit. Allocates the state array on the first non-zero state. It is raw and does
    /// not honor <see cref="BlockType.IsUnbreakable"/>; semantic callers guard themselves.
    /// </summary>
    public ushort SetBlockRaw(int x, int y, int z, ushort id, byte state)
    {
        var i = Idx(x, y, z);
        var previous = WriteId(i, id);

        // _solidCount tracks non-air cells, so only an air <-> non-air transition moves it
        if (previous == 0 && id != 0) _solidCount++;
        else if (previous != 0 && id == 0) _solidCount--;

        if (BlockType.CoversSkyById[id]) _mayHaveSkyCover = true;

        if (state != 0)
        {
            var states = _state;
            if (states == null)
            {
                states = new byte[BlockCount];
                _state = states;
            }
            states[i] = state;
        }
        else if (_state != null)
        {
            _state[i] = 0;
        }

        MarkModified();
        WriteHook?.Report((int)Position.X * Size + x, (int)Position.Y * Size + y, (int)Position.Z * Size + z, id, state);
        return previous;
    }

    /// <summary>
    /// The owning world's <see cref="CellWriteHook"/>, which a server observes to hear every raw cell write (an
    /// edit or a simulation step) in world coordinates, so it can broadcast the change to clients. Set by the
    /// <see cref="ChunkManager"/> that makes the chunk; null on a loose chunk. Worldgen never fires it, because it
    /// fills a dense work array and hands the chunk its storage.
    /// </summary>
    public CellWriteHook? WriteHook { get; set; }

    /// <summary>Flags the chunk as holding unsaved edits (see <see cref="ModifiedSinceSave"/>).
    /// The test keeps the hot fluid-tick path from rewriting a field it already set.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void MarkModified()
    {
        // After the cell write, so a build that reads this count also reads the cell
        Volatile.Write(ref _edits, _edits + 1);
        if (!ModifiedSinceSave) ModifiedSinceSave = true;
        if (!_lodStale && WriteHook?.LodStale is { } stale)
        {
            _lodStale = true;
            stale(this);
        }
    }

    // Set by the first write after the far LOD last read this chunk, so a burst of writes reports it once
    private bool _lodStale;

    /// <summary>The far LOD is about to read this chunk's cells: the next write reports it stale again
    /// (<see cref="CellWriteHook.LodStale"/>). Called from the far-LOD scanner thread.</summary>
    internal void TakeLodStale() => _lodStale = false;

    /// <summary>Writes one id, returns the one it replaced and publishes an upgraded storage (see <c>_blocks</c>).</summary>
    private ushort WriteId(int i, ushort id)
    {
        var blocks = _blocks;
        var next = blocks.Set(i, id, out var previous);
        if (!ReferenceEquals(next, blocks)) _blocks = next;
        NoteSwept(id);
        return previous;
    }

    /// <summary>
    /// Copies this chunk's blocks and state into a <see cref="ChunkSnapshot"/> for the save
    /// writer and clears <see cref="ModifiedSinceSave"/>. Copies only (a storage clone, no name
    /// palette, no Deflate): the encoding happens on the writer thread. Main thread only, since that is the only
    /// thread that edits blocks, so the copy is consistent. A fight's slab is left out (<see cref="FightSealFilter"/>).
    /// </summary>
    /// <param name="playerPlaced">The chunk's player-placed cells as local <see cref="Idx"/>
    /// indices (the chunk manager owns that set), or null.</param>
    internal ChunkSnapshot TakeSnapshot(ushort[]? playerPlaced)
    {
        var state = (byte[]?)_state?.Clone();
        var snapshot = new ChunkSnapshot(FightSealFilter.Without(_blocks.Clone(), state), state,
            playerPlaced is { Length: > 0 } ? (ushort[])playerPlaced.Clone() : null);
        ModifiedSinceSave = false;
        return snapshot;
    }

    /// <summary>
    /// A snapshot of this chunk's blocks and state for the network, without
    /// <see cref="TakeSnapshot"/>'s save-dirty side effect: a server hands chunks to clients
    /// without pretending it just saved them. Main thread, like every read of the arrays.
    /// </summary>
    /// <param name="playerPlaced">The player-placed cells a client is told of, as local <see cref="Idx"/> indices
    /// (<see cref="ChunkManager.TryCaptureChunk"/> picks them), or null.</param>
    public ChunkSnapshot CaptureForNetwork(ushort[]? playerPlaced = null) =>
        new(_blocks.Clone(), (byte[]?)_state?.Clone(), playerPlaced is { Length: > 0 } ? playerPlaced : null);

    /// <inheritdoc cref="ChunkRestore.RestoreFrom(Chunk, ChunkSnapshot)"/>
    internal void RestoreFrom(ChunkSnapshot snapshot) => ChunkRestore.RestoreFrom(this, snapshot);

    /// <inheritdoc cref="ChunkRestore.RestoreFrom(Chunk, ChunkSnapshot, bool)"/>
    internal void RestoreFrom(ChunkSnapshot snapshot, bool streamedColumns) => ChunkRestore.RestoreFrom(this, snapshot, streamedColumns);

    /// <inheritdoc cref="ChunkRestore.RestoreFrom(Chunk, ChunkSnapshot, ColumnData)"/>
    internal void RestoreFrom(ChunkSnapshot snapshot, ColumnData column) => ChunkRestore.RestoreFrom(this, snapshot, column);

    /// <summary>Clears a block. Returns false if the cell is outside this chunk, already air or
    /// holds an unbreakable block (<see cref="BlockType.IsUnbreakable"/>).</summary>
    public bool RemoveBlockAt(Vector3 worldPos, ChunkManager chunkManager)
    {
        if (!TryLocal(worldPos, out var localX, out var localY, out var localZ)) return false;
        var i = Idx(localX, localY, localZ);
        var existing = _blocks.Get(i);
        if (existing == 0
            || chunkManager.IsUnbreakableAt(existing, (int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z)) return false;
        var left = ClearCell(i);

        chunkManager.UnmarkPlayerPlaced((int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z);
        // Chop damage belongs to the wood that was here (a no-op unless the cell was chopped)
        chunkManager.ChopDamage.Clear((int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z);
        chunkManager.Wear.Clear((int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z);
        chunkManager.ImmediateRemeshWithBorders(Position, worldPos);
        chunkManager.MarkEditDirty(worldPos, existing, BlockType.Air, Position);
        WriteHook?.Report((int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z, left.Id, left.State);
        return true;
    }

    /// <summary>
    /// Fills a block. Returns false if the cell is outside this chunk or already occupied, so
    /// callers can avoid spending an item on a placement that never happened.
    /// <paramref name="state"/> rides along into the state byte (a freshly grounded rock pile
    /// starts at 1); 0 clears it, which is what every ordinary placement wants.
    /// </summary>
    public bool PlaceBlockAt(Vector3 worldPos, ushort blockId, ChunkManager chunkManager, byte state = 0)
    {
        if (!TryLocal(worldPos, out var localX, out var localY, out var localZ)) return false;
        // Water is displaced by a placement instead of blocking it, and a stack a placement may
        // take over (layered snow) is overwritten too; anything else occupies the cell and the
        // placement fails, so the caller keeps its item
        var existing = _blocks.Get(Idx(localX, localY, localZ));
        if (!Placement.CanOccupy(existing, GetLocalState(localX, localY, localZ), blockId)) return false;

        // One write does id, count and state together: SetBlockRaw moves _solidCount only
        // on air <-> non-air transitions, so displacing water keeps the count.
        SetBlockRaw(localX, localY, localZ, blockId, state);

        chunkManager.MarkPlayerPlaced((int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z);
        chunkManager.ImmediateRemeshWithBorders(Position, worldPos);
        chunkManager.MarkEditDirty(worldPos, existing, blockId, Position);
        return true;
    }

    /// <summary>
    /// Rewrites one cell's state byte with no id change — a rock pile growing by one — and
    /// remeshes like a placement so the new stone shows at once. The cell counts as player-placed from
    /// then on, except a site-locked block's: working one (a pulled stone) must not free it of its lock.
    /// Returns false outside this chunk or on air.
    /// </summary>
    public bool SetStateAt(Vector3 worldPos, byte state, ChunkManager chunkManager)
    {
        if (!TryLocal(worldPos, out var localX, out var localY, out var localZ)) return false;
        var id = _blocks.Get(Idx(localX, localY, localZ));
        if (id == 0) return false;
        SetBlockRaw(localX, localY, localZ, id, state);

        if (!BlockType.IsSiteLocked(id))
            chunkManager.MarkPlayerPlaced((int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z);
        chunkManager.ImmediateRemeshWithBorders(Position, worldPos);
        chunkManager.MarkEditDirty(worldPos, id, id, Position);
        return true;
    }

    /// <summary>
    /// Clears a block without remeshing and returns the removed id (0 if the cell was outside
    /// this chunk, already air or unbreakable, which is left standing). The caller must remesh
    /// every touched chunk afterwards — explosions clear hundreds of blocks, where per-block
    /// remeshing would hitch. Main thread only, like the other block edits.
    /// </summary>
    public ushort ClearBlockAt(Vector3 worldPos)
    {
        if (!TryLocal(worldPos, out var localX, out var localY, out var localZ)) return 0;
        var i = Idx(localX, localY, localZ);
        var removed = _blocks.Get(i);
        if (removed == 0 || BlockType.IsUnbreakable(removed)) return 0;
        var left = ClearCell(i);
        WriteHook?.Report((int)worldPos.X, (int)worldPos.Y, (int)worldPos.Z, left.Id, left.State);
        return removed;
    }

    /// <summary>
    /// Overwrites a breakable block with <paramref name="id"/> (state zero) without remeshing and returns the replaced id
    /// (0 if the cell was outside this chunk, air or unbreakable, which is left standing). Like
    /// <see cref="ClearBlockAt"/>, the caller must remesh every touched chunk and run the edit-path hooks. Main thread only.
    /// </summary>
    public ushort ReplaceBlockAt(Vector3 worldPos, ushort id)
    {
        if (!TryLocal(worldPos, out var x, out var y, out var z)) return 0;
        var existing = _blocks.Get(Idx(x, y, z));
        if (existing == 0 || BlockType.IsUnbreakable(existing)) return 0;
        SetBlockRaw(x, y, z, id, 0);
        return existing;
    }

    /// <summary>
    /// The one sanctioned write over an unbreakable block (the battle tower's collapse, BT-8):
    /// writes <paramref name="id"/> and <paramref name="state"/> into the cell whatever holds it
    /// and returns the previous id (0 outside this chunk). Like <see cref="ClearBlockAt"/> it
    /// neither remeshes nor runs any hook, so its caller must remesh every touched chunk and call
    /// every edit-path hook itself (the fluid and leaf-decay schedules, the falling-block topple
    /// above, the far-LOD and canopy hooks, <c>UnmarkPlayerPlaced</c>; see the edit-path
    /// checklist). Main thread only.
    /// </summary>
    public ushort CollapseWriteAt(Vector3 worldPos, ushort id, byte state) =>
        TryLocal(worldPos, out var x, out var y, out var z) ? SetBlockRaw(x, y, z, id, state) : (ushort)0;

    // RemoveBlockAt's and ClearBlockAt's write once their guards passed (a breakable non-air cell).
    // A submerged plant leaves a source of its fluid behind instead of air (BlockType.SubmergedInId), a flooded
    // block its fluid at the level it stands at (FloodedBlocks); what is left in the cell is returned for the write hook.
    private (ushort Id, byte State) ClearCell(int i)
    {
        var id = _blocks.Get(i);
        var left = BlockType.SubmergedInById[id];
        byte level = 0;
        if (FloodedBlocks.IsFlooded(id))
        {
            level = _state?[i] ?? 0;
            FloodedBlocks.See(ref id, ref level);
        }
        WriteId(i, left);
        if (left == 0) _solidCount--;
        if (_state != null) _state[i] = level;
        MarkModified();
        return (left, level);
    }

    /// <summary>
    /// Schedules this chunk and everything in light radius for remeshing, so a batch edit
    /// that already cleared the blocks (see <see cref="ClearBlockAt"/>) becomes visible
    /// with correct light. Fully async through the dirty queue: a blast or a felling touches
    /// several chunks and building them all synchronously hitched the frame, while the dirty
    /// budget sorts closest-first and edited chunks sit at the camera, so they still rebuild
    /// within a frame or two. Single-block edits (<see cref="RemoveBlockAt"/>,
    /// <see cref="PlaceBlockAt"/>) stay synchronous: one build is cheap and instant.
    /// </summary>
    public void RemeshAfterBatchEdit(ChunkManager chunkManager)
    {
        var min = Position * Size;
        chunkManager.MarkLightDirty(min, min + new Vector3(Size - 1));
    }

    // The chunk-local cell of a world position; false when it lies outside this chunk.
    private bool TryLocal(Vector3 worldPos, out int x, out int y, out int z)
    {
        x = (int)(worldPos.X - Position.X * Size);
        y = (int)(worldPos.Y - Position.Y * Size);
        z = (int)(worldPos.Z - Position.Z * Size);
        return x >= 0 && y >= 0 && z >= 0 && x < Size && y < Size && z < Size;
    }

    /// <summary>
    /// Builds this chunk's mesh, or returns null when a face neighbor, or one of the nine chunk
    /// columns' terrain (<see cref="ChunkManager.ColumnSource"/>, a streamed column that has not
    /// arrived), is missing.
    /// The whole 3x3x3 neighborhood is resolved once, up front: the caller checked for face
    /// neighbors before scheduling, but this runs on a pool thread behind the mesh runner cap (ChunkMeshScheduler) and can
    /// start seconds later, by which time an unload may have taken one away. Meshing against
    /// that hole reads solid ground as air and bakes bogus side faces, sunk fluid corners and
    /// sunlight leaks along the border, which then stay until something re-dirties the chunk —
    /// so the build is abandoned instead and the caller puts the chunk back on the dirty list.
    /// </summary>
    public ChunkMeshData? GenerateMeshData(ChunkManager chunkManager) => GenerateMeshData(chunkManager, greedy: true);

    /// <summary>
    /// <see cref="GenerateMeshData(ChunkManager)"/> with the binary greedy pass switchable: the
    /// differential test meshes the same chunk both ways and compares. A parameter rather than
    /// a static flag because test classes run in parallel and pool threads read it. The biome tint
    /// field is the chunk's own, from the stored corner climate of its lattice columns
    /// (<see cref="BiomeTint.FieldsFromNeighborhood"/>).
    /// </summary>
    internal ChunkMeshData? GenerateMeshData(ChunkManager chunkManager, bool greedy) =>
        GenerateMeshData(chunkManager, greedy, shadowCasters: false);

    /// <summary>
    /// <see cref="GenerateMeshData(ChunkManager, bool)"/>, optionally with the depth-only shadow caster quads
    /// appended (<see cref="ShadowCasterMesh"/>, <see cref="ChunkMeshData.CasterIndexStart"/>): the mesh scheduler's
    /// build, which <see cref="UpdateMesh"/> uploads. The other builds (tests, the felled-tree cell batches) keep
    /// the plain visible mesh.
    /// </summary>
    internal ChunkMeshData? GenerateMeshData(ChunkManager chunkManager, bool greedy, bool shadowCasters)
    {
        using var _ = TraceRecorder.Zone("meshBuild");
        // Before the cells are read: a write landing in between is then rebuilt for, never taken as shown
        var edits = Edits;
        var mesh = ChunkMeshBuilder.GenerateMeshData(this, chunkManager, greedy, shadowCasters);
        if (mesh != null) mesh.Edits = edits;
        return mesh;
    }

    /// <summary>
    /// Local <see cref="Idx"/> indices of the exposed hot-fluid cells of the last applied mesh
    /// (ember/smoke spawn points), or null when there are none. Main thread only.
    /// </summary>
    public ushort[]? HotFluidVents { get; private set; }

    /// <summary>Local <see cref="Idx"/> indices of the chunk's hot-spring water tops (their vents
    /// steam), or null when there are none. A headless server never sets it, since it draws no
    /// steam.</summary>
    public ushort[]? SpringVents { get; private set; }

    /// <summary>Local <see cref="Idx"/> indices of the cells mist hangs at on a fraying fall
    /// (<see cref="Meshing.ChunkMeshData.SprayVents"/>), or null when there are none.</summary>
    public ushort[]? SprayVents { get; private set; }

    /// <summary>The feet of the falls and streams that come down onto flat water (<see cref="Meshing.FoamFeet"/>), or null
    /// when there are none. A headless server never sets it, since it draws no foam.</summary>
    public ushort[]? FoamFeet { get; private set; }

    /// <summary>
    /// Chunk-local points of the flames of the last applied mesh (torch heads, see
    /// <see cref="BlockType.FlamePoints"/>), or null when there are none. Main thread only. A headless
    /// server drops them (<see cref="MarkMeshedHeadless"/>), since it never draws a flame.
    /// </summary>
    public Vector3[]? FlamePoints { get; private set; }

    /// <summary>A sample of the crystal faces of the last applied mesh (<see cref="Meshing.ChunkMeshData.SpikeFaces"/>),
    /// or null when there are none. Main thread only. A headless server never sets it, since it draws no sparkle.</summary>
    public uint[]? SpikeFaces { get; private set; }

    /// <summary>
    /// Local <see cref="Idx"/> indices of the chest cells of the last applied mesh, or null when there are none.
    /// The chunk mesh holds no chest geometry; the chest pass draws each from the shared chest model. Main thread
    /// only. A headless server never sets it, since it draws nothing.
    /// </summary>
    public ushort[]? ChestCells { get; private set; }

    /// <summary>
    /// Local <see cref="Idx"/> indices of the cells of the last applied mesh whose model has moving parts, or null
    /// when there are none. The chunk mesh holds their standing elements only; the part pass draws the parts. Main
    /// thread only. A headless server never sets it, since it draws nothing.
    /// </summary>
    public ushort[]? PartCells { get; private set; }

    /// <summary>
    /// Uploads a finished mesh into the shared chunk geometry pools, releasing whatever this
    /// chunk held before. The upload is a synchronous <c>glBufferSubData</c>, so the caller may
    /// recycle <paramref name="meshData"/>'s lists the moment this returns. An empty list never
    /// touches a pool at all, which is what lets the headless tests pass <c>null</c> for both.
    /// Main thread only, like every other GL call.
    /// </summary>
    public void UpdateMesh(ChunkMeshData meshData, ChunkGeometryPool? opaquePool,
        ChunkGeometryPool? translucentPool)
    {
        IsMeshed = true;
        ShownEdits = meshData.Edits;
        Visibility = meshData.Visibility;
        HasSkyLight = meshData.HasSkyLight;
        PublishLight(meshData.Light);
        ReleaseSlices();
        _meshDropped = false;

        if (meshData.Vertices.Count > 0)
        {
            _opaquePool = opaquePool
                ?? throw new InvalidOperationException("non-empty chunk mesh without a geometry pool");
            OpaqueSlice = _opaquePool.Upload(CollectionsMarshal.AsSpan(meshData.Vertices));
            IndexRanges = ChunkIndexRanges.Of(meshData);
            Occupancy = meshData.Occupancy;
        }

        if (meshData.TranslucentVertices.Count > 0)
        {
            _translucentPool = translucentPool
                ?? throw new InvalidOperationException("non-empty chunk mesh without a geometry pool");
            TranslucentSlice = _translucentPool.Upload(CollectionsMarshal.AsSpan(meshData.TranslucentVertices));
        }

        HasWaterMesh = meshData.HasWater && meshData.TranslucentVertices.Count > 0;
        HasMirrorMesh = HasWaterMesh && meshData.HasMirror;
        HotFluidVents = meshData.HotFluidVents;
        SpringVents = meshData.SpringVents;
        SprayVents = meshData.SprayVents;
        FoamFeet = meshData.FoamFeet;
        FlamePoints = meshData.FlamePoints;
        SpikeFaces = meshData.SpikeFaces;
        ChestCells = meshData.ChestCells;
        PartCells = meshData.PartCells;
        _meshedIndex?.Set(this);
    }

    /// <summary>Whether the chunk draws all of itself: meshed, and done fading in if it has anything to draw (an empty
    /// chunk's fade never runs). The LOD steps aside for it then.</summary>
    internal bool IsShownInFull => IsMeshed && !_meshDropped && (!(HasMesh || HasTranslucentMesh) || lifetime >= MAX_LIFETIME);

    /// <summary>The fade-in reached its end: the chunk's map hears that it shows in full.</summary>
    internal void EndFade() => _meshedIndex?.Set(this);

    /// <summary>
    /// Headless (no geometry pool) twin of <see cref="UpdateMesh"/>: marks the chunk meshed and
    /// publishes its light and fluid vents, but drops the vertex data instead of uploading it.
    /// Used only by a server world, whose chunks are never drawn, so the usual
    /// non-empty-mesh-without-a-pool throw never applies.
    /// </summary>
    public void MarkMeshedHeadless(ChunkMeshData meshData)
    {
        IsMeshed = true;
        ShownEdits = meshData.Edits;
        Visibility = meshData.Visibility;
        HasSkyLight = meshData.HasSkyLight;
        PublishLight(meshData.Light);
        HasWaterMesh = meshData.HasWater && meshData.TranslucentVertices.Count > 0;
        HasMirrorMesh = HasWaterMesh && meshData.HasMirror;
        HotFluidVents = meshData.HotFluidVents;
    }

    /// <summary>
    /// Hands both slices back to the pools they came from and forgets them. Freeing twice
    /// throws inside the allocator, so each slice is nulled the moment it is released.
    /// </summary>
    private void ReleaseSlices()
    {
        if (OpaqueSlice is { } opaque)
        {
            _opaquePool?.Free(opaque);
            OpaqueSlice = null;
        }
        _opaquePool = null;

        if (TranslucentSlice is { } translucent)
        {
            _translucentPool?.Free(translucent);
            TranslucentSlice = null;
        }
        _translucentPool = null;
    }

    // Whether the mesh was given up for want of GPU memory (DropMesh)
    private bool _meshDropped;

    /// <summary>Gives the mesh up for a nearer chunk's while the GPU has no memory for both; the chunk draws nothing, and the
    /// LOD may stand in for it, until the next <see cref="UpdateMesh"/>. The caller takes it off the render lists first.</summary>
    internal void DropMesh()
    {
        ReleaseSlices();
        HasWaterMesh = HasMirrorMesh = false;
        _meshDropped = true;
        _meshedIndex?.Set(this);
    }

    public void Dispose()
    {
        ReleaseSlices();
        HasWaterMesh = false;
        HasMirrorMesh = false;
        GC.SuppressFinalize(this);
    }

    internal static readonly (Vector3 normal, Vector3[] face)[] CubeFaces =
    [
       (new Vector3(0,  0, -1), [CubeVertexPositions.BackLeftBottom, CubeVertexPositions.BackLeftTop, CubeVertexPositions.BackRightTop, CubeVertexPositions.BackRightBottom]),
       (new Vector3(0,  0,  1), [CubeVertexPositions.FrontRightBottom, CubeVertexPositions.FrontRightTop, CubeVertexPositions.FrontLeftTop, CubeVertexPositions.FrontLeftBottom]),
       (new Vector3(-1, 0,  0), [CubeVertexPositions.FrontLeftBottom, CubeVertexPositions.FrontLeftTop, CubeVertexPositions.BackLeftTop, CubeVertexPositions.BackLeftBottom]),
       (new Vector3(1,  0,  0), [CubeVertexPositions.BackRightBottom, CubeVertexPositions.BackRightTop, CubeVertexPositions.FrontRightTop, CubeVertexPositions.FrontRightBottom]),
       (new Vector3(0,  1,  0), [CubeVertexPositions.BackLeftTop, CubeVertexPositions.FrontLeftTop, CubeVertexPositions.FrontRightTop, CubeVertexPositions.BackRightTop]),
       (new Vector3(0, -1,  0), [CubeVertexPositions.FrontLeftBottom, CubeVertexPositions.BackLeftBottom, CubeVertexPositions.BackRightBottom, CubeVertexPositions.FrontRightBottom])
    ];
}
