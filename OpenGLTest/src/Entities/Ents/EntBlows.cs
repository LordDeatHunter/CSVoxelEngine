using VoxelEngine.Entities.GardenMobs;

namespace VoxelEngine.Entities.Ents;

/// <summary>What each kind of ground mark a <see cref="ForestEnt"/> lays does to somebody it catches: its damage, how it can
/// be blocked (only the swung arm stops at a shield) and how it throws them. Its hardest stays under the Skeleton King's slam.</summary>
internal static class EntBlows
{
    /// <summary>The kinds of mark it lays.</summary>
    public static readonly GardenMarkKind[] Kinds =
        [GardenMarkKind.Slam, GardenMarkKind.AntlerSweep, GardenMarkKind.RootWhip, GardenMarkKind.RootSpoke, GardenMarkKind.Boulder,
         GardenMarkKind.Topple, GardenMarkKind.Shockwave];

    /// <summary>The blow of <paramref name="kind"/>: its damage, its kind, and the speed and lift it throws with.</summary>
    public static (int Damage, HitKind Kind, float Speed, float Lift) Of(GardenMarkKind kind) => kind switch
    {
        GardenMarkKind.Topple => (33, HitKind.Area, 8f, 7f),
        GardenMarkKind.Shockwave => (20, HitKind.Area, 4f, 6f),
        GardenMarkKind.Slam => (30, HitKind.Area, 10f, 6f),
        GardenMarkKind.AntlerSweep => (26, HitKind.Heavy, 12f, 5f),
        GardenMarkKind.RootWhip => (22, HitKind.Area, 3f, 8f),
        GardenMarkKind.RootSpoke => (22, HitKind.Area, 5f, 7f),
        _ => (22, HitKind.Area, 5f, 3f),
    };
}
