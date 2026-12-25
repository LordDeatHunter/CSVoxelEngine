using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// Every statue of a garden, a pure function of its site: the one place a room's statues are added, for the cells
/// (<see cref="GardenCells"/> asks <see cref="TryCell"/>) and for the world's <see cref="Simulation.Garden.GardenStatues"/>
/// alike, so a client carves the same ones as its server. A quiet room holds one, watching its doorway. A puzzle's room
/// adds those its puzzle lays (<see cref="HoldingStatues.Statues"/>, <see cref="WatchingStatues.Statues"/>).
/// </summary>
public sealed class GardenStatuePlan
{
    // How high over the floor a quiet statue looks for whoever comes in
    private const float DoorGazeHeight = 1.6f;

    private const ulong RestSalt = 0x475354UL;

    private readonly Dictionary<(int U, int Y, int V), ushort> _cells = [];

    internal GardenStatuePlan(GardenSite site)
    {
        var spots = new List<GardenStatueSpot>();
        foreach (var space in site.Layout.Spaces)
            if (space.Purpose == GardenRoomPurpose.Rest)
                spots.Add(Quiet(site, space));
        Spots = spots;
        foreach (var spot in spots)
        {
            _cells[(spot.U, spot.Y, spot.V)] = GardenPalette.StatueOf(spot.Sign);
            _cells[(spot.U, spot.Y + 1, spot.V)] = GardenPalette.StatueUpper;
        }
    }

    public IReadOnlyList<GardenStatueSpot> Spots { get; }

    /// <summary>The block a statue puts into the local cell, false where none stands.</summary>
    internal bool TryCell(int u, int y, int v, out ushort block) => _cells.TryGetValue((u, y, v), out block);

    private static GardenStatueSpot Quiet(GardenSite site, GardenSpace room)
    {
        var (columns, yaw) = StatueRow.Find(site.Layout, room, 1, SplitMix64.Mix(site.Hash + RestSalt + (ulong)room.Index));
        var (u, v) = columns[0];
        var (doorU, doorV) = site.Layout.LinksOf(room.Index).First().ColumnAt(0, 0);
        var (headYaw, headPitch) = StatueBody.LookAt(new Vector3(u, room.FloorY + 1, v), yaw,
            new Vector3(doorU, room.FloorY + 1 + DoorGazeHeight, doorV));
        return new GardenStatueSpot(u, v, room.FloorY + 1, yaw,
            MathUtils.Clamp(headYaw, -StatueBody.MaxHeadYaw, StatueBody.MaxHeadYaw), headPitch);
    }
}
