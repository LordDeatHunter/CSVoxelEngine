using Voxelite.Magic.Arcana;

namespace Voxelite.UI.OrbTable;

/// <summary>One well of the orb table screen's shelf: an orb item, how many, and a partly filled one's inventory instance
/// (0 for a plain stack) and gas.</summary>
public readonly record struct OrbTableStack(ushort Id, int Count, int InstanceId = 0, OrbFillComponent Fill = default);
