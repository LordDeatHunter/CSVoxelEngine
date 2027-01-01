using System.Collections.Generic;
using VoxelEngine.Chunks.Culling;

namespace VoxelEngine.Chunks;

/// <summary>The loaded chunks that have something to draw, kept in step with their meshes by swap-remove, and <see cref="MeshVersion"/>, which moves whenever the loaded, meshed set changes. Owned by <see cref="ChunkManager"/>, which forwards the four public members; main thread only.</summary>
internal sealed class ChunkRenderLists
{
    /// <summary>
    /// Every loaded chunk that currently has an opaque or a translucent mesh. The render
    /// passes walk this flat list instead of <see cref="ChunkManager.Chunks"/>: enumerating the dictionary
    /// by <c>Values</c> takes a locked full-table copy and then hands the passes every loaded
    /// chunk, the large majority of which have nothing to draw. Order is irrelevant — each
    /// pass sorts what it draws — so entries are swap-removed.
    /// Main thread only: it is maintained by <see cref="ChunkManager.Update(System.Numerics.Vector3[])"/> and
    /// <see cref="ChunkManager.ImmediateRemesh"/>, the only places a chunk's mesh appears or disappears.
    /// </summary>
    public readonly List<Chunk> Renderable = new(4096);

    /// <summary>The flat rows beside <see cref="Renderable"/> the per-frame passes cull from.</summary>
    internal readonly ChunkCullTable CullTable;

    internal ChunkRenderLists() => CullTable = new ChunkCullTable(Renderable);

    // The renderable chunks still fading in (Chunk.IsFading), whose lifetime AdvanceFades moves
    private readonly List<Chunk> _fading = new(256);

    /// <summary>Whether any renderable chunk is still fading in, so blends with what lies behind it.</summary>
    internal bool AnyFading => _fading.Count > 0;

    /// <summary>
    /// Advances the fade-in of every renderable chunk by <paramref name="seconds"/> of real time, so the fade
    /// (<see cref="Chunk.MAX_LIFETIME"/>) takes as long at any frame rate. Whether a chunk is on screen does not matter: one
    /// behind the camera or sealed behind rock still finishes its fade, or <c>LodCoverPass</c>, which waits for a chunk
    /// to fade in before it hides the LOD group in its place, would keep that group drawn forever. Main thread only.
    /// </summary>
    internal void AdvanceFades(double seconds)
    {
        for (var i = _fading.Count - 1; i >= 0; i--)
        {
            var chunk = _fading[i];
            if (chunk.RenderIndex >= 0)
            {
                chunk.lifetime += seconds;
                if (chunk.lifetime < Chunk.MAX_LIFETIME) continue;
                chunk.EndFade();
            }

            chunk.IsFading = false;
            _fading[i] = _fading[^1];
            _fading.RemoveAt(_fading.Count - 1);
        }
    }

    /// <summary>
    /// The <see cref="Renderable"/> subset with a translucent mesh (water, glass), so
    /// <c>CullWater</c> walks hundreds of candidates instead of every meshed chunk.
    /// Same swap-remove contract (<see cref="Chunk.TranslucentRenderIndex"/>), same thread.
    /// </summary>
    public readonly List<Chunk> TranslucentRenderable = new(512);

    /// <summary>
    /// Every loaded chunk whose mesh recorded a chest cell (<see cref="Chunk.ChestCells"/>), which the chest pass
    /// walks. Kept apart from <see cref="Renderable"/> because a chest draws no chunk geometry: a chunk holding
    /// nothing but a chest has no mesh and never enters that list. Same swap-remove contract
    /// (<see cref="Chunk.ChestRenderIndex"/>), same thread.
    /// </summary>
    public readonly List<Chunk> ChestChunks = new(64);

    /// <summary>
    /// Every loaded chunk whose mesh recorded a cell with moving parts (<see cref="Chunk.PartCells"/>), which the part
    /// pass walks. Kept apart from <see cref="Renderable"/> like <see cref="ChestChunks"/>: a chunk holding nothing
    /// but a shaft has no mesh. Same swap-remove contract (<see cref="Chunk.PartRenderIndex"/>), same thread.
    /// </summary>
    public readonly List<Chunk> PartChunks = new(64);

    /// <summary>
    /// The <see cref="Renderable"/> subset whose mesh recorded something that gives off particles (<see cref="Chunk.FlamePoints"/>,
    /// <see cref="Chunk.SpringVents"/>, <see cref="Chunk.HotFluidVents"/>, <see cref="Chunk.SpikeFaces"/>,
    /// <see cref="Chunk.FoamFeet"/>), which <c>AmbientEffects</c> walks. Same
    /// swap-remove contract (<see cref="Chunk.EmitterRenderIndex"/>), same thread.
    /// </summary>
    public readonly List<Chunk> EmitterChunks = new(256);

