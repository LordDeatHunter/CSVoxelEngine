namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>A raptor's part in the hunt: its <paramref name="Role"/>, where on the ring round the prey it belongs
/// (<paramref name="Bearing"/>, the angle about the prey from +X toward +Z), and whether the hunt is in the
/// <paramref name="Open"/>, at a run, rather than still a stalk.</summary>
public readonly record struct PackOrder(PackRole Role, float Bearing = 0f, bool Open = false);
