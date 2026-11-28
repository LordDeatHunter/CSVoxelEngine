using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// The one shape rule of a <see cref="BlockRenderer.Beam"/> block (the timber beam): an 8 px square beam through the
/// middle of its cell along the axis its state byte names (<see cref="AxisOf"/>: the facing's X or Z, or Y when the
/// upright bit is set), plus a stub of the same section toward every neighbor beam that points at this cell
/// (<see cref="ConnectsTo"/>), so a post with a beam running into its side forms a T and four of them a +, like a
/// tree's branches. Derived from the six neighbors at mesh time and never stored. Directions are the
/// <see cref="Chunk.CubeFaces"/> indices (north -Z 0, south +Z 1, west -X 2, east +X 3, up 4, down 5) and bit
/// <c>d</c> of a mask is a stub toward direction <c>d</c>; an axis is 0 = X, 1 = Y, 2 = Z. The mesher
/// (<c>BeamEmitter</c>), the raycast, the outline and body collision (<see cref="BlockShape"/>) all read this.
/// GL-free.
/// </summary>
public static class BeamShape
{
    /// <summary>The beam's near and far edge across its section, cell-local: the middle 8 of 16 pixels.</summary>
    public const float Near = 0.25f;

    /// <inheritdoc cref="Near"/>
    public const float Far = 0.75f;

    /// <summary>Number of directions, and so of possible stubs.</summary>
    public const int Directions = 6;

    private static readonly BlockHitbox[]?[] Cache = new BlockHitbox[]?[3 << Directions];

    /// <summary>The axis (0 X, 1 Y, 2 Z) a beam with state byte <paramref name="state"/> runs along.</summary>
    public static int AxisOf(byte state) =>
        (state & Placement.UprightHollow) != 0 ? 1 : (state & 3) < 2 ? 2 : 0;

    /// <summary>The axis direction <paramref name="dir"/> lies along.</summary>
    public static int AxisOfDirection(int dir) => dir < 2 ? 2 : dir < 4 ? 0 : 1;

    /// <summary>Whether a neighbor in direction <paramref name="dir"/> holding <paramref name="id"/> with state
    /// <paramref name="state"/> is a beam that runs along that direction, its end touching this cell.</summary>
    public static bool ConnectsTo(int dir, ushort id, byte state) =>
        BlockType.ById[id] is { Renderer: BlockRenderer.Beam } && AxisOf(state) == AxisOfDirection(dir);

    /// <summary>The stub mask of a beam with state <paramref name="ownState"/> whose six neighbors, in direction
    /// order, hold <paramref name="ids"/> with <paramref name="states"/>. A stub never lies along the beam's own
    /// axis: there the beam already runs to the cell edge.</summary>
    public static int ConnectionMask(byte ownState, ReadOnlySpan<ushort> ids, ReadOnlySpan<byte> states)
    {
        var axis = AxisOf(ownState);
        var mask = 0;
        for (var dir = 0; dir < Directions; dir++)
            if (AxisOfDirection(dir) != axis && ConnectsTo(dir, ids[dir], states[dir]))
                mask |= 1 << dir;
        return mask;
    }

    /// <summary>The beam's own box, cell-local: its section through the middle, the whole cell along its axis.</summary>
    public static void BodyBox(int axis, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(Near);
        max = new Vector3(Far);
        SetAxis(ref min, axis, 0f);
        SetAxis(ref max, axis, 1f);
    }

    /// <summary>The stub from the beam to the cell edge toward <paramref name="dir"/>, cell-local.</summary>
    public static void StubBox(int dir, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(Near);
        max = new Vector3(Far);
        var positive = dir is 1 or 3 or 4;
        SetAxis(ref min, AxisOfDirection(dir), positive ? Far : 0f);
        SetAxis(ref max, AxisOfDirection(dir), positive ? 1f : Near);
    }

    /// <summary>The selection and collision boxes of a beam along <paramref name="axis"/> with stub mask
    /// <paramref name="mask"/>. The arrays are shared; never write into them.</summary>
    public static BlockHitbox[] Boxes(int axis, int mask)
    {
        var key = (axis << Directions) | mask;
        if (Cache[key] is { } cached) return cached;
        var boxes = new BlockHitbox[1 + int.PopCount(mask)];
        BodyBox(axis, out var min, out var max);
        boxes[0] = new BlockHitbox(min, max);
        var n = 1;
        for (var dir = 0; dir < Directions; dir++)
        {
            if ((mask & 1 << dir) == 0) continue;
            StubBox(dir, out min, out max);
            boxes[n++] = new BlockHitbox(min, max);
        }
        return Cache[key] = boxes;
    }

    /// <summary>The beam's end tile (the baked model's north face) and bark tile (its up face), read from the quads
    /// themselves: the model's boxes are partial, so <see cref="BlockType.FaceTiles"/> has no per-face tile to read.
    /// The body wears the end tile on its two faces across its axis and the bark everywhere else, and a stub wears
    /// the bark only; the chunk mesher and the mining pop both dress the boxes by this one rule.</summary>
    public static (ushort End, ushort Bark) Tiles(BlockType type)
    {
        ushort end = 0, bark = 0;
        foreach (var quad in type.BakedModel!.Quads)
        {
            if (quad.Face == 0) end = quad.Tile;
            else if (quad.Face == 4) bark = quad.Tile;
        }
        return (end, bark);
    }

    /// <summary>The boxes of the beam at world cell (x, y, z); an unloaded neighbor reads as air: no stub.</summary>
    public static BlockHitbox[] GetBoxesAt(ChunkManager chunks, int x, int y, int z)
    {
        var state = chunks.GetStateGlobal(x, y, z);
        Span<ushort> ids = stackalloc ushort[Directions];
        Span<byte> states = stackalloc byte[Directions];
        for (var dir = 0; dir < Directions; dir++)
        {
            var normal = Chunk.CubeFaces[dir].normal;
            int nx = x + (int)normal.X, ny = y + (int)normal.Y, nz = z + (int)normal.Z;
            ids[dir] = chunks.GetBlockGlobal(nx, ny, nz);
            states[dir] = chunks.GetStateGlobal(nx, ny, nz);
        }
        return Boxes(AxisOf(state), ConnectionMask(state, ids, states));
    }

    private static void SetAxis(ref Vector3 v, int axis, float value)
    {
        switch (axis)
        {
            case 0: v.X = value; break;
            case 1: v.Y = value; break;
            default: v.Z = value; break;
        }
    }
}
