using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Simulation.Maps;

/// <summary>
/// The places of one <see cref="MapPlace"/> kind a player has marked on their map with a map item
/// (<see cref="UI.InventoryPanel.Inventory.MarksOf"/>), GL-free: each place's column, in the order they were marked (a
/// battle tower's center, a volcano's axis). Saved in <c>player.json</c> as [x, z] pairs (<see cref="ToColumns"/>,
/// <see cref="ReplaceColumns"/>) and carried in the inventory snapshot, so a client draws its server player's marks. A tower
/// whose king falls is forgotten (<see cref="PlaceMarking.ForgetConquered"/>); a volcano stays, its boss can be summoned
/// again.
/// </summary>
public sealed class PlaceMarks : VersionedSet<(int X, int Z)>
{
    /// <summary>The marked places' columns, oldest first.</summary>
    public IReadOnlyList<(int X, int Z)> Places => Items;

    public bool Contains(int x, int z) => Contains((x, z));

    /// <summary>Marks the place at column (x, z); false when it was marked already.</summary>
    public bool Add(int x, int z) => Add((x, z));

    /// <summary>Forgets the place at column (x, z); false when it was not marked.</summary>
    public bool Remove(int x, int z) => Remove((x, z));

    /// <summary>The marks as their saved form, [x, z] pairs oldest first.</summary>
    public List<int[]> ToColumns() => Items.Select(p => new[] { p.X, p.Z }).ToList();

    /// <summary>Replaces the marks with a saved list (<see cref="ToColumns"/>); null (a save from before these marks) is
    /// none, and an entry that is not an [x, z] pair is skipped.</summary>
    public void ReplaceColumns(IEnumerable<int[]?>? columns) =>
        Replace((columns ?? []).Where(c => c is { Length: 2 }).Select(c => (c![0], c[1])));
}
