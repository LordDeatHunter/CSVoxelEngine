using System;
using System.Collections.Generic;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.WorldGen.Structures.Rooms;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// One accepted dungeon of kind <see cref="Spec"/>: its room <see cref="Layout"/> centered on column
/// (<see cref="CenterX"/>, <see cref="CenterZ"/>) with its row 0 (the bottom floor's floor) at world <see cref="FloorY"/>,
/// reached through its <see cref="Shaft"/> (shaft access) or its <see cref="Tunnels"/> (adit access, the entry tunnel first,
/// then a hidden back exit). Immutable.
/// </summary>
public sealed record DungeonSite(
    DungeonSpec Spec,
    int CenterX,
    int CenterZ,
    int FloorY,
    RoomLayout Layout,
    ShaftOpening? Shaft,
    IReadOnlyList<AditTunnel> Tunnels)
{
    /// <summary>The column of its way in: the shaft, or the mouth of its entry tunnel.</summary>
    public (int X, int Z) WayIn => Shaft is { } shaft ? (shaft.X, shaft.Z)
        : (Tunnels[0].WallX + Tunnels[0].DirX * Tunnels[0].Length, Tunnels[0].WallZ + Tunnels[0].DirZ * Tunnels[0].Length);

    /// <summary>The top floor's ceiling row, the shaft's bottom.</summary>
    public int CeilingY => FloorY + Layout.Height - 1;

    /// <summary>The bounds of every cell it writes, inclusive.</summary>
    public int MinX { get; } = Bound(CenterX + Layout.MinX, Shaft, Tunnels, s => s.X - s.Access.Entrance.Half, t => t.MinX, Math.Min);

    /// <inheritdoc cref="MinX"/>
    public int MaxX { get; } = Bound(CenterX + Layout.MaxX, Shaft, Tunnels, s => s.X + s.Access.Entrance.Half, t => t.MaxX, Math.Max);

    /// <inheritdoc cref="MinX"/>
    public int MinZ { get; } = Bound(CenterZ + Layout.MinZ, Shaft, Tunnels, s => s.Z - s.Access.Entrance.Half, t => t.MinZ, Math.Min);

    /// <inheritdoc cref="MinX"/>
    public int MaxZ { get; } = Bound(CenterZ + Layout.MaxZ, Shaft, Tunnels, s => s.Z + s.Access.Entrance.Half, t => t.MaxZ, Math.Max);

    /// <inheritdoc cref="MinX"/>
    public int BottomY => FloorY;

    /// <inheritdoc cref="MinX"/>
    public int TopY { get; } = Math.Max(Math.Max(FloorY + Layout.Height - 1, Shaft?.TopY ?? int.MinValue),
        Bound(int.MinValue, null, Tunnels, _ => 0, t => t.TopY, Math.Max));

    private static int Bound(int layout, ShaftOpening? shaft, IReadOnlyList<AditTunnel> tunnels, Func<ShaftOpening, int> ofShaft,
        Func<AditTunnel, int> ofTunnel, Func<int, int, int> pick)
    {
        var v = layout;
        if (shaft != null) v = pick(v, ofShaft(shaft));
        foreach (var t in tunnels) v = pick(v, ofTunnel(t));
        return v;
    }
}
