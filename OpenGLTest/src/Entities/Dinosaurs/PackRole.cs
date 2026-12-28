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
