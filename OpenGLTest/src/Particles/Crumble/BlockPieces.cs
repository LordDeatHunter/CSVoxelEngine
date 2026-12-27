using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// The geometry a breaking cell is cut from. It is the chunk's own (<see cref="CellMesher"/>): a block that joins its
/// neighbors (a thin branch, a pane, a beam, a pipe) as it stands, any other alone in the open, so the sides its
/// neighbors hid are there too. What another pass draws (a chest, a machine) is cut from its static model, and any cell of
/// a big wheel is the whole wheel. Leaves, plants, loose piles and fluids are not cut: they have no body that could
/// break. GL-free; the pieces collect in <see cref="Cutter"/>.
/// </summary>
internal sealed class BlockPieces
{
    private readonly CellMesher _mesher = new();
    private readonly BlockPopGeometry _whole = new();
    private readonly List<Vertex> _vertices = [];
    private readonly List<uint> _indices = [];

    internal BlockCutter Cutter { get; } = new();

    /// <summary>Whether a block of <paramref name="type"/> comes apart in pieces at all.</summary>
    internal static bool CanCut(BlockType? type) =>
        type is { Sway: false, ModelBiomeTint: null, Renderer: not (BlockRenderer.Pebbles or BlockRenderer.BranchPile
            or BlockRenderer.IngotPile or BlockRenderer.Fluid) }
        && type.Id != BlockType.Air && !TreeGenerator.IsLeaf(type.Id);

    /// <summary>Cuts the block standing in <paramref name="cell"/>, joined to its neighbors as it is, into about
    /// <paramref name="count"/> pieces for a whole cube. False, with nothing cut, for one that does not come apart.</summary>
    internal bool TryCutStanding(ChunkManager chunks, Vector3 cell, ushort id, byte state, int count, Random random)
    {
        var (x, y, z) = cell.BlockCell();
        if (WheelShape.IsWheelCell(id))
        {
            if (!_whole.TryBuild(chunks, cell, id, 0f)) return false;
            _vertices.Clear();
            foreach (var vertex in _whole.Vertices) _vertices.Add(vertex with { Position = vertex.Position - cell });
            Cutter.Cut(_vertices, _whole.Indices, [], cell, PieceBody.Opaque, count, random);
            return true;
        }
        // A cell of a structure breaks as the block it was built from
        if (Multiblock.TryResolveAnchor(chunks, x, y, z, out _, out _, out var anchor))
            return TryCutAlone(chunks, cell, anchor!.MultiblockSourceId, 0, count, random);
        if (!CanCut(BlockType.ById[id])) return false;
        if (!JoinsNeighbors(id, state)) return TryCutAlone(chunks, cell, id, state, count, random);
        return _mesher.TryMesh(chunks, x, y, z, _vertices, _indices)
               && TryCut(id, cell, BlockShape.BoxesAt(id, chunks, x, y, z), count, random);
    }

    /// <summary>Cuts a block that stood in <paramref name="cell"/>, which may be cleared already, by itself.</summary>
    internal bool TryCutAlone(ChunkManager chunks, Vector3 cell, ushort id, byte state, int count, Random random)
    {
        if (BlockType.ById[id] is not { } type || !CanCut(type)
            || type.Renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart or BlockRenderer.WheelRim)
            return false;
        var (x, y, z) = cell.BlockCell();
        // A trunk is a plain cube of wood once it is out of its tree
        if (type.Renderer == BlockRenderer.TreeWood && !WoodState.IsDetached(state) && WoodState.IsFullCube(state))
            state = WoodState.Detached;
        if (!_mesher.TryMeshAlone(chunks, x, y, z, id, state, _vertices, _indices)) return false;
        // Drawn by another pass, wholly or in its moving parts: the static model of its state
        if ((_vertices.Count == 0 || type.Renderer == BlockRenderer.Quern || type.BakedModel is { Parts.Length: > 0 })
            && type.ModelForState(state) is { } model)
        {
            _vertices.Clear();
            _indices.Clear();
            uint offset = 0;
            BlockCubeEmitter.EmitModel(_vertices, _indices, ref offset, model, Vector3.Zero, tinted: false);
        }
        var boxes = type.Renderer == BlockRenderer.SnowLayers
            ? SnowShape.GetBoxes(x, y, z, state, type.StackMax)
            : BlockShape.BoxesOf(id, state);
        return TryCut(id, cell, boxes, count, random);
    }

    private bool TryCut(ushort id, Vector3 cell, BlockHitbox[] boxes, int count, Random random)
    {
        var before = (Cutter.Pieces.Count, Cutter.Vertices.Count, Cutter.Indices.Count);
        var body = BlockType.ById[id] switch
        {
            { Translucent: true, OneSided: true } => PieceBody.Volume,
            { Translucent: true } => PieceBody.Shell,
            _ => PieceBody.Opaque,
        };
        var solid = Cutter.Cut(_vertices, _indices, boxes, cell, body, count, random);
        // Crossed sheets nothing can stand on (a mushroom, a cobweb) have no body to break
        if (solid || BlockType.IsSolid(id)) return Cutter.Pieces.Count > before.Item1;
        Cutter.CutBack(before.Item1, before.Item2, before.Item3);
        return false;
    }

    private static bool JoinsNeighbors(ushort id, byte state) => BlockType.ById[id]!.Renderer switch
    {
        BlockRenderer.Pane or BlockRenderer.Beam or BlockRenderer.Pipe => true,
        BlockRenderer.TreeWood => TreeWoodShape.IsThin(state),
        _ => false,
    };
}
