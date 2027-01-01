using System;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Farming;

/// <summary>
/// A hoe (<c>use.action: "till"</c>): a right-click on a block that tills (dirt, grass; <see cref="Tilling"/>) turns it
/// into farmland, wearing the hoe one use and waiting out its <c>useDelay</c> before the next. Refused, spending
/// nothing, on anything else, a covered block or while the hoe is still cooling down.
/// </summary>
public sealed class TillItem : Item
{
    internal TillItem(ItemFactory.ItemSpec spec) : base(spec)
    {
    }

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (!world.ToolReady() || !world.RaycastSolid(ctx.MaxDistance, out var hit, out _))
            return ItemUseResult.Ignored;
        if (!world.Till(new Vector3(MathF.Floor(hit.X), MathF.Floor(hit.Y), MathF.Floor(hit.Z))))
            return ItemUseResult.Ignored;
        world.MarkToolUsed(UseDelaySeconds);
        world.DamageTool();
        return ItemUseResult.Succeed(null);
    }
}
