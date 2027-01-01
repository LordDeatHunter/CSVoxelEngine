namespace VoxelEngine.Simulation.Dungeons;

/// <summary>One discovered dungeon on a player's map: its kind (<c>DungeonSpec.Name</c>) and the column of its way in.</summary>
public readonly record struct DungeonMark(string Dungeon, int X, int Z);

/// <summary>
/// The dungeons one player has discovered by coming near them (<see cref="UI.InventoryPanel.Inventory.DungeonMarks"/>,
/// <see cref="DungeonDiscovery"/>): only kinds that name a map icon, the places that must be conquered. Saved in
/// <c>player.json</c> and carried in the inventory snapshot, so a client draws its server player's marks. GL-free.
/// </summary>
public sealed class DungeonMarks : VersionedSet<DungeonMark>;
