using System;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// One room of a pyramid's dungeon (<see cref="PyramidLayout"/>): its kind, level and grid cell, its open interior in the
/// pyramid's local frame (<see cref="U0"/>..<see cref="U1"/> by <see cref="V0"/>..<see cref="V1"/>, air from
/// <c>FloorY + 1</c> to <c>FloorY + Height</c>; the walls, floor and ceiling round it are the pyramid's own mass), and the
/// direction a body walks through it (<see cref="Axis"/>), in which the room's dressing is authored: <c>a</c> runs along it
/// from the wall it is entered by, <c>b</c> across it (<see cref="ToRoom"/>).
/// </summary>
public sealed class PyramidRoom
{
    internal PyramidRoom(int index, PyramidRoomKind kind, int level, int gridI, int gridJ, int centerU, int centerV,
        int halfLength, int halfWidth, int axis, int floorY, int height)
    {
        Index = index;
        Kind = kind;
        Level = level;
        GridI = gridI;
        GridJ = gridJ;
        Axis = axis;
        FloorY = floorY;
        Height = height;
        var alongU = axis < 2;
        var hu = alongU ? halfLength : halfWidth;
        var hv = alongU ? halfWidth : halfLength;
        U0 = centerU - hu;
        U1 = centerU + hu;
        V0 = centerV - hv;
        V1 = centerV + hv;
    }

    public int Index { get; }
    public PyramidRoomKind Kind { get; }

    /// <summary>The level: -1 the crypt under the ground, 0 the ground floor, up to <see cref="PyramidConfig.UpperLevels"/> - 1.</summary>
    public int Level { get; }

    /// <summary>The grid cell (row along u from the entrance, column along v), or -1 for the crypt's rooms.</summary>
    public int GridI { get; }
    public int GridJ { get; }

    /// <summary>The interior's bounds in the local frame, inclusive.</summary>
    public int U0 { get; }
    public int U1 { get; }
    public int V0 { get; }
    public int V1 { get; }

    /// <summary>The floor's row (world y); the air starts one above.</summary>
    public int FloorY { get; }

    /// <summary>Rows of air over the floor.</summary>
    public int Height { get; }

    /// <summary>The way a body walks through it: 0 +u, 1 -u, 2 +v, 3 -v.</summary>
    public int Axis { get; }

    /// <summary>Whether the room lies on the one way from the entrance to the burial chamber.</summary>
    public bool OnMainPath { get; internal set; }

    /// <summary>Which walls hold a doorway, by side bit (<see cref="SideBit"/>).</summary>
    public int DoorSides { get; internal set; }

    public int CenterU => (U0 + U1) / 2;
    public int CenterV => (V0 + V1) / 2;

    /// <summary>The room's length along its axis and its width across.</summary>
    public int Length => Axis < 2 ? U1 - U0 + 1 : V1 - V0 + 1;
    public int Width => Axis < 2 ? V1 - V0 + 1 : U1 - U0 + 1;

    /// <summary>The ceiling's row.</summary>
    public int CeilingY => FloorY + Height + 1;

    /// <summary>The side bit of a local direction: -u 1, +u 2, -v 4, +v 8.</summary>
    public static int SideBit(int du, int dv) => du < 0 ? 1 : du > 0 ? 2 : dv < 0 ? 4 : 8;

    /// <summary>Whether local column (u, v) lies inside the interior.</summary>
    public bool Covers(int u, int v) => u >= U0 && u <= U1 && v >= V0 && v <= V1;

    /// <summary>Whether local column (u, v) lies inside the interior or its one-thick shell.</summary>
    public bool CoversWithWalls(int u, int v) => u >= U0 - 1 && u <= U1 + 1 && v >= V0 - 1 && v <= V1 + 1;

    /// <summary>The room's own (a, b) of local column (u, v): a along the axis from the entered wall, b across.</summary>
    public (int A, int B) ToRoom(int u, int v) => Axis switch
    {
        0 => (u - U0, v - V0),
        1 => (U1 - u, V1 - v),
        2 => (v - V0, U1 - u),
        _ => (V1 - v, u - U0),
    };

    /// <summary>The local column of the room's own (a, b).</summary>
    public (int U, int V) FromRoom(int a, int b) => Axis switch
    {
        0 => (U0 + a, V0 + b),
        1 => (U1 - a, V1 - b),
        2 => (U1 - b, V0 + a),
        _ => (U0 + b, V1 - a),
    };

    /// <summary>The local direction of the room's +a.</summary>
    public (int DU, int DV) Forward => Axis switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) };

    /// <summary>Whether the wall on the room's side of local direction (du, dv) holds a doorway.</summary>
    public bool HasDoor(int du, int dv) => (DoorSides & SideBit(du, dv)) != 0;

    /// <summary>The room's side walls, in its own frame: whether the wall at b = -1 (left) and b = Width (right) hold a door.</summary>
    public (bool Left, bool Right) SideDoors
    {
        get
        {
            // The local direction of the room's -b
            var (lu, lv) = FromRoom(0, -1);
            var (ou, ov) = FromRoom(0, 0);
            var du = Math.Sign(lu - ou);
            var dv = Math.Sign(lv - ov);
            return (HasDoor(du, dv), HasDoor(-du, -dv));
        }
    }

    /// <summary>Whether the far wall (a = Length) holds a door.</summary>
    public bool HasFarDoor
    {
        get
        {
            var (fu, fv) = Forward;
            return HasDoor(fu, fv);
        }
    }

    /// <summary>Whether the near wall (a = -1) holds a door.</summary>
    public bool HasNearDoor
    {
        get
        {
            var (fu, fv) = Forward;
            return HasDoor(-fu, -fv);
        }
    }
}
