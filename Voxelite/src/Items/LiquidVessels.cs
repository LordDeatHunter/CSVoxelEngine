using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// The one rule set every fluid container follows, read from item data and never from an id: a vessel (any item
/// with <c>crucible.capacityMl</c>) holds liquid by the ml on its stack (<see cref="CrucibleComponent"/>) and pours it into
/// whatever mold casts it, an empty container that is no vessel itself (the iron bucket) takes a liquid by turning into the
/// vessel its <c>liquidForms</c> name for it (the latex bucket, the bucket of molten metal), and such a vessel turns back
/// into its <c>emptyForm</c> once it is emptied. A vessel with a handle (a bucket) carries but never stands in a fire. A cold liquid (<see cref="MoltenMaterial.Hot"/> false: latex) joins only the same liquid or an empty
/// vessel; a hot one needs a heatproof vessel. A full bucket of a world fluid (water, lava) holds that fluid. GL-free.
/// </summary>
public static class LiquidVessels
{
    /// <summary>Whether <paramref name="item"/> takes liquid by the ml, as itself or by turning into a vessel that does.</summary>
    public static bool HoldsByMl(Item? item) => item is { CrucibleCapacityMl: > 0 } or { LiquidForms.Count: > 0 };

    /// <summary>
    /// Whether <paramref name="stack"/> (an instance of <paramref name="item"/>, null for a pooled item) takes
    /// <paramref name="material"/>, with the room it has left in <paramref name="roomMl"/> and, when it
    /// <see cref="VesselVerdict.HoldsOther"/>, the name of what it holds in <paramref name="heldName"/>.
    /// </summary>
    public static VesselVerdict Judge(Item? item, ItemStack? stack, byte material, out int roomMl, out string heldName)
    {
        roomMl = 0;
        heldName = "";
        if (item == null || ContentRegistry.MoltenMaterialById(material) is not { } liquid) return VesselVerdict.NoContainer;
        // A bucket full of a world fluid holds that fluid
        if (item.UseAction == ItemUseAction.PlaceFluid && item.UseFluidId != 0)
        {
            heldName = BlockType.ById[item.UseFluidId]?.DisplayName ?? "something";
            return VesselVerdict.HoldsOther;
        }

        if (item.CrucibleCapacityMl > 0)
        {
            if (liquid.Hot && !item.CrucibleHeatproof) return VesselVerdict.NotHeatproof;
            var contents = stack?.Get<CrucibleComponent>() ?? default;
            foreach (var held in contents.Metals)
            {
                if (held.MaterialId == material) continue;
                heldName = ContentRegistry.MoltenMaterialById(held.MaterialId)?.MetalName ?? "something";
                return VesselVerdict.HoldsOther;
            }
            // A cold liquid never shares a vessel with a charge still waiting to melt either
            if (!liquid.Hot && contents.PendingMl > 0)
            {
                heldName = "unmelted charge";
                return VesselVerdict.HoldsOther;
            }
            roomMl = item.CrucibleCapacityMl - contents.TotalMl;
            return roomMl > 0 ? VesselVerdict.Takes : VesselVerdict.Full;
        }

        if (item.LiquidForms.TryGetValue(material, out var formId) && ItemRegistry.TryGet(formId) is { } form)
        {
            roomMl = form.CrucibleCapacityMl;
            return roomMl > 0 ? VesselVerdict.Takes : VesselVerdict.Full;
        }
        return VesselVerdict.NoContainer;
    }

