using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// The mining and placement pop: the cell's own chunk geometry (<see cref="CellMesher"/>, the same emitters that draw
/// it in the world, with its neighbors), grown about its bounds and placed at the cell. Because it is the world's
/// geometry rather than a reconstruction of it, every block pops wearing exactly the tiles, shape, facing, tint and
/// neighbor connections the world shows, and a new block or renderer needs no pop work at all. Rebuilt every frame
/// it is drawn, so an edit beside the cell (a beam joining it, a chop deepening a bite) shows at once. GL-free:
/// <c>SelectionPasses.RenderBlockPop</c> streams <see cref="Vertices"/> and <see cref="Indices"/>.
/// </summary>
internal sealed class BlockPopGeometry
{
    private readonly CellMesher _mesher = new();

    /// <summary>The last built pop, in world space.</summary>
    internal List<Vertex> Vertices { get; } = [];

    /// <summary>The last built pop's triangle indices into <see cref="Vertices"/>.</summary>
    internal List<uint> Indices { get; } = [];

    /// <summary>
    /// Whether a block of <paramref name="type"/> pops when mined, or when placed (<paramref name="placing"/>). A block
    /// the chunk mesh draws only in part, or across several cells, never pops: a quern's plate and handle spin as an
    /// entity, a multiblock's anchor draws the whole structure, and a fluid is a flowing surface rather than an object.
    /// A placement into a stack (pebbles, branches, ingots) grows the stack in place, so it does not pop either.
    /// </summary>
    internal static bool CanPop(BlockType? type, bool placing) =>
        type is { Renderer: not (BlockRenderer.Quern or BlockRenderer.Multiblock or BlockRenderer.Fluid) }
        && !(placing && type.StackMax > 0);

    /// <summary>
    /// Builds the pop of the cell at <paramref name="cell"/>, which must still hold <paramref name="blockId"/>, grown by
    /// <paramref name="grow"/> blocks along every axis. A <c>model</c> block that another pass draws instead of the chunk
    /// (a chest with its swinging lid, a door mid-swing) pops as the static model of its state, the shape that pass
    /// draws at rest. False, with nothing to draw, when the cell holds another block now, draws nothing at all (an
    /// ingot pile, a multiblock part) or cannot be meshed yet.
    /// </summary>
    internal bool TryBuild(ChunkManager chunks, Vector3 cell, ushort blockId, float grow)
    {
        int x = (int)MathF.Floor(cell.X), y = (int)MathF.Floor(cell.Y), z = (int)MathF.Floor(cell.Z);
        if (chunks.GetBlockGlobal(x, y, z) != blockId || !_mesher.TryMesh(chunks, x, y, z, Vertices, Indices))
            return false;
        // A cell another pass draws, wholly (a chest, a shaft) or in part (a machine's moving parts, which its chunk
        // leaves out), pops as its whole static model instead
        var state = chunks.GetStateGlobal(x, y, z);
        if (Vertices.Count == 0 || BlockType.ById[blockId]?.BakedModel is { Parts.Length: > 0 })
        {
            Vertices.Clear();
            Indices.Clear();
            if (!TryStaticModel(blockId, state)) return false;
        }
        Grow(Vertices, grow, new Vector3(x, y, z), BlockShape.BoxesAt(blockId, chunks, x, y, z));
        return true;
    }

    // The static model of a model block's state, cell-local, for a cell another pass draws
    private bool TryStaticModel(ushort blockId, byte state)
    {
        if (BlockType.ById[blockId] is not { Renderer: BlockRenderer.Model } type
            || type.ModelForState(state) is not { Quads.Length: > 0 } model)
            return false;
        uint offset = 0;
        BlockCubeEmitter.EmitModel(Vertices, Indices, ref offset, model, Vector3.Zero, tinted: false);
        return true;
    }

    /// <summary>
    /// Grows cell-local <paramref name="vertices"/> about the middle of the block's bounds by <paramref name="grow"/>
    /// blocks along every axis and moves them to <paramref name="origin"/>. The bounds are the geometry's together with
    /// the block's <paramref name="shape"/> (its cell-local hitboxes, which the outline grows from too): the geometry
    /// alone is only the faces its neighbors leave uncovered, and a cube set in a wall shows one face, a flat quad that
    /// would only widen in its own plane and never swell toward the eye. Growing about the block's own middle, not the
    /// cell's, swells a low block (a stump, a slab) up as well as out instead of sinking its top under the
    /// still-drawn chunk mesh; the same absolute amount on every axis makes a tiny block jump as visibly as a cube,
    /// and an axis flat in both (a lone quad with no shape) stays flat.
    /// </summary>
    internal static void Grow(List<Vertex> vertices, float grow, Vector3 origin, ReadOnlySpan<BlockHitbox> shape = default)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var vertex in vertices)
        {
            min = Vector3.Min(min, vertex.Position);
            max = Vector3.Max(max, vertex.Position);
        }
        foreach (var box in shape)
        {
            min = Vector3.Min(min, box.Min);
            max = Vector3.Max(max, box.Max);
        }

        var center = (min + max) * 0.5f;
        var extent = max - min;
        var scale = new Vector3(GrownScale(extent.X, grow), GrownScale(extent.Y, grow), GrownScale(extent.Z, grow));
        for (var i = 0; i < vertices.Count; i++)
        {
            var vertex = vertices[i];
            vertex.Position = origin + center + (vertex.Position - center) * scale;
            vertices[i] = vertex;
        }
    }

    // The factor that grows an extent by grow; 1 for a flat extent
    private static float GrownScale(float extent, float grow) => extent > 1e-4f ? (extent + grow) / extent : 1f;
}
