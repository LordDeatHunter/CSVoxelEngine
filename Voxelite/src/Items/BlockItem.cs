using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// The block half of the unification: every placeable block is also an <see cref="Item"/> so the
/// hotbar, drops and recipes resolve blocks and pure items through one
/// <see cref="ItemRegistry"/>. Right-click places it against the aimed face; sand placed into
/// thin air still topples via <see cref="IItemUseWorld.AfterPlaced"/>. Never a tool, never a
/// fluid target. Rendering still branches on <c>BlockType.ById</c> first (cubes vs sprites), so
/// <see cref="ItemRegistry.IsItem"/> keeps meaning "pure item".
/// </summary>
public sealed class BlockItem : Item
{
    /// <summary>The block this item places.</summary>
    public BlockType Block { get; }

    internal BlockItem(BlockType block) : base(block.Id, block.DisplayName)
    {
        Block = block;
        Description = block.Description;
        Lore = block.Lore;
        InGuide = block.InGuide;
        InsertSfx = block.InsertSfx;
    }

    public override InventoryCategory StorageCategory => Block.KeepsContents ? InventoryCategory.Tools : InventoryCategory.Blocks;

    // A lantern or a battery is stored as an instance (it carries its own fuel or charge) but is listed with the blocks and takes their room
    public override InventoryCategory TabCategory => InventoryCategory.Blocks;

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (!world.RaycastSolid(ctx.MaxDistance, out var hit, out var normal))
            return ItemUseResult.Ignored;
        if (!world.PlaceBlockAtFace(hit, normal, Id, state: 0, out var placePos))
            return ItemUseResult.Ignored;
        world.AfterPlaced(placePos);
        if (!world.IsCreative)
            world.ConsumeSelected();
        return ItemUseResult.Succeed(null);
    }
}
