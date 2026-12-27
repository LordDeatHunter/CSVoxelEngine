using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// A drink (<c>use.action: "drink"</c>): gives the player the use runs for the status effect of its
/// <see cref="Profile"/>, spending one unit from its own stack and leaving the empty cup in their hands. Refused, and not spent, while that effect is still on
/// them, so a second cup is never drunk for nothing. On a server the Use intent gives it to the sending player.
/// </summary>
public class DrinkItem : Item
{
    internal DrinkItem(ItemFactory.ItemSpec spec) : base(spec)
    {
        Profile = spec.Drink!;
    }

    /// <summary>What it gives.</summary>
    public DrinkProfile Profile { get; }

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (!world.Drink(Profile)) return ItemUseResult.Ignored;
        if (world.IsCreative) return ItemUseResult.Succeed(null, punch: false);
        world.ConsumeSelected();
        if (Profile.ReturnsId != 0) world.PutInHand(Profile.ReturnsId);
        return ItemUseResult.Succeed(null, punch: false);
    }

    /// <summary>One cup a press: a button still held does not go on with the empty cup or the next one.</summary>
    public override bool UseEndsHold => true;
}
