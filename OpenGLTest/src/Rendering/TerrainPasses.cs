using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Culling;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Lod;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering;

/// <summary>
/// The terrain passes: the far LOD regions, the opaque chunks and, after the entities, the
/// translucent chunks and LOD water sheets, each culled and sorted on the CPU and issued as one
/// indirect draw of the CHUNK_DRAW world program. <see cref="CullWater"/> also decides once a
/// frame whether any water is on screen, which gates the water mirror and the scene copies, and
/// <see cref="WaterSight"/> keeps whether any water pixel survived the depth test lately, which
/// gates the mirror further.
/// The programs, the geometry pools and the <see cref="ChunkDrawBatch"/> stay owned by
/// <see cref="RenderManager"/>, and the water mirror shares this class's scratch lists.
/// Render thread only.
/// </summary>
internal sealed class TerrainPasses : IDisposable
{
    private readonly GL _gl;
    private readonly RenderManager _owner;

    /// <summary>Chunks the last <see cref="RenderWorld"/> call passed the frustum test.</summary>
    internal int LastVisibleChunkCount { get; private set; }

    // Live views of the scratch lists and water flags, for the water mirror, which shares them.
    internal List<(Chunk chunk, float distSq)> VisibleChunks => _visibleChunks;
    internal List<(LodRegion region, float distSq)> VisibleRegions => _visibleRegions;
    internal bool WaterVisible => _waterVisible;
    internal bool NearWaterVisible => _nearWaterVisible;
    internal bool NearMirrorVisible => _nearMirrorVisible;

    /// <summary>Whether a water pixel showed lately, answered by the query around <see cref="RenderWorldTranslucent"/>.</summary>
    internal WaterSight WaterSight { get; } = new();

    // The WaterSight query ring: one any-samples-passed query per slot, read back oldest first only
    // once the driver has it, so the CPU never waits on one. Sized like GpuPassTimer's ring, to
    // outlast how far the chunk draw ring lets the CPU run ahead of the GPU.
    private const int SightRing = ChunkDrawBatch.Slots + 2;
    private readonly uint[] _sightQueries = new uint[SightRing];
    private readonly int[] _sightEpochs = new int[SightRing];
    private readonly bool[] _sightPending = new bool[SightRing];
    private int _sightSlot;

    private RenderTargets Targets => _owner.Targets;

