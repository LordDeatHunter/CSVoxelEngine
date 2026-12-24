using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// A waystone scroll (<c>use.action</c> <c>discover_waystone</c>): bound to a waystone
/// (<see cref="WaystoneScrollComponent"/>, written by <see cref="WaystoneScrolls.TryBind"/>), reading it discovers that
/// waystone for the reader and leaves its <c>use.result</c>, the bare paper (creative keeps the scroll). An empty one, or
/// one to a waystone the reader knows, does nothing and is kept. Each is an instance of its own, but it counts against
/// the materials' room, not the few tools a player carries (<see cref="Inventory.RoomOf(Item)"/>).
/// </summary>
public sealed class WaystoneScrollItem : Item
{
    internal WaystoneScrollItem(ItemFactory.ItemSpec spec) : base(spec)
    {
    }

    /// <inheritdoc />
    public override InventoryCategory TabCategory => InventoryCategory.Misc;

    /// <inheritdoc />
    public override bool UseEndsHold => true;

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        if (stack == null || !stack.Has<WaystoneScrollComponent>()) return ItemUseResult.Ignored;
        if (!ctx.World.DiscoverWaystone(stack.Get<WaystoneScrollComponent>())) return ItemUseResult.Ignored;
        if (!ctx.World.IsCreative)
        {
            ctx.World.ConsumeSelected();
            ctx.World.PutInHand(UseResultId);
        }
        return ItemUseResult.Succeed(null);
    }
}
