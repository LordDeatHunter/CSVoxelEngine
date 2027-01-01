using System;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.WorldGen.Structures.Rooms;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// One accepted dungeon of kind <see cref="Spec"/>: its room <see cref="Layout"/> centered on column
/// (<see cref="CenterX"/>, <see cref="CenterZ"/>) with its row 0 (the bottom floor's floor) at world <see cref="FloorY"/>,
/// reached through its <see cref="Shaft"/> (shaft access) or its <see cref="Tunnel"/> (adit access). Immutable.
/// </summary>
public sealed record DungeonSite(
    DungeonSpec Spec,
    int CenterX,
    int CenterZ,
    int FloorY,
    RoomLayout Layout,
    ShaftOpening? Shaft,
    AditTunnel? Tunnel)
{
    /// <summary>The column of its way in: the shaft, or the mouth of its tunnel.</summary>
    public (int X, int Z) WayIn => Shaft is { } shaft ? (shaft.X, shaft.Z)
        : (Tunnel!.WallX + Tunnel.DirX * Tunnel.Length, Tunnel.WallZ + Tunnel.DirZ * Tunnel.Length);

    /// <summary>The top floor's ceiling row, the shaft's bottom.</summary>
    public int CeilingY => FloorY + Layout.Height - 1;

    /// <summary>The bounds of every cell it writes, inclusive.</summary>
    public int MinX { get; } = Bound(CenterX + Layout.MinX, Shaft, Tunnel, s => s.X - s.Access.Entrance.Half, t => t.MinX, Math.Min);

    /// <inheritdoc cref="MinX"/>
    public int MaxX { get; } = Bound(CenterX + Layout.MaxX, Shaft, Tunnel, s => s.X + s.Access.Entrance.Half, t => t.MaxX, Math.Max);

    /// <inheritdoc cref="MinX"/>
    public int MinZ { get; } = Bound(CenterZ + Layout.MinZ, Shaft, Tunnel, s => s.Z - s.Access.Entrance.Half, t => t.MinZ, Math.Min);

    /// <inheritdoc cref="MinX"/>
    public int MaxZ { get; } = Bound(CenterZ + Layout.MaxZ, Shaft, Tunnel, s => s.Z + s.Access.Entrance.Half, t => t.MaxZ, Math.Max);

    /// <inheritdoc cref="MinX"/>
    public int BottomY => FloorY;

    /// <inheritdoc cref="MinX"/>
    public int TopY { get; } = Math.Max(Math.Max(FloorY + Layout.Height - 1, Shaft?.TopY ?? int.MinValue),
        Tunnel?.TopY ?? int.MinValue);

    private static int Bound(int layout, ShaftOpening? shaft, AditTunnel? tunnel, Func<ShaftOpening, int> ofShaft,
        Func<AditTunnel, int> ofTunnel, Func<int, int, int> pick)
    {
        var v = layout;
        if (shaft != null) v = pick(v, ofShaft(shaft));
        if (tunnel != null) v = pick(v, ofTunnel(tunnel));
        return v;
    }
}
