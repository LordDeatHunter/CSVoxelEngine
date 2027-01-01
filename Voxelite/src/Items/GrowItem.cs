using System;
using System.Numerics;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// Grows what the targeted cell is (ash): the tree it belongs to by a few pulses, or the unripe crop it
/// holds by a few stages, spending one unit from its own stack. Refused on anything else, on a ripe crop and on a
/// column the growth writer cannot rebuild, so the stack is never spent for nothing.
/// </summary>
public class GrowItem : Item
{
    internal GrowItem(ItemFactory.ItemSpec spec) : base(spec)
    {
    }

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (!world.RaycastSolid(ctx.MaxDistance, out var hit, out _))
            return ItemUseResult.Ignored;
        if (!world.Grow(new Vector3(MathF.Floor(hit.X), MathF.Floor(hit.Y), MathF.Floor(hit.Z))))
            return ItemUseResult.Ignored;
        if (!world.IsCreative)
            world.ConsumeSelected();
        return ItemUseResult.Succeed(null);
    }
}
