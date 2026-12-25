using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>One room mob a garden boss calls into its hall (<see cref="GardenAdds.TryCall"/>).</summary>
/// <param name="Kind">Its entity name.</param>
/// <param name="Feet">Where its feet come in.</param>
/// <param name="HomeHeight">The body-center height a drift spore keeps to; null for the one it comes in at.</param>
/// <param name="Launch">The velocity a drift spore is thrown out with; zero for one that just appears.</param>
internal readonly record struct GardenCall(string Kind, Vector3 Feet, float? HomeHeight = null, Vector3 Launch = default);
