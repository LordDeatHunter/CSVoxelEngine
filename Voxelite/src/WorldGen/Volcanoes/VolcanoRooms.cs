using System.Collections.Generic;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// What stands in the volcano dungeon's three halls, as data: every locked chest and every guard post, in the local
/// coordinates of <see cref="VolcanoLayout"/>. A floor is 0 the gate hall, 1 the foundry, 2 the vault; each holds one
/// encounter (its posts) and its chests, whose loot tier is the floor (<see cref="WorldGenerationConfig.VolcanoChestTiers"/>
/// of them). The one chest that guarantees the boss's summoning item is the vault's, on its dais. Stairs, the waystone
/// court, the antechamber and the arena hold no post.
/// </summary>
internal static class VolcanoRooms
{
    /// <summary>How many halls hold an encounter.</summary>
    internal const int Floors = 3;

    /// <summary>A chest: its floor, local column, height over the floor's standing level and the local direction it faces.</summary>
    private readonly record struct ChestSpot(int Floor, int A, int B, int Rise, int FaceA, int FaceB, bool Heart = false);

    /// <summary>A guard post: its floor, local column and whether a caster stands there.</summary>
    private readonly record struct PostSpot(int Floor, int A, int B, bool Caster);

    private static readonly ChestSpot[] ChestSpots =
    [
        // The gate hall's armory
        new(0, 38, 15, 0, 0, -1), new(0, 42, 15, 0, 0, -1),
        // The foundry's slag store
        new(1, 32, -15, 0, 0, 1), new(1, 36, -15, 0, 0, 1),
        // The vault's two alcoves and the heart chest on its dais
        new(2, 35, 9, 0, 0, -1), new(2, 35, -9, 0, 0, 1), new(2, VaultDaisA, 0, 1, -1, 0, Heart: true)
    ];

    private static readonly PostSpot[] PostSpots =
    [
        // The guard room behind the ruined gate
        new(0, 38, -3, false), new(0, 42, 2, false),
        // The foundry: two knights between the casting pits, a caster before the balcony
        new(1, 31, -3, false), new(1, 29, 3, false), new(1, 18, 0, true),
        // The vault: two knights before the dais, a caster behind either colonnade
        new(2, 44, -2, false), new(2, 44, 2, false), new(2, 54, -5, true), new(2, 54, 5, true)
    ];

    /// <summary>The middle of the vault's dais, along the hall.</summary>
    internal const int VaultDaisA = 50;

    /// <summary>A floor's standing height.</summary>
    internal static int Level(VolcanoLayout layout, int floor) =>
        floor switch { 0 => layout.GateHall, 1 => layout.Foundry, _ => layout.Vault };

    /// <summary>Whether a chest stands at a local cell of a floor (<paramref name="rise"/> over its standing level).</summary>
    internal static bool IsChest(int floor, int a, int b, int rise)
    {
        foreach (var spot in ChestSpots)
            if (spot.Floor == floor && spot.A == a && spot.B == b && spot.Rise == rise) return true;
        return false;
    }

    /// <summary>Every chest of the site's halls, top down: its cell and state (its facing in bits 0-1 and its tier above
    /// them: the floor, plus <see cref="WorldGenerationConfig.VolcanoChestTiers"/> for the heart chest).</summary>
    internal static List<(int X, int Y, int Z, byte State)> Chests(VolcanoSite site)
    {
        var chests = new List<(int, int, int, byte)>();
        if (!site.Deep.Exists) return chests;
        var layout = VolcanoLayout.Of(site);
        foreach (var spot in ChestSpots)
        {
            var (dx, dz) = layout.ToWorld(spot.A, spot.B);
            var tier = spot.Floor + (spot.Heart ? WorldGenerationConfig.VolcanoChestTiers : 0);
            chests.Add((site.Deep.AxisX + dx, Level(layout, spot.Floor) + spot.Rise, site.Deep.AxisZ + dz,
                (byte)(layout.FaceOf(spot.FaceA, spot.FaceB) | ChestProfile.TierState(tier))));
        }
        return chests;
    }

    /// <summary>The guard posts of one floor: the cell each guard stands in and whether it is a caster.</summary>
    internal static List<(int X, int Y, int Z, bool Caster)> Posts(VolcanoSite site, int floor)
    {
        var posts = new List<(int, int, int, bool)>();
        if (!site.Deep.Exists) return posts;
        var layout = VolcanoLayout.Of(site);
        foreach (var spot in PostSpots)
        {
            if (spot.Floor != floor) continue;
            var (dx, dz) = layout.ToWorld(spot.A, spot.B);
            posts.Add((site.Deep.AxisX + dx, Level(layout, floor), site.Deep.AxisZ + dz, spot.Caster));
        }
        return posts;
    }
}
