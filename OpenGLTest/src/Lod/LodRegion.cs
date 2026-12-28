using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Data;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Lod;

/// <summary>
/// One square of far terrain at one level, meshed from the world's real blocks (<see cref="LodVoxelMesher"/>,
/// plans/LOD.md). Its mesh is split into chunk-sized volumes (<see cref="Groups"/>) and only the groups no real chunk
/// and no finer level stands in for draw (<see cref="OpaqueRuns"/>, <see cref="WaterRuns"/>, set by
/// <see cref="LodCoverPass"/>), so exactly one of the chunks and the levels shows per chunk volume and none
/// shows right next to the camera.
///
/// A region owns no GL objects of its own: both its meshes live in the render manager's shared
/// LOD <see cref="ChunkGeometryPool"/> as <see cref="GeometrySlice"/>s, and the region walks submit their visible
/// runs through <see cref="ChunkDrawBatch"/> exactly as the chunk passes do.
/// </summary>
public class LodRegion : IDisposable
{
    // The ladder past the full-detail chunks (blocks of 1, to 256 blocks): every step doubles the cell, the region and the
    // distance, so each size gets a band of its own, no size is ever skipped, and a cell is about 1/128 of its distance
    // at every handover. The owner's rule: never thin a band to save vertices (PERF F27 once cut the 2-block cells to a
    // 64-block sliver, and the land seemed to jump from 1 to 4). LodLadderTests holds it.
    public static readonly LodLevelSpec[] Levels =
    [
        new(CellSize: 2, RegionBlocks: 64, RegionRadius: 8),  // to  512 blocks
        new(CellSize: 4, RegionBlocks: 128, RegionRadius: 8), // to 1024 blocks
        new(CellSize: 8, RegionBlocks: 256, RegionRadius: 8), // to 2048 blocks
        // A chunk a block, to 8192 blocks: how far it goes is the player's Far Distance option (LodManager.RadiusOf)
        new(CellSize: Chunk.Size, RegionBlocks: 512, RegionRadius: 16, GroupBlocks: 4 * Chunk.Size),
    ];

    /// <summary>The outermost ring, whose cells are whole chunks: built from tiles of its own
    /// (<see cref="Distant.DistantTile"/>), not from the column records the finer ones read, and standing in for them
    /// where they are not built yet.</summary>
    public const int DistantLevel = 3;

    /// <summary>
    /// Whether every finer-level child of the coarse region (<paramref name="level"/>, <paramref name="x"/>,
    /// <paramref name="z"/>) sits at least <paramref name="margin"/> regions inside the finer level's ring around
    /// <paramref name="finerCameraRegion"/> (the camera's region on level <c>level - 1</c>). Such a region is covered
    /// by its children as soon as they load, so it is neither built nor kept
    /// (<see cref="StreamingConfig.LodSupersededBuildMarginRegions"/>). Never true on level 0 or the outermost one.
    /// </summary>
    public static bool IsSupersededByFinerRing(int level, int x, int z, (int X, int Z) finerCameraRegion, int margin)
    {
        // The outermost ring also stands in for finer regions still to come, so it is always wanted
        if (level is 0 or DistantLevel) return false;
        var finer = Levels[level - 1];
        var reach = finer.RegionRadius - margin;
        if (reach < 0) return false;
        var ratio = Levels[level].RegionBlocks / finer.RegionBlocks;
        // The farthest child is a corner one: the larger offset on each axis
        var dx = Math.Max(Math.Abs(x * ratio - finerCameraRegion.X), Math.Abs(x * ratio + ratio - 1 - finerCameraRegion.X));
        var dz = Math.Max(Math.Abs(z * ratio - finerCameraRegion.Z), Math.Abs(z * ratio + ratio - 1 - finerCameraRegion.Z));
        return dx * dx + dz * dz <= reach * reach;
    }

    /// <summary>The most vertices the mesher gives a region's opaque mesh, which with <see cref="MaxWaterVertices"/>
    /// keeps it inside one transfer (<c>LodNetCodec.MaxLogicalBytes</c>). Cave country near the surface reaches 140,000.</summary>
    public const int MaxVertices = 3 << 16;