    internal TerrainPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        for (var i = 0; i < SightRing; i++)
            _sightQueries[i] = gl.GenQuery();
    }

    public void Dispose()
    {
        foreach (var query in _sightQueries)
            _gl.DeleteQuery(query);
    }

    // Reused across frames to avoid a per-frame allocation
    private readonly List<(Chunk chunk, float distSq)> _visibleChunks = new(1024);

    /// <summary>
    /// Draws the opaque world. <paramref name="chunks"/> describes
    /// <see cref="ChunkManager.Renderable"/>: every chunk with something to draw, opaque or
    /// translucent. The opaque ones are frustum-culled and sorted front to back on the CPU, appended to
    /// <see cref="ChunkDrawBatch"/> and issued out of the opaque <see cref="ChunkGeometryPool"/> as a few consecutive
    /// <c>glMultiDrawElementsIndirect</c> ranges with a GPU occlusion cull between them (<see cref="DrawOpaqueRun"/>).
    /// </summary>
    internal void RenderWorld(Camera camera, ChunkCullTable chunks, ChunkVisibilityGraph? caves = null)
    {
        if (camera == null) return;

        var viewProj = camera.GetViewProjection();
        _owner.OpaqueChunks.Use(viewProj);
        _owner.BindWorldTextures();
        var frustum = camera.GetViewFrustum();
        var camChunkPos = (camera.RenderEye / Chunk.Size).Floor();

        // Sort chunks by distance for better cache coherency and early z-rejection
        var zone = TraceRecorder.Zone("world.walk");
        _visibleChunks.Clear();

        var planes = new FrustumLanes(frustum, Chunk.Size);
        for (var i = 0; i < chunks.Count; i += ChunkCullTable.Lanes)
        {
            var (x, y, z) = chunks.Corners(i);
            for (var rows = chunks.Rows(i, planes.Intersects(x, y, z), ChunkCullTable.Opaque); rows != 0; rows &= rows - 1)
            {
                var row = i + BitOperations.TrailingZeroCount(rows);
                // Sealed off from the camera's line of sight (a cave behind the rock): never on screen
                if (caves != null && !caves.SeesCell(chunks.CellAt(row))) continue;

                var chunk = chunks.Chunks[row];
                _visibleChunks.Add((chunk, Vector3.DistanceSquared(chunk.Position, camChunkPos)));
            }
        }

        zone.Dispose();
        // The faded-in chunks by distance (front to back for better z-buffer performance), then the ones still fading
        using (TraceRecorder.Zone("world.sort"))
            _visibleChunks.Sort((a, b) => FadeOrder.Compare(a.chunk.IsFadedIn, a.distSq, b.chunk.IsFadedIn, b.distSq));

        LastVisibleChunkCount = _visibleChunks.Count;

        zone = TraceRecorder.Zone("world.fill");
        _owner.ChunkDraws.BeginPass(_visibleChunks.Count * ChunkIndexRanges.MaxFacingRuns);

        var fringeReach = FringeDistance.BlocksOf(GameSettings.FringeDistance);
        var eye = camera.RenderEye;
        Span<int> firsts = stackalloc int[ChunkIndexRanges.MaxFacingRuns];
        Span<int> counts = stackalloc int[ChunkIndexRanges.MaxFacingRuns];
        var solid = 0;
        foreach (var (chunk, _) in _visibleChunks)
        {
            var slice = chunk.OpaqueSlice!.Value;
            var ranges = chunk.IndexRanges;
            var fins = FringeDistance.ShowsFins(chunk.WorldMin, eye, fringeReach);
            var runs = ranges.FacingRuns(ranges.CameraIndexCount(fins), eye, chunk.WorldMin, firsts, counts);
            var alpha = MathF.Min(1F, (float)(chunk.lifetime / Chunk.MAX_LIFETIME));
            for (var r = 0; r < runs; r++)
                _owner.ChunkDraws.AddRange(slice, firsts[r], counts[r], chunk.WorldMin, alpha, chunk.Occupancy,
                    chunk.Occupancy.MaskOf(firsts[r], counts[r], ranges.SolidEnds));
            if (chunk.IsFadedIn) solid = _owner.ChunkDraws.PassCount;
        }

        zone.Dispose();
        using (TraceRecorder.Zone("world.draw"))
            DrawOpaqueRun(viewProj, solid);
    }

    // The segment starts of the current opaque run (HizOcclusion.SegmentStarts), reused every frame.
    private readonly int[] _segmentStarts = new int[PostProcessConfig.ChunkOcclusionSplits.Length];

    /// <summary>
    /// Draws the opaque run <see cref="RenderWorld"/> just added, front to back: its first <paramref name="solid"/>
    /// commands without blending (<see cref="DrawFaded"/>), then the chunks still fading in. With the occlusion
    /// cull on it is drawn in segments (<see cref="PostProcessConfig.ChunkOcclusionSplits"/>): after
    /// each one <see cref="ChunkOcclusionCuller.Cull"/> builds a max-depth pyramid from the LOD and the
    /// segments drawn so far and zeroes, in place, every later command whose chunk lies strictly behind
    /// it. Nothing is reordered and nothing culled could have written a fragment, so the frame is
    /// pixel-identical to the single multi-draw (see <see cref="HizOcclusion"/>); the culls only spare
    /// the GPU the vertices and the depth-rejected fragments of hidden chunks.
    /// </summary>
    private void DrawOpaqueRun(in Matrix4x4 viewProj, int solid)
    {
        var program = _owner.OpaqueChunks;
        var draws = _owner.ChunkDraws;
        var vao = _owner.OpaqueChunkGeometry.Vao;
        var count = draws.PassCount;
        var splits = PostProcessConfig.ChunkOcclusionCullEnabled
            ? HizOcclusion.SegmentStarts(solid, PostProcessConfig.ChunkOcclusionSplits, _segmentStarts)
            : 0;

        // Back faces culled: every chunk face is wound to look out of its block (a flat model plane is
        // baked with both sides), so from inside the rock a cave wall or the surface's top is never drawn
        // from behind. The camera pass only: the mirror flips the winding and the shadow depth keeps both.
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        _gl.Disable(EnableCap.Blend);
        var start = 0;
        for (var s = 0; s < splits; s++)
        {
            var next = _segmentStarts[s];
            program.DrawRange(draws, vao, start, next - start);
            // Read after DrawRange, never cached: the first index is stable for the pass, but the
            // command buffer is renamed whenever the ring grows.
            _owner.Occlusion.Cull(viewProj, draws.IndirectBuffer, draws.PassFirstIndex + next, count - next);
            // The cull left its compute program bound; the chunk program's uniforms are untouched.
            program.Shader.Use();
            start = next;
        }

        DrawFaded(vao, start, solid);
        _gl.Disable(EnableCap.CullFace);
    }

    /// <summary>Draws the rest of an opaque pass from command <paramref name="start"/>: up to <paramref name="solid"/>
    /// without blending, the fading ones after it with. A faded-in fragment has an alpha of exactly 1, so blending it
    /// gives the same picture, but a tile-based GPU (Apple's) then shades every hidden fragment below it too.</summary>
    private void DrawFaded(uint vao, int start, int solid)
    {
        var draws = _owner.ChunkDraws;
        _gl.Disable(EnableCap.Blend);
        _owner.OpaqueChunks.DrawRange(draws, vao, start, solid - start);
        _gl.Enable(EnableCap.Blend);
        _owner.OpaqueChunks.DrawRange(draws, vao, solid, draws.PassCount - solid);
    }

    // Reused across frames, like _visibleChunks / _visibleRegions
    private readonly List<(Chunk chunk, float distSq)> _translucentChunks = new(256);
    private readonly List<(LodRegion region, float distSq)> _translucentRegions = new(256);

    // Whether anything the translucent pass will draw is actually water, recomputed by
    // CullWater once a frame. Glass alone does not turn the water-only passes back on.
    private bool _waterVisible;
    // Whether any of that water is near enough for the fancy model (nearer than
    // WaterFancyFarBlocks). Far-only water draws through the cheap shader path, which
    // samples neither the reflection nor the scene copies, so both passes are skipped.
    private bool _nearWaterVisible;
    // Whether any of that near water mirrors the world (water, not oil or lava): only then does the reflection run.
    private bool _nearMirrorVisible;

    /// <summary>Frustum-culls the translucent draws once per frame and records whether any water
    /// (chunk or LOD sheet) is on screen. Reflection and the scene copies only run when it is,
    /// and RenderWorldTranslucent draws from the lists filled here. Glass-only chunks are listed
    /// for drawing but never trigger the water-only passes.
    /// Takes the translucent subset (<see cref="ChunkManager.TranslucentRenderable"/>), not all
    /// meshed chunks.</summary>
    internal void CullWater(Camera camera, IReadOnlyList<Chunk> chunks, IReadOnlyList<LodRegion> regions,
        ChunkVisibilityGraph? caves = null)
    {
        _translucentChunks.Clear();
        _translucentRegions.Clear();
        _waterVisible = false;
        _nearWaterVisible = false;
        _nearMirrorVisible = false;
        DrainSightQueries();
        if (camera == null)
        {
            WaterSight.NoNearWater();
            return;
        }

        var frustum = camera.GetViewFrustum();
        var camChunkPos = (camera.RenderEye / Chunk.Size).Floor();
        var camPos = camera.RenderEye;
        var fancyFarSq = WaterRenderConfig.WaterFancyFarBlocks * WaterRenderConfig.WaterFancyFarBlocks;

        for (var i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            if (!chunk.HasTranslucentMesh)
                continue;

            if (!frustum.IntersectsAABB(chunk.WorldMin, chunk.WorldMax))
                continue;
            if (caves != null && !caves.Sees(chunk))
                continue;

            _translucentChunks.Add((chunk, Vector3.DistanceSquared(chunk.Position, camChunkPos)));
            if (chunk.HasWaterMesh)
            {
                _waterVisible = true;
                var center = chunk.WorldMin + new Vector3(Chunk.Size / 2f);
                if (Vector3.DistanceSquared(center, camPos) <= fancyFarSq)
                {
                    _nearWaterVisible = true;
                    _nearMirrorVisible |= chunk.HasMirrorMesh;
                }
            }
        }

        // Back to front, so overlapping surfaces (a pond seen across a sea) blend in the
        // order the eye sees them
        _translucentChunks.Sort((a, b) => b.distSq.CompareTo(a.distSq));

        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            if (!region.DrawsWater)
                continue;

            var min = region.BoundsMin;
            var max = region.BoundsMax;

            if (!frustum.IntersectsAABB(min, max))
                continue;

            var center = (min + max) * 0.5f;
            var regionDistSq = Vector3.DistanceSquared(center, camPos);
            _translucentRegions.Add((region, regionDistSq));
            // A LOD region's translucent mesh is only ever the water sheet
            _waterVisible = true;
            if (regionDistSq <= fancyFarSq)
                _nearWaterVisible = _nearMirrorVisible = true;
        }

        // Back to front (LodRegion.CompareWaterDraw); this is also the glMultiDrawElementsIndirect submission order
        _translucentRegions.Sort((a, b) => LodRegion.CompareWaterDraw(a.distSq, b.distSq));

        if (!_nearWaterVisible) WaterSight.NoNearWater();
    }

    // Lands every finished WaterSight query, oldest first. Queries finish in the order they were
    // issued, so the first one still pending means every later one is too.
    private void DrainSightQueries()
    {
        for (var k = 0; k < SightRing; k++)
        {
            var slot = (_sightSlot + k) % SightRing;
            if (!_sightPending[slot]) continue;
            _gl.GetQueryObject(_sightQueries[slot], QueryObjectParameterName.ResultAvailable, out int available);
            if (available == 0) return;
            _gl.GetQueryObject(_sightQueries[slot], QueryObjectParameterName.Result, out int anyPassed);
            _sightPending[slot] = false;
            WaterSight.Landed(_sightEpochs[slot], anyPassed != 0);
        }
    }

    /// <summary>Whether this frame's <see cref="RenderWorldTranslucent"/> copied the scene's depth before it drew, so
    /// <see cref="RenderTargets.SceneDepthTex"/> holds the frame's depth without its translucent surfaces (what the
    /// selection outline drawn after them tests against, <c>SelectionPasses.RenderQueuedOutlines</c>).</summary>
    internal bool CopiedSceneDepth { get; private set; }

    /// <summary>
    /// Draws every fluid surface — chunk water first, then the far LOD's water sheets — in one
    /// blended pass after the whole opaque world, so terrain, drops and TNT behind the water
    /// show through it. Depth writing stays on: water bodies are at most a couple of layers
    /// deep from any viewpoint, and writing depth is what makes the chunk-vs-LOD overlap at
    /// the full-detail ring resolve by distance instead of by draw order.
    /// The lists it walks were filled by <see cref="CullWater"/> earlier in the frame, which
    /// also decided whether the scene copy below is worth taking. <paramref name="outlineWaits"/> (a selection outline
    /// draws after this pass) asks for the depth copy alone where the water wants none, as glass and ice write depth too.
    /// </summary>
    internal void RenderWorldTranslucent(Camera camera, bool outlineWaits)
    {
        CopiedSceneDepth = false;
        if (camera == null) return;

        // The refraction reads the frame as it stands right now: everything opaque plus the
        // entities, and nothing translucent yet. Depth comes along for the thickness measure.
        // Skipped for far-only water, whose cheap shader path samples neither copy, and for near water no pixel of has
        // shown lately (0.08 ms GPU, and water behind a hill is in most views of the land): it draws the cheap path too,
        // for the frames its first pixels show before the query says so. Never from under water, where the surface is
        // seen through the copy.
        var copiesScene = _nearWaterVisible && (WaterSight.MayBeVisible || camera.IsEyeInWater);
        CopiedSceneDepth = copiesScene || outlineWaits && _translucentChunks.Count + _translucentRegions.Count > 0;
        if (CopiedSceneDepth) Targets.CopyScene(color: copiesScene);

        // No cutout in this program: glass's faint interior must blend instead of discarding away.
        _owner.TranslucentChunks.Use(camera.GetViewProjection());
        _owner.TranslucentChunks.SetSceneStale(!copiesScene);
        _owner.BindWorldTextures();
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);

        // Brackets the chunk translucent and the LOD water draws: did any of their pixels pass the
        // depth test (see WaterSight)? Only near water feeds the mirror, so only then is it asked.
        var askSight = _nearWaterVisible;
        if (askSight)
        {
            _gl.BeginQuery(QueryTarget.AnySamplesPassedConservative, _sightQueries[_sightSlot]);
            _sightEpochs[_sightSlot] = WaterSight.Epoch;
            _sightPending[_sightSlot] = true;
        }

        _owner.ChunkDraws.BeginPass(_translucentChunks.Count);

        foreach (var (chunk, _) in _translucentChunks)
            _owner.ChunkDraws.Add(chunk.TranslucentSlice!.Value, chunk.WorldMin,
                MathF.Min(1f, (float)(chunk.lifetime / Chunk.MAX_LIFETIME)));

        _owner.TranslucentChunks.Draw(_owner.ChunkDraws, _owner.TranslucentChunkGeometry.Vao);

        // The LOD water sheets ride the same program, the same ring and the same cutout-free
        // state the chunk water just used; only the pool VAO differs. Chunk translucent first,
        // LOD water second, exactly as before.
        var waterRuns = 0;
        foreach (var (region, _) in _translucentRegions) waterRuns += region.WaterRuns.Count;
        _owner.ChunkDraws.BeginPass(waterRuns);

        foreach (var (region, _) in _translucentRegions)
            region.AddWaterDraws(_owner.ChunkDraws, region.FadeAlpha);

        _owner.TranslucentChunks.Draw(_owner.ChunkDraws, _owner.LodGeometry.Vao);

        if (askSight)
        {
            _gl.EndQuery(QueryTarget.AnySamplesPassedConservative);
            _sightSlot = (_sightSlot + 1) % SightRing;
        }
    }

    private readonly List<(LodRegion region, float distSq)> _visibleRegions = new(256);

    /// <summary>
    /// Draws the far-LOD regions' visible groups (<see cref="LodRegion.OpaqueRuns"/>), front to back with back faces
    /// culled. The groups exclude every chunk volume a real chunk or a finer level draws, so the LOD never overlaps
    /// them. <paramref name="regions"/> is <see cref="LodManager.RegionList"/>, every loaded region.
    /// </summary>
    internal void RenderLod(Camera camera, IReadOnlyList<LodRegion> regions)
    {
        if (camera == null) return;

        _owner.OpaqueChunks.Use(camera.GetViewProjection());
        _owner.BindWorldTextures();
        var frustum = camera.GetViewFrustum();
        var camPos = camera.RenderEye;

        _visibleRegions.Clear();
        var runs = 0;
        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            if (!region.DrawsOpaque)
                continue;

            var min = region.BoundsMin;
            var max = region.BoundsMax;
            if (!frustum.IntersectsAABB(min, max))
                continue;

            var center = (min + max) * 0.5f;
            _visibleRegions.Add((region, Vector3.DistanceSquared(center, camPos)));
            runs += region.OpaqueRuns.Count;
        }

        // Front to back, the fading ones last; this is also the glMultiDrawElementsIndirect submission order
        _visibleRegions.Sort((a, b) => FadeOrder.Compare(a.region.IsFadedIn, a.distSq, b.region.IsFadedIn, b.distSq));

        _owner.ChunkDraws.BeginPass(runs);
        var solid = 0;
        foreach (var (region, _) in _visibleRegions)
        {
            region.AddOpaqueDraws(_owner.ChunkDraws, region.FadeAlpha);
            if (region.IsFadedIn) solid = _owner.ChunkDraws.PassCount;
        }

        // The opaque chunk program's uAlphaCutoff is LightingConfig.AlphaCutoff for good (RenderManager.InitChunkProgram)
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        DrawFaded(_owner.LodGeometry.Vao, 0, solid);
        _gl.Disable(EnableCap.CullFace);
    }

    /// <summary>Drops the per-frame chunk and region draw lists, which still point into the
    /// torn-down world. Called by <see cref="RenderManager.ForgetWorld"/>.</summary>
    internal void ForgetWorld()
    {
        _visibleChunks.Clear();
        _translucentChunks.Clear();
        _visibleRegions.Clear();
        _translucentRegions.Clear();
        // A query still in flight saw the old world: the next one has to answer for the new world.
        WaterSight.NoNearWater();
    }
}
