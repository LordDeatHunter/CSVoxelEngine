using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// The Codex Arcana's deeper texts (the <c>lore</c> field of a block's, an item's or an entity's JSON), GL-free: a thing's
/// text opens once the thing was studied, and at once for one that carries no aspects, since there is nothing to study it
/// by. The Field Guide itself never shows one.
/// </summary>
public static class GuideLore
{
    /// <summary>The deeper text written for <paramref name="entry"/>, open or not; null for most things.</summary>
    public static string? Written(GuideEntry entry) =>
        entry.Creature?.Lore ?? entry.Pattern?.Anchor.Lore ?? ItemRegistry.TryGet(entry.Id)?.Lore;

    /// <summary>Whether <paramref name="entry"/>'s thing carries aspects a study would learn.</summary>
    public static bool CarriesAspects(GuideEntry entry) => entry.Thing is { } thing && ArcanaSources.ForThing(thing).Count > 0;

    /// <summary>Whether the player studied <paramref name="entry"/>'s thing with the Codex Arcana.</summary>
    public static bool IsStudied(GuideEntry entry, Inventory inventory) =>
        entry.Thing is { } thing && inventory.Arcana.Scanned.Contains(thing);

    /// <summary>Whether the player has all that research tells of <paramref name="entry"/>'s thing: it was studied, or it
    /// carries no aspects, so there is nothing to study it by.</summary>
    public static bool IsResearched(GuideEntry entry, Inventory inventory) =>
        IsStudied(entry, inventory) || !CarriesAspects(entry);

    /// <summary>The deeper text the Codex Arcana shows of <paramref name="entry"/> now, or null.</summary>
    public static string? Open(GuideEntry entry, Inventory inventory) =>
        entry.IsKnownTo(inventory) && IsResearched(entry, inventory) ? Written(entry) : null;
}