    /// <summary>The most vertices of a region's fluid sheets.</summary>
    public const int MaxWaterVertices = 3 << 14;

    // Rent sizes for a region build's output lists; a list grows past them when a region needs it, so these only decide
    // how often the pooled lists grow.
    public const int MeshVertexCapacity = 24576;
    public const int MeshIndexCapacity = 36864;
    public const int WaterVertexCapacity = 4096;
    public const int WaterIndexCapacity = 6144;

    public const float MAX_LIFETIME = 0.5f;
    public double Lifetime;

    /// <summary>The draw alpha of this region's stream-in fade.</summary>
    public float FadeAlpha => MathF.Min(1f, (float)(Lifetime / MAX_LIFETIME));

    /// <summary>Whether the stream-in fade has finished, so the region may stand in for the coarser one under it.</summary>
    public bool IsFadedIn => Lifetime >= MAX_LIFETIME;

    /// <summary>
    /// This region's index in <see cref="LodManager.RegionList"/>, or -1 while it is not in
    /// that list. Maintained by <see cref="LodRegionSet"/> on the main thread only.
    /// </summary>
    public int ListIndex = -1;

    public readonly int Level;
    public readonly int X, Z;          // region grid coordinates (in this level's grid)
    public readonly int SizeBlocks;
    public readonly float YMin, YMax;

    /// <summary>The corners of the box this region's mesh lies in, in world blocks.</summary>
    public Vector3 BoundsMin => new(X * SizeBlocks, YMin, Z * SizeBlocks);

    /// <inheritdoc cref="BoundsMin"/>
    public Vector3 BoundsMax => new((X + 1) * SizeBlocks, YMax, (Z + 1) * SizeBlocks);

    /// <summary>How tall a slab of a region's mesh is (<see cref="LodPiece"/>): a whole number of every ring's groups,
    /// and low enough that a view of the ground leaves the islands over it out.</summary>
    internal const int SlabBlocks = 128;

    /// <summary>The mesh's chunk-sized volumes, one direction each, in the order of the meshes (see <see cref="LodGroup"/>).</summary>
    internal readonly LodGroup[] Groups;

    /// <summary>The opaque mesh's pieces, in mesh order: every stretch of <see cref="Groups"/> of one slab and one face.</summary>
    internal readonly LodPiece[] Pieces;

    /// <summary>The opaque index ranges that currently draw; empty until the first cover pass.</summary>
    internal LodDrawRuns OpaqueRuns { get; } = new();

    /// <summary>The fluid index ranges that currently draw; empty until the first cover pass.</summary>
    internal LodDrawRuns WaterRuns { get; } = new();

    /// <summary>Whether <see cref="LodCoverPass"/> has to decide this region's runs again whatever the camera and the
    /// chunks did (see <see cref="LodRegionSet"/>).</summary>
    internal bool CoverDue;

    /// <summary>Whether the camera's chunks could reach this region when <see cref="LodCoverPass"/> last looked.</summary>
    internal bool CoverNear;

    /// <summary>
    /// Where this region's opaque mesh lives in the render manager's LOD <see cref="ChunkGeometryPool"/>, or
    /// <c>null</c> when the build produced none.
    /// </summary>
    public GeometrySlice? OpaqueSlice { get; private set; }

    /// <summary>
    /// Where this region's fluid sheets live in the same pool, or <c>null</c> when it has none. A separate slice so
    /// the renderer can draw it blended, after everything opaque (see TerrainPasses.RenderWorldTranslucent).
    /// </summary>
    public GeometrySlice? WaterSlice { get; private set; }

    // The pool both slices came from, so Dispose can hand the space back
    private ChunkGeometryPool? _pool;

    /// <summary>Whether any opaque group of this region draws now.</summary>
    public bool DrawsOpaque => OpaqueSlice != null && OpaqueRuns.Count > 0;

    /// <summary>Whether any fluid group of this region draws now.</summary>
    public bool DrawsWater => WaterSlice != null && WaterRuns.Count > 0;

