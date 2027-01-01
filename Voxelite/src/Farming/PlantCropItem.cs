using System;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Farming;

/// <summary>
/// Seeds (<c>use.action: "plant_crop"</c>, <c>use.block</c> the crop): a right-click on the crop's soil (its
/// <c>supportBlock</c>, farmland) with an empty cell above plants the crop there in the stage it is planted in
/// (<see cref="BlockType.PlacedStage"/>, its first), spending one seed unless creative. Refused, spending nothing, anywhere else.
/// </summary>
public sealed class PlantCropItem : Item
{
    internal PlantCropItem(ItemFactory.ItemSpec spec) : base(spec)
    {
    }

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (BlockType.ById[UseBlockId] is not { Harvest: not null } crop
            || !world.RaycastSolid(ctx.MaxDistance, out var hit, out _))
            return ItemUseResult.Ignored;
        var soil = new Vector3(MathF.Floor(hit.X), MathF.Floor(hit.Y), MathF.Floor(hit.Z));
        if (world.GetBlockAt(soil) != crop.SupportBlockId
            || !world.PlaceBlockAtFace(soil, Vector3.UnitY, UseBlockId, crop.PlacedStage, out _))
            return ItemUseResult.Ignored;
        if (!world.IsCreative)
            world.ConsumeSelected();
        return ItemUseResult.Succeed(null);
    }
}