    /// <summary>
    /// Bumped whenever the set of loaded, meshed chunks changes: a chunk enters or leaves
    /// <see cref="Renderable"/>, a chunk is meshed for the first time (even with an empty mesh,
    /// which never enters <see cref="Renderable"/>), or a chunk is unloaded. A consumer that
    /// derives something from which chunks are loaded and drawn (the cave cull) compares
    /// it to skip the recompute when nothing moved. Main thread only.
    /// </summary>
    public int MeshVersion { get; set; }

    /// <summary>Bumped whenever a remesh changes a chunk's <see cref="Chunk.Visibility"/> (a tunnel dug through
    /// it), so the cave cull (<see cref="ChunkVisibilityGraph"/>) re-walks. Main thread only.</summary>
    public int VisibilityVersion { get; set; }

    /// <summary>
    /// Adds <paramref name="chunk"/> to <see cref="Renderable"/> or drops it, to match whether
    /// it currently has anything to draw — a rebuild can also empty a chunk that had a mesh
    /// (the last block mined out of it). Main thread only.
    /// </summary>
    internal void SyncRenderable(Chunk chunk)
    {
        Sync(ChestChunks, chunk, ChestSlot, chunk.ChestCells != null);
        Sync(PartChunks, chunk, PartSlot, chunk.PartCells != null);
        var wants = chunk.HasMesh || chunk.HasTranslucentMesh;

        if (!wants)
        {
            RemoveRenderable(chunk);
            return;
        }

        if (chunk.RenderIndex < 0)
        {
            chunk.RenderIndex = Renderable.Count;
            Renderable.Add(chunk);
            MeshVersion++;
            if (!chunk.IsFading && chunk.lifetime < Chunk.MAX_LIFETIME)
            {
                chunk.IsFading = true;
                _fading.Add(chunk);
            }
        }

        CullTable.Write(chunk);
        // No MeshVersion bump: its only consumer is the cave cull, which reads the visibility sets, never slices
        Sync(TranslucentRenderable, chunk, TranslucentSlot, chunk.HasTranslucentMesh);
        Sync(EmitterChunks, chunk, EmitterSlot,
            chunk.FlamePoints != null || chunk.SpringVents != null || chunk.SprayVents != null
            || chunk.HotFluidVents != null || chunk.SpikeFaces != null || chunk.FoamFeet != null);
    }

    // Where a chunk keeps its index in one of the subset lists, -1 while it is not in it
    private delegate ref int Slot(Chunk chunk);

    private static readonly Slot TranslucentSlot = chunk => ref chunk.TranslucentRenderIndex;
    private static readonly Slot ChestSlot = chunk => ref chunk.ChestRenderIndex;
    private static readonly Slot PartSlot = chunk => ref chunk.PartRenderIndex;
    private static readonly Slot EmitterSlot = chunk => ref chunk.EmitterRenderIndex;

    // Adds the chunk to a subset list or drops it, to match whether it belongs there
    private static void Sync(List<Chunk> list, Chunk chunk, Slot slot, bool belongs)
    {
        if (!belongs)
        {
            Remove(list, chunk, slot);
            return;
        }

        if (slot(chunk) >= 0) return;
        slot(chunk) = list.Count;
        list.Add(chunk);
    }

    private static void Remove(List<Chunk> list, Chunk chunk, Slot slot)
    {
        var index = slot(chunk);
        if (index < 0) return;

        var last = list.Count - 1;
        if (index != last)
        {
            var moved = list[last];
            list[index] = moved;
            slot(moved) = index;
        }

        list.RemoveAt(last);
        slot(chunk) = -1;
    }

    /// <summary>
    /// Swap-removes a chunk from <see cref="Renderable"/>; a no-op for a chunk that is not in
    /// the list. Must run before <see cref="Chunk.Dispose"/>, which nulls the slices this
    /// bookkeeping is keyed on. Main thread only.
    /// </summary>
    internal void RemoveRenderable(Chunk chunk)
    {
        // Unload calls this while slices are still set (Dispose nulls them after), so the
        // subset memberships are dropped here too rather than trusting the caller.
        Remove(TranslucentRenderable, chunk, TranslucentSlot);
        Remove(ChestChunks, chunk, ChestSlot);
        Remove(PartChunks, chunk, PartSlot);
        Remove(EmitterChunks, chunk, EmitterSlot);

        var index = chunk.RenderIndex;
        if (index < 0) return;

        var last = Renderable.Count - 1;
        if (index != last)
        {
            var moved = Renderable[last];
            Renderable[index] = moved;
            moved.RenderIndex = index;
            CullTable.Move(last, index);
        }

        Renderable.RemoveAt(last);
        chunk.RenderIndex = -1;
        MeshVersion++;
    }
}
