using System;
using System.Collections.Generic;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// The rails round a platform's floor and what stands on it: a chest at the end of the way, goods against the rail, benches,
/// beds of flowers. Never on a lane, and only where the floor is whole.
/// </summary>
internal static class PlatformGoods
{
    private static readonly ushort[] Stores = [Provisions, Crate, Pot, Provisions, Urn, Crate, Pot, ToolCrate];

    /// <summary>A rail on the edge cells of a rectangle, gone in places and open where a lane leaves it.</summary>
    internal static void Rail(PlatformKit kit, int u0, int u1, int v0, int v1, ushort rail, int row = 1)
    {
        for (var u = u0; u <= u1; u++)
        for (var v = v0; v <= v1; v++)
        {
            if (u != u0 && u != u1 && v != v0 && v != v1 || kit.IsLane(u, v)) continue;
            if (kit.RollAt(u, row, v) >= HangingPlatformConfig.RailGapShare) kit.Put(u, row, v, rail);
        }
    }

    /// <summary>Crates and pots against the rail, now and then one on another.</summary>
    internal static void Stow(PlatformKit kit, int count, int row = 1)
    {
        foreach (var (u, v) in Spots(kit, row, 3))
        {
            if (count-- <= 0) return;
            var store = Stores[(int)(kit.RollAt(u, row, v, 4) * Stores.Length)];
            PutStore(kit, u, row, v, store);
            if (store == Provisions || store == Crate)
                if (kit.RollAt(u, row, v, 5) < 0.35f && kit.IsOpen(u, row + 1, v))
                    PutStore(kit, u, row + 1, v, kit.RollAt(u, row, v, 6) < 0.5f ? Pot : Crate);
        }
    }

    /// <summary>A crate turned as it was dropped; pots and urns have no front.</summary>
    internal static void PutStore(PlatformKit kit, int u, int row, int v, ushort store) =>
        kit.Put(u, row, v, store, store == Provisions || store == Crate || store == ToolCrate ? (byte)(kit.RollAt(u, row, v, 7) * 4f) : (byte)0);

    /// <summary>One bench of stairs against the rail, its back to it.</summary>
    internal static void Bench(PlatformKit kit, ushort stairs)
    {
        foreach (var (u, v) in Spots(kit, 1, 8))
        {
            var (du, dv) = Inward(kit, u, v);
            kit.PutFacing(u, 1, v, stairs, -du, -dv);
            // A second seat beside it where there is room
            int su = u + dv, sv = v + du;
            if (kit.IsOpen(su, 1, sv) && !kit.IsLane(su, sv) && IsFloor(kit, su, 0, sv) && !kit.IsOpen(su - du, 1, sv - dv))
                kit.PutFacing(su, 1, sv, stairs, -du, -dv);
            return;
        }
    }

    /// <summary>A chest at the chance of <see cref="HangingPlatformConfig.ChestChance"/>, on the spot farthest from the way in
    /// that has room in front, looking at the floor.</summary>
    internal static bool Chest(PlatformKit kit, ushort chest, float chance = HangingPlatformConfig.ChestChance, int row = 1)
    {
        if (kit.Roll(8) >= chance) return false;
        (int U, int V)? best = null;
        var farthest = -1;
        foreach (var (u, v) in Spots(kit, row, 9))
        {
            var (frontU, frontV) = Inward(kit, u, v);
            if (!kit.IsOpen(u + frontU, row, v + frontV)) continue;
            var away = Math.Abs(u - kit.Site.WayU) + Math.Abs(v - kit.Site.WayV);
            if (away > farthest) (best, farthest) = ((u, v), away);
        }

        if (best is not { } spot) return false;
        var (du, dv) = Inward(kit, spot.U, spot.V);
        kit.PutFacing(spot.U, row, spot.V, Better(kit, chest), du, dv);
        // The floor stays free from its front to the middle
        kit.KeepLane(spot.U + du, spot.V + dv, Math.Sign(spot.U), Math.Sign(spot.V));
        return true;
    }

    /// <summary>The chest itself, or at <see cref="HangingPlatformConfig.HeirloomShare"/> the heirlooms'.</summary>
    internal static ushort Better(PlatformKit kit, ushort chest) => kit.Roll(9) < HangingPlatformConfig.HeirloomShare ? HeirloomChest : chest;

    /// <summary>A cell of turf let into the floor on <paramref name="row"/> over <paramref name="under"/>, with a plant on it.</summary>
    internal static void FlowerBed(PlatformKit kit, int u, int v, ushort under, int row = 0)
    {
        if (kit.IsLane(u, v) || !kit.IsOpen(u, row + 1, v)) return;
        kit.Put(u, row, v, Turf, 0, over: true);
        kit.Put(u, row - 1, v, under);
        var roll = kit.RollAt(u, row + 1, v, 10);
        if (roll < 0.9f) kit.Put(u, row + 1, v, kit.Frost ? FrostFern : roll < 0.4f ? Bush : roll < 0.65f ? Fern : Cornflower);
    }

    // The free cells beside something that stands on the floor already, in this platform's own order
    private static List<(int U, int V)> Spots(PlatformKit kit, int row, int salt)
    {
        var spots = new List<(int U, int V)>();
        for (var u = -kit.Site.HalfU; u <= kit.Site.HalfU; u++)
        for (var v = -kit.Site.HalfV; v <= kit.Site.HalfV; v++)
        {
            if (kit.IsLane(u, v) || !IsFloor(kit, u, row - 1, v) || !kit.IsOpen(u, row, v) || !kit.IsOpen(u, row + 1, v)) continue;
            if (kit.IsOpen(u + 1, row, v) && kit.IsOpen(u - 1, row, v) && kit.IsOpen(u, row, v + 1) && kit.IsOpen(u, row, v - 1)) continue;
            spots.Add((u, v));
        }

        spots.Sort((a, b) => kit.RollAt(a.U, row, a.V, salt).CompareTo(kit.RollAt(b.U, row, b.V, salt)));
        return spots;
    }

    private static bool IsFloor(PlatformKit kit, int u, int row, int v)
    {
        var block = kit.At(u, row, v);
        return block == Planks || block == Bricks || block == Tiles || block == Weathered || block == CarvedStone || block == CarvedWood;
    }

    // The step from a spot toward the middle of the floor
    private static (int U, int V) Inward(PlatformKit kit, int u, int v) =>
        Math.Abs(u) * kit.Site.HalfV >= Math.Abs(v) * kit.Site.HalfU && u != 0 ? (-Math.Sign(u), 0) : v != 0 ? (0, -Math.Sign(v)) : (1, 0);
}