    /// <summary>
    /// Pours up to <paramref name="ml"/> of <paramref name="material"/> into the tool instance
    /// <paramref name="instanceId"/> of <paramref name="inventory"/>, turning an empty container into its liquid form
    /// first, and returns the ml it took (0 when <see cref="Judge"/> refuses).
    /// </summary>
    public static int Fill(Inventory inventory, int instanceId, byte material, int ml)
    {
        if (ml <= 0 || inventory.GetToolStack(instanceId) is not { } stack) return 0;
        if (Judge(stack.Item, stack, material, out var room, out _) != VesselVerdict.Takes) return 0;
        if (stack.Item.CrucibleCapacityMl <= 0)
        {
            if (!inventory.MorphTool(instanceId, stack.Item.LiquidForms[material])) return 0;
            stack.Set(new CrucibleComponent(material, 0, 0));
        }
        var taken = System.Math.Min(ml, room);
        stack.Set(stack.Get<CrucibleComponent>().With(material, taken, 0));
        return taken;
    }

    /// <summary>Turns an emptied vessel with an <c>emptyForm</c> (a poured-out latex bucket) back into that form. Call
    /// after anything drains a vessel; a vessel still holding something, or one with no form, stays as it is.</summary>
    public static void SettleEmpty(Inventory inventory, ItemStack stack)
    {
        if (stack.Item.VesselEmptyFormId == 0 || !stack.Get<CrucibleComponent>().IsEmpty) return;
        inventory.MorphTool(stack.InstanceId, stack.Item.VesselEmptyFormId);
    }

    /// <summary>What a new <paramref name="item"/> holds: a vessel that is a filled form of another (it has an
    /// <c>emptyForm</c>, a latex bucket) comes full of its own liquid, every other vessel (a crucible) empty.</summary>
    public static CrucibleComponent FreshContents(Item item) =>
        item is { VesselEmptyFormId: not 0, VesselLiquidId: not 0, CrucibleCapacityMl: > 0 }
            ? new CrucibleComponent(item.VesselLiquidId, item.CrucibleCapacityMl, 0)
            : default;

    /// <summary>What <paramref name="empty"/> turns into when a whole container of <paramref name="liquid"/> is drawn with it
    /// (an iron bucket's creosote bucket, <see cref="Item.LiquidEmptiedId"/>), or null when it takes none.</summary>
    public static Item? FilledWith(Item empty, byte liquid)
    {
        if (liquid == 0) return null;
        foreach (var item in ItemRegistry.All)
            if (item.LiquidId == liquid && item.LiquidEmptiedId == empty.Id)
                return item;
        return null;
    }

    /// <summary>The item that stands on the ground as block <paramref name="blockId"/> (<see cref="Item.StandsAsId"/>), or null.</summary>
    public static Item? StandingAs(ushort blockId)
    {
        foreach (var item in ItemRegistry.All)
            if (item.StandsAsId == blockId)
                return item;
        return null;
    }

    /// <summary>
    /// Whether a click with <paramref name="vessel"/> in hand sets it down on the ground: an empty bucket and a crucible
    /// always, a bucket holding a liquid only while <paramref name="sneaking"/>, since its plain click pours.
    /// </summary>
    public static bool MaySetDown(ItemStack vessel, bool sneaking)
    {
        var item = vessel.Item;
        if (item.StandsAsId == 0) return false;
        if (item.UseAction == ItemUseAction.PlaceFluid || item.VesselEmptyFormId != 0 || item.LiquidId != 0) return sneaking;
        return item.CrucibleCapacityMl == 0 || MayStandAsCrucible(item.Id, vessel.Get<CrucibleComponent>());
    }

    /// <summary>Whether a vessel of <paramref name="itemId"/> holding <paramref name="contents"/> may stand in a kiln's
    /// hearth as its crucible: it must be heatproof, hang from no
    /// handle and hold no cold liquid, which a fire has no use for.</summary>
    public static bool MayStandAsCrucible(ushort itemId, CrucibleComponent contents)
    {
        if (ItemRegistry.TryGet(itemId) is not { CrucibleCapacityMl: > 0, CrucibleHeatproof: true, CrucibleHandle: false }) return false;
        foreach (var held in contents.Metals)
            if (ContentRegistry.MoltenMaterialById(held.MaterialId) is { Hot: false })
                return false;
        return true;
    }
}
