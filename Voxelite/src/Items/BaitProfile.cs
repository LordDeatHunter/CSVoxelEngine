namespace VoxelEngine.Items;

/// <summary>
/// What an item does on a fishing rod's hook (an item's <c>bait</c>): <see cref="Range"/> multiplies how far a cast lure
/// draws fish from, <see cref="Bite"/> how readily a fish at the lure bites (<see cref="Simulation.Fishing.FishingLure"/>).
/// </summary>
public sealed record BaitProfile(float Range, float Bite);
