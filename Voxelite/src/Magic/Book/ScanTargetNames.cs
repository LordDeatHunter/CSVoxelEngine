using VoxelEngine.Content.Arcana;
using VoxelEngine.Entities;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Book;

/// <summary>What a scanned thing is called on screen: a block's or item's display name, a mob kind's, a moment's.</summary>
public static class ScanTargetNames
{
    public static string Of(in ScanTarget target) => target.Kind switch
    {
        ScanTargetKind.Mob => EntityRegistry.TryGet(target.Name)?.DisplayName ?? target.Name,
        ScanTargetKind.Moment => ArcanaRegistry.Catalog.Moments.TryGetValue(target.Name, out var moment) ? moment.Name : target.Name,
        _ => Inventory.DisplayName(target.Id),
    };
}
