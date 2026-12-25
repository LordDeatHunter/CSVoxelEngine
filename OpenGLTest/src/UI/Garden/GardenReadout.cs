namespace VoxelEngine.UI.Garden;

/// <summary>What the garden strip says: the floor the player is on, the keys on that floor's ring and its rooms finished
/// of all (0 of 0 on the boss's floor, which has none).</summary>
public readonly record struct GardenReadout(int Floor, int Keys, int Finished, int Total);
