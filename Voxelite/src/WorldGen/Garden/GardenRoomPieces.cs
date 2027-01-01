using System;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// What stands on the turf of the rooms with a plain purpose, GL-free and pure: the pedestal under a key room's small key
/// with a chest beyond it, the treasury's great chest before a fallen root, between lights and flowers, and a rest room's place to sit, two roots lying either side of a glowing mushroom among flowers.
/// All of it stands clear of the doorways' lanes, and beside the middle a body can always stand.
/// </summary>
internal static class GardenRoomPieces
{
    // Columns from a room's middle to the chest and to the benches
    private const int Reach = 2;

    /// <summary>The furniture in the row over the floor of <paramref name="space"/> at local (<paramref name="u"/>,
    /// <paramref name="v"/>); false where there is none.</summary>
    internal static bool TryCell(GardenSite site, GardenSpace space, int u, int v, out int cell)
    {
        cell = BlockType.Air;
        int du = u - space.Box.CenterU, dv = v - space.Box.CenterV;
        if (Math.Max(Math.Abs(du), Math.Abs(dv)) > Reach) return false;
        if (space.Kind == GardenSpaceKind.Treasury) return TryTreasury(site, space, du, dv, out cell);
        return space.Purpose switch
        {
            GardenRoomPurpose.Key => TryKeyRoom(site, space, du, dv, out cell),
            GardenRoomPurpose.Rest => TryRestRoom(site, space, du, dv, out cell),
            _ => false,
        };
    }

    private static bool TryKeyRoom(GardenSite site, GardenSpace space, int du, int dv, out int cell)
    {
        cell = GardenPalette.KeyPedestal;
        if (du == 0 && dv == 0) return true;
        var (inU, inV) = WayIn(site.Layout, space);
        if ((du, dv) != ChestAt(site.Layout, space, inU, inV)) return false;
        cell = GardenDressing.Turned(site, GardenPalette.Chest, -inU, -inV);
        return true;
    }

    // The chest in the middle looks at whoever comes in; the root lies behind it
    private static bool TryTreasury(GardenSite site, GardenSpace space, int du, int dv, out int cell)
    {
        var (inU, inV) = WayIn(site.Layout, space);
        int along = du * inU + dv * inV, across = dv * inU - du * inV;
        cell = BlockType.Air;
        if (Math.Abs(along) > 1 || Math.Abs(across) > 1) return false;
        cell = (along, across) switch
        {
            (0, 0) => GardenDressing.Turned(site, GardenPalette.TreasuryChest, -inU, -inV),
            (0, _) => GardenPalette.HoneyMushroom,
            (1, _) => GardenRelief.LyingRoot(site, along: inU == 0),
            (_, 0) => BlockType.Air,
            _ => GardenPalette.Flowers[across + 1],
        };
        return true;
    }

    // Beyond the pedestal as one walks in, or where a doorway wants that spot, to its side
    private static (int Du, int Dv) ChestAt(GardenLayout layout, GardenSpace space, int inU, int inV)
    {
        ReadOnlySpan<(int Along, int Across)> spots = [(Reach, 0), (0, Reach), (0, -Reach), (Reach, Reach), (Reach, -Reach)];
        foreach (var (along, across) in spots)
        {
            int du = inU * along - inV * across, dv = inV * along + inU * across;
            if (!GardenDressing.IsDoorLane(layout, space, space.Box.CenterU + du, space.Box.CenterV + dv, margin: 0))
                return (du, dv);
        }
        return (inV * Reach - inU * Reach, -inU * Reach - inV * Reach);
    }

    // The local direction of a body coming in by the room's own doorway
    private static (int Du, int Dv) WayIn(GardenLayout layout, GardenSpace space)
    {
        foreach (var link in layout.LinkArray)
            if (link.B == space.Index) return link.Facing;
        return (1, 0);
    }

    private static bool TryRestRoom(GardenSite site, GardenSpace space, int du, int dv, out int cell)
    {
        cell = GardenPalette.HoneyMushroom;
        if (du == 0 && dv == 0) return true;
        if (Math.Abs(du) + Math.Abs(dv) == 1)
        {
            var hash = GardenDressing.Hash(site, space.Box.CenterU, space.FloorY, space.Box.CenterV, 0);
            cell = GardenPalette.Flowers[(int)((hash >> (du + 2 * dv + 2)) & 3)];
            return true;
        }
        if (Math.Abs(du) != Reach || Math.Abs(dv) > 1) return false;
        // A bench is whole or not there
        for (var along = -1; along <= 1; along++)
            if (GardenDressing.IsDoorLane(site.Layout, space, space.Box.CenterU + du, space.Box.CenterV + along, margin: 0)) return false;
        cell = GardenRelief.LyingRoot(site, along: false);
        return true;
    }
}
