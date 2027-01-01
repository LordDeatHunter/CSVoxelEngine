namespace VoxelEngine.Content.Models;

/// <summary>How a flying projectile's drawn copy turns (an item's <c>throwModel.flight</c>).</summary>
public enum ThrowFlight
{
    /// <summary>Spins about the vertical, as a thrown stone or sprite does.</summary>
    Spin,

    /// <summary>Flies point first along its velocity (a javelin, an ember shard).</summary>
    Point,

    /// <summary>Tumbles end over end in the vertical plane it flies in (a thrown bone).</summary>
    Tumble,
}
