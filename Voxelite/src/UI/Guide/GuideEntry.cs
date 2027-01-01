using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// One thing the Field Guide can list. <paramref name="Id"/> is the block or item it stands for (a multiblock's anchor),
/// 0 for a creature, whose kind is <paramref name="Creature"/>; <paramref name="Pattern"/> is a multiblock's build.
/// </summary>
public sealed record GuideEntry(GuideSection Section, string Name, ushort Id, EntityType? Creature = null,
    MultiblockPattern? Pattern = null)
{
    /// <summary>The key the Codex Arcana studies the thing under (<see cref="ArcanaThings"/>).</summary>
    public string? Thing => Creature != null ? ArcanaThings.Mob(Creature.Name) : ArcanaThings.Of(Id);

    /// <summary>Whether the player knows it: a block or item once obtained, a creature once hit, a multiblock once every
    /// block it is built of was obtained, and any of them once studied with the Codex Arcana (<c>ScanDiscovery</c>).</summary>
    public bool IsKnownTo(Inventory inventory) => Section switch
    {
        GuideSection.Creatures => inventory.Creatures.Contains(Creature!.Name),
        GuideSection.Multiblocks => inventory.Knows(Id) || Pattern!.Materials.All(material => inventory.Knows(material.Id)),
        _ => inventory.Knows(Id),
    };
}
