namespace VoxelEngine.Entities.GardenMobs;

/// <summary>What each kind of ground mark does to somebody it catches: its damage, how it can be blocked (what comes out
/// of the floor or off the ceiling goes past a shield, the stag's own antlers and hooves do not) and how it throws them.
/// Armor takes its points off each blow flat, so what matters is how far one stands over the 58 points of the magmasteel
/// set: 12 to 68 of its wearer's 190 health, and 110 for the Old Bloom's whip, the one blow meant to take more than half
/// (<c>ZoneLadderTests</c>).</summary>
internal static class GardenBlows
{
    /// <summary>The blow of <paramref name="kind"/>: its damage, its kind, and the speed and lift it throws with.</summary>
    public static (int Damage, HitKind Kind, float Speed, float Lift) Of(GardenMarkKind kind) => kind switch
    {
        GardenMarkKind.RootWhip => (168, HitKind.Area, 5f, 7f),
        GardenMarkKind.RootSpoke => (84, HitKind.Area, 5f, 7f),
        GardenMarkKind.RootBarrage => (126, HitKind.Area, 5f, 7f),
        GardenMarkKind.VineSweep => (80, HitKind.Area, 9f, 5f),
        GardenMarkKind.ThornSeed => (80, HitKind.Area, 5f, 3f),
        GardenMarkKind.ThornPatch => (70, HitKind.Area, 2f, 2f),
        GardenMarkKind.Slam => (104, HitKind.Area, 11f, 6f),
        GardenMarkKind.Leap => (116, HitKind.Area, 12f, 7f),
        GardenMarkKind.Shockwave => (80, HitKind.Area, 7f, 6f),
        GardenMarkKind.Boulder => (96, HitKind.Area, 6f, 4f),
        GardenMarkKind.Charge => (120, HitKind.Heavy, 15f, 8f),
        GardenMarkKind.AntlerSweep => (94, HitKind.Heavy, 12f, 6f),
        _ => (90, HitKind.Heavy, 14f, 6f),
    };
}
