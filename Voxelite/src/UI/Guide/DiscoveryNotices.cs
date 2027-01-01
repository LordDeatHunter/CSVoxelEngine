using System.Collections.Generic;
using System.Linq;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// The short line that tells a player something new entered their Field Guide, however it came: picked up, mined, crafted,
/// taken, granted, studied with the Codex Arcana or, for a creature, hit. It watches the player's own sets, so it says the
/// same in singleplayer and on a
/// client, whose sets the server's snapshots fill. What was known when the world opened (or the first snapshot arrived)
/// is no news. GL-free.
/// </summary>
internal sealed class DiscoveryNotices
{
    private readonly HashSet<GuideEntry> _known = [];
    private bool _primed;
    private bool _snapshotSeen;
    private int _knownCount;
    private int _creatureVersion;

    /// <summary>A server's snapshot replaced the inventory; the first one is what the player already knew.</summary>
    internal void SnapshotArrived(Inventory inventory)
    {
        if (_snapshotSeen) return;
        _snapshotSeen = true;
        TakeFresh(inventory);
        _primed = true;
    }

    /// <summary>The line for what became known since the last call, or null when nothing did.</summary>
    internal string? Update(Inventory inventory)
    {
        if (_primed && inventory.KnownCount == _knownCount && inventory.Creatures.Version == _creatureVersion) return null;
        var fresh = TakeFresh(inventory);
        if (!_primed)
        {
            _primed = true;
            return null;
        }
        return Line(fresh);
    }

    private List<GuideEntry> TakeFresh(Inventory inventory)
    {
        _knownCount = inventory.KnownCount;
        _creatureVersion = inventory.Creatures.Version;
        return GuideCatalog.Sections.SelectMany(GuideCatalog.Of).Where(e => e.IsKnownTo(inventory) && _known.Add(e)).ToList();
    }

    // "New: Stone", "New: Stone and 2 more", "New creature: Deer", and the structure a block was the last piece of
    private static string? Line(List<GuideEntry> fresh)
    {
        if (fresh.Find(e => e.Pattern != null) is { } structure) return $"New structure to build: {structure.Name}";
        if (fresh.Find(e => e.Creature != null) is { } creature) return $"New creature: {creature.Name}";
        return fresh.Count switch
        {
            0 => null,
            1 => $"New: {fresh[0].Name}",
            _ => $"New: {fresh[0].Name} and {fresh.Count - 1} more",
        };
    }
}
