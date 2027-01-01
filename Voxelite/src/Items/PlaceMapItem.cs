using VoxelEngine.Simulation.Maps;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// A map (<c>use.action</c> <c>mark_place</c>): marks on the player's map the nearest place of its <see cref="Place"/> kind
/// they have not marked yet, such as a battle tower (never a conquered one) or a spider den (<see cref="IItemUseWorld.MarkPlace"/>).
/// The world reads it in the background, since a cold search may take a while, and spends one map once a place is found
/// (creative spends none); found nothing, it is refused and kept. One read per press: the hold never reads a second map.
/// On a server the Use intent reads it for the sending player.
/// </summary>
public class PlaceMapItem : Item
{
    internal PlaceMapItem(ItemFactory.ItemSpec spec) : base(spec)
    {
        Place = spec.Place ?? MapPlace.Tower;
    }

    /// <summary>The kind of place it marks (<c>use.place</c>).</summary>
    public MapPlace Place { get; }

    /// <inheritdoc />
    public override bool UseEndsHold => true;

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack) =>
        ctx.World.MarkPlace(Place, Id) ? ItemUseResult.Succeed(null) : ItemUseResult.Ignored;
}
