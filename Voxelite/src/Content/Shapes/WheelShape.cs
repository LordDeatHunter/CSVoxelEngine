using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// A big wheel (a water wheel): a disc one cell thick and three across, its hub (<see cref="BlockType.WheelRimId"/>) in the
/// middle and a rim block (<see cref="BlockType.WheelHubId"/>) in each of the eight cells round it. The hub's state is its
/// turned shape (<see cref="HorizontalFacing"/> with the upright ones), whose axis the disc stands across; a rim cell's own
/// state is that axis and its place round the hub, so it names its hub with no search. The boxes are the round disc cut up
/// per cell in strips, with the axle through the hub. Pure arithmetic, any thread.
/// </summary>
public static class WheelShape
{
    /// <summary>The rim cells round one hub.</summary>
    public const int RimCells = 8;

    /// <summary>How far, on any axis, a cell of a wheel is at most from another cell of it, or from the block the wheel was
    /// placed against.</summary>
    public const int Reach = 2;

    /// <summary>A rim block's own states: a place round the hub for each axis.</summary>
    public const int RimStates = 3 * RimCells;

    // The rim's places across the axis, in the order WheelShape.Across lays them out
    private static readonly (int A, int B)[] Places = [(-1, -1), (-1, 0), (-1, 1), (0, -1), (0, 1), (1, -1), (1, 0), (1, 1)];

    // The disc as bodies and the crosshair meet it, in blocks: a little inside the model's paddle tips and as thick as they
    // are wide. A cell's piece is cut in strips this wide.
    private const float Radius = 1.44f;
    private const float HalfThickness = 0.375f;
    private const float AxleHalf = 0.15625f;
    private const float StripWidth = 0.25f;
    private const float DrumHalf = 0.21875f;

    // The outline's two rings: round the paddle tips and as far apart as the paddles are wide, in this many straight pieces
    private const float RingRadius = 1.46f;
    private const float RingHalfDepth = 0.4f;
    private const int RingPieces = 32;

    // [axis][place], the hub's own boxes last
    private static readonly BlockHitbox[][][] Boxes = BuildBoxes();

    /// <summary>Whether the block is a cell of a big wheel, hub or rim, dry or flooded.</summary>
    public static bool IsWheelCell(ushort id) => BlockType.ById[id] is { WheelRimId: not 0 } or { WheelHubId: not 0 };

    /// <summary>The dry hub block of the wheel a wheel's block belongs to: what it drops, is named and is picked as.</summary>
    public static ushort HubBlockOf(ushort id) =>
        BlockType.ById[id] is { WheelHubId: not 0 } rim ? rim.WheelHubId : FloodedBlocks.DryOf(id);

    /// <summary>The axis (0 x, 1 y, 2 z) the wheel of a cell turns about.</summary>
    public static int AxisOf(ushort id, byte state)
    {
        var own = FloodedBlocks.OwnState(id, state);
        return BlockType.ById[id]!.WheelHubId != 0 ? own / RimCells : Simulation.Power.PowerNetworks.AxisOf(own);
    }

    /// <summary>The hub's cell of the wheel the cell (x, y, z), holding <paramref name="id"/> in <paramref name="state"/>,
    /// belongs to: itself for a hub. False for a block of no wheel. It says where the hub belongs, not that it stands there.</summary>
    public static bool TryHubOf(ushort id, byte state, (int X, int Y, int Z) cell, out (int X, int Y, int Z) hub)
    {
        hub = cell;
        if (BlockType.ById[id] is not { } type) return false;
        if (type.WheelRimId != 0) return true;
        if (type.WheelHubId == 0) return false;
        var own = FloodedBlocks.OwnState(id, state);
        var (a, b) = Places[own % RimCells];
        hub = Across(cell, own / RimCells, -a, -b);
        return true;
    }

    /// <summary>The eight rim cells round <paramref name="hub"/> of a wheel turning about <paramref name="axis"/>, each with
    /// the own state its rim block has there.</summary>
    public static IEnumerable<((int X, int Y, int Z) Cell, byte Own)> RimOf((int X, int Y, int Z) hub, int axis)
    {
        for (var place = 0; place < RimCells; place++)
            yield return (Across(hub, axis, Places[place].A, Places[place].B), (byte)(axis * RimCells + place));
    }

    /// <summary>The cell-local boxes of a wheel's cell: its piece of the round disc.</summary>
    public static BlockHitbox[] BoxesOf(ushort id, byte state)
    {
        var axis = AxisOf(id, state);
        return Boxes[axis][BlockType.ById[id]!.WheelHubId != 0 ? FloodedBlocks.OwnState(id, state) % RimCells : RimCells];
    }

