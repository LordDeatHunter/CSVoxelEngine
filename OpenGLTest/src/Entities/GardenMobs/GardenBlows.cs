namespace VoxelEngine.Entities.GardenMobs;

/// <summary>What each kind of ground mark does to somebody it catches: its damage, how it can be blocked (what comes out
/// of the floor or off the ceiling goes past a shield, the stag's own antlers and hooves do not) and how it throws them.
/// Tuned beside each other for the magmasteel kit.</summary>
internal static class GardenBlows
{
    /// <summary>The blow of <paramref name="kind"/>: its damage, its kind, and the speed and lift it throws with.</summary>
    public static (int Damage, HitKind Kind, float Speed, float Lift) Of(GardenMarkKind kind) => kind switch
    {
        GardenMarkKind.RootWhip => (62, HitKind.Area, 5f, 7f),
        GardenMarkKind.RootSpoke => (62, HitKind.Area, 5f, 7f),
        GardenMarkKind.VineSweep => (56, HitKind.Area, 9f, 5f),
        GardenMarkKind.ThornSeed => (50, HitKind.Area, 5f, 3f),
        GardenMarkKind.ThornPatch => (36, HitKind.Area, 2f, 2f),
        GardenMarkKind.Slam => (78, HitKind.Area, 11f, 6f),
        GardenMarkKind.Shockwave => (58, HitKind.Area, 7f, 6f),
        GardenMarkKind.Boulder => (72, HitKind.Area, 6f, 4f),
        GardenMarkKind.Charge => (84, HitKind.Heavy, 15f, 8f),
        GardenMarkKind.AntlerSweep => (70, HitKind.Heavy, 12f, 6f),
        _ => (66, HitKind.Heavy, 14f, 6f),
    };
}
