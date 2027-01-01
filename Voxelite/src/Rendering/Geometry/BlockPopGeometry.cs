using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Wheels;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// The mining and placement pop: the cell's own chunk geometry (<see cref="CellMesher"/>, the same emitters that draw
/// it in the world, with its neighbors), grown about its bounds and placed at the cell. Because it is the world's
/// geometry rather than a reconstruction of it, every block pops wearing exactly the tiles, shape, facing, tint and
/// neighbor connections the world shows, and a new block or renderer needs no pop work at all. A two-cell block
/// (<see cref="TallBlock"/>) pops as one: the other half's geometry joins the popping cell's and both grow about their
/// shared middle, and any cell of a big wheel (<see cref="WheelShape"/>) pops as the whole wheel, turned as it stands.
/// Rebuilt every frame
/// it is drawn, so an edit beside the cell (a beam joining it, a chop deepening a bite) shows at once. GL-free:
/// <c>SelectionPasses.RenderBlockPop</c> streams <see cref="Vertices"/> and <see cref="Indices"/>.
/// </summary>
internal sealed class BlockPopGeometry
{
    private readonly CellMesher _mesher = new();
    private readonly List<Vertex> _otherVertices = [];
    private readonly List<uint> _otherIndices = [];

    /// <summary>The last built pop, in world space.</summary>
    internal List<Vertex> Vertices { get; } = [];

    /// <summary>The last built pop's triangle indices into <see cref="Vertices"/>.</summary>
    internal List<uint> Indices { get; } = [];

    /// <summary>
    /// Whether a block of <paramref name="type"/> pops when mined, or when placed (<paramref name="placing"/>). A block
    /// the chunk mesh draws only in part, or across several cells, never pops: a quern's plate and handle spin as an
    /// entity, a multiblock's cells draw one structure together, and a fluid is a flowing surface rather than an object.
    /// A placement into a stack (pebbles, branches, ingots) grows the stack in place, so it does not pop either.
    /// </summary>
    internal static bool CanPop(BlockType? type, bool placing) =>
        type is { Renderer: not (BlockRenderer.Quern or BlockRenderer.Multiblock or BlockRenderer.MultiblockPart or BlockRenderer.Fluid) }
        && !(placing && type.StackMax > 0);

    /// <summary>
    /// Builds the pop of the cell at <paramref name="cell"/>, which must still hold <paramref name="blockId"/>, grown by
    /// <paramref name="grow"/> blocks along every axis. A <c>model</c> block that another pass draws instead of the chunk
    /// (a chest with its swinging lid, a door mid-swing) pops as the static model of its state, the shape that pass
    /// draws at rest. False, with nothing to draw, when the cell holds another block now, draws nothing at all (an
    /// ingot pile, a multiblock part) or cannot be meshed yet.
    /// </summary>
    /// <param name="power">The networks a wheel turns in, so a turning wheel pops as it stands; null pops it unturned.</param>
    internal bool TryBuild(ChunkManager chunks, Vector3 cell, ushort blockId, float grow, PowerManager? power = null)
    {
        int x = (int)MathF.Floor(cell.X), y = (int)MathF.Floor(cell.Y), z = (int)MathF.Floor(cell.Z);
        if (WheelShape.IsWheelCell(blockId))
        {
            if (!TryBuildWheel(chunks, (x, y, z), blockId, power)) return false;
            Grow(Vertices, grow, new Vector3(x, y, z), WholeBlock.BoxesAt(chunks, blockId, x, y, z));
            return true;
        }
        if (!TryBuildCell(chunks, x, y, z, blockId, Vertices, Indices)) return false;
        // The other half of a two-cell block (a door, a workbench, a sarcophagus) pops with it, as the one object they are
        if (WholeBlock.TryGetOtherHalf(chunks, x, y, z, out var other, out var otherId)
            && TryBuildCell(chunks, (int)other.X, (int)other.Y, (int)other.Z, otherId, _otherVertices, _otherIndices))
            Append(other - new Vector3(x, y, z));
        Grow(Vertices, grow, new Vector3(x, y, z), WholeBlock.BoxesAt(chunks, blockId, x, y, z));
        return true;
    }

    // The whole wheel a wheel's cell belongs to, local to that cell: its hub's model, turned as the part pass turns it
    private bool TryBuildWheel(ChunkManager chunks, (int X, int Y, int Z) cell, ushort blockId, PowerManager? power)
    {
        Vertices.Clear();
        Indices.Clear();
        var hub = WheelCells.HubAt(chunks, cell);
        if (chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z) != blockId
            || !chunks.TryGetCell(hub.X, hub.Y, hub.Z, out var hubId, out var state)
            || BlockType.ById[hubId] is not { WheelRimId: not 0, BakedModel: { } model } type)
            return false;

        var shape = BlockType.ShapeIndex(state, type.RotatedModels?.Length ?? 1);
        var placement = PartPose.Placement(shape, VolumeSize.Cube(1));
        var turn = power?.NetworkAt(hub) is { } network ? network.Angle * network.RatioOf(hub) : 0f;
        var quads = Array.ConvertAll(model.Quads, quad =>
        {
            var pose = quad.Part < 0 ? placement : PartPose.Local(model.Parts[quad.Part], turn, 0f, PartPose.Senses(placement)) * placement;
            var normal = Vector3.TransformNormal(quad.Normal, pose);
            return quad with
            {
                Positions = Array.ConvertAll(quad.Positions, p => Vector3.Transform(p, pose)),
                Normal = normal, Face = ModelBaker.DominantFace(normal), CullFace = -1, IsFullFace = false,
            };
        });
        uint offset = 0;
        BlockCubeEmitter.EmitModel(Vertices, Indices, ref offset, model with { Quads = quads },
            new Vector3(hub.X - cell.X, hub.Y - cell.Y, hub.Z - cell.Z), tinted: false);
        return true;
    }

    // One cell's geometry at rest, cell-local: false when it holds another block now, draws nothing or cannot be meshed
    private bool TryBuildCell(ChunkManager chunks, int x, int y, int z, ushort blockId, List<Vertex> vertices,
        List<uint> indices)
    {
        if (chunks.GetBlockGlobal(x, y, z) != blockId || !_mesher.TryMesh(chunks, x, y, z, vertices, indices))
            return false;
        // A cell another pass draws, wholly (a chest, a shaft) or in part (a machine's moving parts, which its chunk
        // leaves out), pops as its whole static model instead
        if (vertices.Count != 0 && BlockType.ById[blockId]?.BakedModel is not { Parts.Length: > 0 }) return true;
        vertices.Clear();
        indices.Clear();
        return TryStaticModel(blockId, chunks.GetStateGlobal(x, y, z), vertices, indices);
    }

    // Adds the other half's geometry to the pop, moved to where it stands beside the popping cell
    private void Append(Vector3 offset)
    {
        var first = (uint)Vertices.Count;
        foreach (var vertex in _otherVertices)
            Vertices.Add(vertex with { Position = vertex.Position + offset });
        foreach (var index in _otherIndices)
            Indices.Add(index + first);
    }

    // The static model of a model block's state, cell-local, for a cell another pass draws
    private static bool TryStaticModel(ushort blockId, byte state, List<Vertex> vertices, List<uint> indices)
    {
        if (BlockType.ById[blockId] is not { Renderer: BlockRenderer.Model } type
            || type.ModelForState(state) is not { Quads.Length: > 0 } model)
            return false;
        uint offset = 0;
        BlockCubeEmitter.EmitModel(vertices, indices, ref offset, model.Emptied(), Vector3.Zero, tinted: false);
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