    /// <summary>The box of the drum round the axle, local to the hub's cell: the one solid block in the middle of a wheel
    /// that a turn never moves.</summary>
    public static BlockHitbox DrumOf(ushort id, byte state) =>
        Box(AxisOf(id, state), 0.5f - DrumHalf, 0.5f + DrumHalf, 0.5f - DrumHalf, 0.5f + DrumHalf, HalfThickness);

    /// <summary>
    /// The outline of a whole wheel turning about <paramref name="axis"/>, local to its hub's cell: a ring round each of the
    /// disc's two faces, grown by <paramref name="grow"/> on every side. It stands for the boxes' own edges, which are
    /// strips no wheel shows.
    /// </summary>
    public static IEnumerable<(Vector3 From, Vector3 To)> Rings(int axis, float grow)
    {
        for (var face = -1; face <= 1; face += 2)
        for (var piece = 0; piece < RingPieces; piece++)
            yield return (OnRing(axis, face, piece, grow), OnRing(axis, face, piece + 1, grow));
    }

    private static Vector3 OnRing(int axis, int face, int piece, float grow)
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * (piece % RingPieces) / RingPieces);
        float a = 0.5f + (RingRadius + grow) * sin, b = 0.5f + (RingRadius + grow) * cos, c = 0.5f + face * (RingHalfDepth + grow);
        return axis switch { 0 => new(c, a, b), 1 => new(a, c, b), _ => new(a, b, c) };
    }

    // The cell a and b steps from another across the axis: y and z for x, x and z for y, x and y for z
    private static (int X, int Y, int Z) Across((int X, int Y, int Z) cell, int axis, int a, int b) => axis switch
    {
        0 => (cell.X, cell.Y + a, cell.Z + b),
        1 => (cell.X + a, cell.Y, cell.Z + b),
        _ => (cell.X + a, cell.Y + b, cell.Z),
    };

    private static BlockHitbox[][][] BuildBoxes()
    {
        var boxes = new BlockHitbox[3][][];
        for (var axis = 0; axis < 3; axis++)
        {
            boxes[axis] = new BlockHitbox[RimCells + 1][];
            for (var place = 0; place < RimCells; place++)
                boxes[axis][place] = Piece(axis, Places[place].A, Places[place].B);
            boxes[axis][RimCells] =
            [
                Box(axis, 0f, 1f, 0f, 1f, HalfThickness),
                Box(axis, 0.5f - AxleHalf, 0.5f + AxleHalf, 0.5f - AxleHalf, 0.5f + AxleHalf, 0.5f),
            ];
        }
        return boxes;
    }

    // The part of the disc in the cell (a, b) of its hub: strips across b, each as long as the circle is at its middle
    private static BlockHitbox[] Piece(int axis, int a, int b)
    {
        // A cell straight over, under or beside the hub lies along one direction only: strip across the other one
        if (a == 0) return Array.ConvertAll(Strips(b, a), s => Box(axis, s.Low, s.High, s.From, s.To, HalfThickness));
        return Array.ConvertAll(Strips(a, b), s => Box(axis, s.From, s.To, s.Low, s.High, HalfThickness));
    }

    // Strips of the cell `along` (-1 or 1) out from the hub, laid across the cell `across`, all in cell-local blocks
    private static (float From, float To, float Low, float High)[] Strips(int along, int across)
    {
        var strips = new List<(float, float, float, float)>();
        for (var low = 0f; low < 1f; low += StripWidth)
        {
            var middle = across + low + StripWidth * 0.5f - 0.5f;
            var reach = MathF.Sqrt(MathF.Max(0f, Radius * Radius - middle * middle)) - 0.5f;
            if (reach <= 0f) continue;
            strips.Add(along > 0 ? (0f, reach, low, low + StripWidth) : (1f - reach, 1f, low, low + StripWidth));
        }
        return strips.ToArray();
    }

    // A box given across the axis and by its half depth along it
    private static BlockHitbox Box(int axis, float a0, float a1, float b0, float b1, float halfDepth)
    {
        float c0 = 0.5f - halfDepth, c1 = 0.5f + halfDepth;
        return axis switch
        {
            0 => new BlockHitbox(new(c0, a0, b0), new(c1, a1, b1)),
            1 => new BlockHitbox(new(a0, c0, b0), new(a1, c1, b1)),
            _ => new BlockHitbox(new(a0, b0, c0), new(a1, b1, c1)),
        };
    }
}
