namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// The battle towers one player has marked on their map with a tower map (<see cref="UI.InventoryPanel.Inventory.TowerMarks"/>),
/// GL-free: each tower's center column, in the order they were marked. Saved in <c>player.json</c> and carried in the
/// inventory snapshot, so a client draws its server player's marks. A tower whose king falls is forgotten
/// (<see cref="Remove"/>, called for every player when <see cref="TowerManager.BossDefeated"/> fires).
/// </summary>
public sealed class TowerMarks : VersionedSet<(int X, int Z)>
{
    /// <summary>The marked towers' center columns, oldest first.</summary>
    public System.Collections.Generic.IReadOnlyList<(int X, int Z)> Towers => Items;

    public bool Contains(int x, int z) => Contains((x, z));

    /// <summary>Marks the tower centered on (x, z); false when it was marked already.</summary>
    public bool Add(int x, int z) => Add((x, z));

    /// <summary>Forgets the tower centered on (x, z); false when it was not marked.</summary>
    public bool Remove(int x, int z) => Remove((x, z));
}
