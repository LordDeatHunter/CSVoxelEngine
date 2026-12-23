using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// Stack component of a partly filled orb (<see cref="OrbItem.PartialItemName"/>): the aspect of the gas in it and how
/// many units. The orb's tier is its item's. The default is an orb with nothing in it yet. Saved as
/// <c>ToolData.Orb</c>.
/// </summary>
/// <param name="Aspect">The gas's aspect, or null while empty.</param>
/// <param name="Amount">Units of gas, 0..<see cref="OrbItem.Capacity"/>.</param>
public readonly record struct OrbFillComponent(ArcanaAspect? Aspect, int Amount);