    /// <summary>
    /// Draw order for the opaque LOD pass: front to back, so the depth test rejects the most. Levels never overlap
    /// (each chunk volume draws from exactly one), so the level does not matter.
    /// </summary>
    public static int CompareOpaqueDraw(float distSqA, float distSqB) => distSqA.CompareTo(distSqB);

    /// <summary>Draw order for the LOD fluid sheets: back to front, as blending needs.</summary>
    public static int CompareWaterDraw(float distSqA, float distSqB) => distSqB.CompareTo(distSqA);

    /// <param name="pool">
    /// The shared LOD geometry pool both meshes upload into. Null is allowed only when every
    /// vertex list in <paramref name="data"/> is empty, which is the headless-test case: a
    /// non-empty mesh with no pool throws, exactly as <c>Chunk.UpdateMesh</c> does.
    /// </param>
    /// <param name="data">A finished background build (see <see cref="BuildMeshData"/>).</param>
    public LodRegion(ChunkGeometryPool? pool, LodMeshData data)
    {
        Level = data.Level;
        X = data.X;
        Z = data.Z;
        SizeBlocks = Levels[data.Level].RegionBlocks;
        YMin = data.YMin;
        YMax = data.YMax;
        Groups = data.Groups;
        Pieces = PiecesOf(data.Groups);

        try
        {
            if (data.Vertices.Count > 0)
            {
                _pool = pool ?? throw new InvalidOperationException("non-empty LOD region mesh without a geometry pool");
                OpaqueSlice = _pool.Upload(CollectionsMarshal.AsSpan(data.Vertices));
            }

            if (data.WaterVertices.Count > 0)
            {
                _pool = pool ?? throw new InvalidOperationException("non-empty LOD region mesh without a geometry pool");
                WaterSlice = _pool.Upload(CollectionsMarshal.AsSpan(data.WaterVertices));
            }
        }
        catch
        {
            ReleaseSlices();
            throw;
        }
    }

    /// <summary>Whether <paramref name="pool"/> holds both meshes of <paramref name="data"/>, after growing if it must
    /// (<see cref="ChunkGeometryPool.TryMakeRoom"/>); without a pool the constructor says what is wrong.</summary>
    internal static bool TryMakeRoom(ChunkGeometryPool? pool, LodMeshData data) =>
        pool == null || pool.TryMakeRoom((ChunkGeometryPool.UnitsFor(data.Vertices.Count)
            + ChunkGeometryPool.UnitsFor(data.WaterVertices.Count)) * ChunkGeometryPool.VerticesPerUnit);

    /// <summary>
    /// Publishes the runs that draw from now on. A change alters the far shadow caster set with no upload, so it
    /// bumps the pool's <see cref="ChunkGeometryPool.ContentVersion"/>. Main thread only.
    /// </summary>
    internal void SetVisibleRuns(LodDrawRuns opaque, LodDrawRuns water)
    {
        if (opaque.SameAs(OpaqueRuns) && water.SameAs(WaterRuns)) return;
        OpaqueRuns.CopyFrom(opaque);
        WaterRuns.CopyFrom(water);
        _pool?.NoteDrawSetChange();
    }

    // The pieces the groups lie in, each slab with the box its volumes span
    private LodPiece[] PiecesOf(LodGroup[] groups)
    {
        var pieces = new List<LodPiece>();
        var side = Levels[Level].GroupBlocks;
        for (var first = 0; first < groups.Length;)
        {
            var slab = SlabOf(groups[first]);
            var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            var firstPiece = pieces.Count;
            for (; first < groups.Length && groups[first].Face != LodGroup.Water && SlabOf(groups[first]) == slab; first++)
            {
                var g = groups[first];
                var low = Origin + new Vector3(g.Ci, g.Cy, g.Cj) * side;
                min = Vector3.Min(min, low);
                max = Vector3.Max(max, low + new Vector3(side));
                if (pieces.Count == firstPiece || pieces[^1].Face != g.Face) pieces.Add(new LodPiece(g.Face, slab, default, default));
            }

            if (pieces.Count == firstPiece) break; // the water mesh follows
            for (var p = firstPiece; p < pieces.Count; p++) pieces[p] = pieces[p] with { Min = min, Max = max };
        }

        return pieces.ToArray();
    }

