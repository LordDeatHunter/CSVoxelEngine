using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// Sets up the fixture named by <see cref="Item.UseEntityName"/> (<c>use.action</c> <c>place_entity</c>; the training
/// dummy) in front of the aimed face, facing the player, and spends one unit from its stack (creative spends none).
/// Refused, and not spent, where its body does not fit. One a press. On a server the Use intent places it for the sending
/// player; a client only predicts the same rule.
/// </summary>
public class PlaceEntityItem : Item
{
    internal PlaceEntityItem(ItemFactory.ItemSpec spec) : base(spec)
    {
    }

    /// <inheritdoc />
    public override bool UseEndsHold => true;

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (UseEntityName is not { Length: > 0 } entity
            || !world.RaycastSolid(ctx.MaxDistance, out var hit, out var normal)
            || !world.PlaceEntity(entity, hit, normal))
            return ItemUseResult.Ignored;
        if (!world.IsCreative)
            world.ConsumeSelected();
        return ItemUseResult.Succeed(null);
    }
}
