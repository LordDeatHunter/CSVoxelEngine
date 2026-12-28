namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>What a raptor does in its pack's hunt (<c>Simulation.Dinosaurs.RaptorPacks</c>).</summary>
public enum PackRole : byte
{
    /// <summary>No pack is left round it: it runs from everybody.</summary>
    Alone,

    /// <summary>It stands where the prey looks, and calls.</summary>
    Hold,

    /// <summary>It waits round to the prey's side or back.</summary>
    Flank,

    /// <summary>It is its turn to leap.</summary>
    Leap,
}

/// <summary>A raptor's part in the hunt: its <paramref name="Role"/>, where on the ring round the prey it belongs
/// (<paramref name="Bearing"/>, the angle about the prey from +X toward +Z), and whether the hunt is in the
/// <paramref name="Open"/>, at a run, rather than still a stalk.</summary>
public readonly record struct PackOrder(PackRole Role, float Bearing = 0f, bool Open = false);