    /// <summary>The slab of this region's meshes <paramref name="group"/> lies in.</summary>
    internal int SlabOf(in LodGroup group) => MathUtils.FloorDiv(group.Cy * Levels[Level].GroupBlocks, SlabBlocks);

    // What AddOpaqueDraws collects a region's runs into; the render thread's alone
    private static readonly LodDrawRuns Collected = new();

    /// <summary>
    /// Appends the indirect commands of the visible opaque runs a pass can see (<see cref="CollectOpaqueRuns"/>), at this
    /// region's origin; at most one command a run. Render thread only.
    /// </summary>
    internal void AddOpaqueDraws(ChunkDrawBatch batch, float alpha, in Frustum frustum, Vector3? eye,
        float floor = float.NegativeInfinity)
    {
        if (OpaqueSlice is not { } slice) return;
        CollectOpaqueRuns(Collected, frustum, eye, floor);
        for (var i = 0; i < Collected.Count; i++)
            batch.AddRange(slice, Collected.First(i), Collected.Length(i), Origin, alpha);
    }

    /// <summary>
    /// The visible opaque runs without the pieces that cannot draw a pixel: a slab out of <paramref name="frustum"/> or wholly
    /// under height <paramref name="floor"/>, and a direction that faces away from <paramref name="eye"/> (none given keeps every
    /// direction, as a shadow caster needs). Pieces side by side that all draw come out as one run.
    /// </summary>
    internal void CollectOpaqueRuns(LodDrawRuns into, in Frustum frustum, Vector3? eye, float floor = float.NegativeInfinity)
    {
        into.Clear();
        var slab = int.MinValue;
        var inView = false;
        for (var i = 0; i < OpaqueRuns.Count; i++)
        {
            ref readonly var piece = ref Pieces[OpaqueRuns.Piece(i)];
            if (piece.Slab != slab)
            {
                slab = piece.Slab;
                inView = piece.Max.Y >= floor && frustum.IntersectsAABB(piece.Min, piece.Max);
            }

            if (!inView || (eye is { } from && !FaceBucketEnds.MayFace(piece.Face, from, piece.Min, piece.Max))) continue;
            into.Append(OpaqueRuns.First(i), OpaqueRuns.Length(i));
        }
    }

    /// <summary>Appends one indirect command per visible fluid run, at this region's origin.</summary>
    internal void AddWaterDraws(ChunkDrawBatch batch, float alpha)
    {
        if (WaterSlice is not { } slice) return;
        for (var i = 0; i < WaterRuns.Count; i++)
            batch.AddRange(slice, WaterRuns.First(i), WaterRuns.Length(i), Origin, alpha);
    }

    /// <summary>The region's world-space corner; its vertices are local in X/Z and absolute in Y.</summary>
    public Vector3 Origin => new(X * SizeBlocks, 0, Z * SizeBlocks);

    /// <summary>
    /// Hands both slices back to the pool they came from and forgets them. Freeing twice
    /// throws inside the allocator, so each slice is nulled the moment it is released.
    /// </summary>
    private void ReleaseSlices()
    {
        if (OpaqueSlice is { } opaque)
        {
            _pool?.Free(opaque);
            OpaqueSlice = null;
        }

        if (WaterSlice is { } water)
        {
            _pool?.Free(water);
            WaterSlice = null;
        }

        _pool = null;
    }

    public void Dispose()
    {
        ReleaseSlices();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Builds a region mesh from <paramref name="cells"/> on a background thread (CPU only, no GL calls), or returns
    /// null while a column it covers has no record yet. <paramref name="source"/> supplies the biome-tint lattice. The
    /// four output lists are rented from <paramref name="buffers"/> when given and travel out inside the returned
    /// <see cref="LodMeshData"/>; <see cref="LodManager"/> hands them back on the main thread.
    /// </summary>
    internal static LodMeshData? BuildMeshData(int level, int rx, int rz, LodCellStore cells, IWorldSource source,
        MeshBufferPool? buffers = null)
        => LodVoxelMesher.Build(level, rx, rz, cells, source, buffers);
}
