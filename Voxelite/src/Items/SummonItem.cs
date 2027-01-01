using System;
using System.Numerics;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// Wakes the boss named by <see cref="Item.UseEntityName"/> at the aimed cell, or where the user stands when nothing is
/// aimed at (the dragonfly wing's sandworm, the forest ent a suspicious acorn grows), spending one unit from its own stack (creative uses it without spending it).
/// Refused, and not spent, where the boss cannot be summoned (for the worm outside the desert or with one alive already, for
/// the ent off soil or without the room for a tree). On a server the
/// Use intent summons for the sending player; a client only predicts the same rule.
/// </summary>
public class SummonItem : Item
{
    internal SummonItem(ItemFactory.ItemSpec spec) : base(spec)
    {
    }

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (UseEntityName is not { Length: > 0 } entity)
            return ItemUseResult.Ignored;
        Vector3? cell = world.RaycastSolid(ctx.MaxDistance, out var hit, out _)
            ? new Vector3(MathF.Floor(hit.X), MathF.Floor(hit.Y), MathF.Floor(hit.Z))
            : null;
        if (!world.SummonBoss(entity, cell))
            return ItemUseResult.Ignored;
        if (!world.IsCreative)
            world.ConsumeSelected();
        return ItemUseResult.Succeed(null);
    }
}
