using System;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.WorldGen.Structures.Rooms;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// One accepted dungeon of kind <see cref="Spec"/>: its room <see cref="Layout"/> centered on column
/// (<see cref="CenterX"/>, <see cref="CenterZ"/>) with its row 0 (the bottom floor's floor) at world <see cref="FloorY"/>, and
/// its shaft at column (<see cref="ShaftX"/>, <see cref="ShaftZ"/>), over the top floor's first room, rising from that room's
/// ceiling to the ground at <see cref="GroundY"/>, where the entrance stands turned <see cref="EntranceTurns"/>. The rope
/// hangs from the entrance's anchor down to <see cref="RopeBottomY"/>, the lowest open cell of the room under the shaft.
/// Immutable.
/// </summary>
public sealed record DungeonSite(
    DungeonSpec Spec,
    int CenterX,
    int CenterZ,
    int FloorY,
    int ShaftX,
    int ShaftZ,
    int GroundY,
    int EntranceTurns,
    int RopeBottomY,
    RoomLayout Layout)
{
    /// <summary>The top floor's ceiling row, the shaft's bottom.</summary>
    public int CeilingY => FloorY + Layout.Height - 1;

    /// <summary>The world row of the entrance's layer 0: its ground layer stands one row over the ground.</summary>
    public int EntranceY => GroundY + 1 - Spec.Entrance.GroundLayer;

    /// <summary>The entrance's anchor row, the solid cell the rope hangs from.</summary>
    public int AnchorY => EntranceY + Spec.EntranceAnchor;

    /// <summary>The bounds of every cell it writes, inclusive.</summary>
    public int MinX => Math.Min(CenterX + Layout.MinX, ShaftX - Spec.Entrance.Half);

    /// <inheritdoc cref="MinX"/>
    public int MaxX => Math.Max(CenterX + Layout.MaxX, ShaftX + Spec.Entrance.Half);

    /// <inheritdoc cref="MinX"/>
    public int MinZ => Math.Min(CenterZ + Layout.MinZ, ShaftZ - Spec.Entrance.Half);

    /// <inheritdoc cref="MinX"/>
    public int MaxZ => Math.Max(CenterZ + Layout.MaxZ, ShaftZ + Spec.Entrance.Half);

    /// <inheritdoc cref="MinX"/>
    public int BottomY => FloorY;

    /// <inheritdoc cref="MinX"/>
    public int TopY => EntranceY + Spec.Entrance.Height - 1;
}
