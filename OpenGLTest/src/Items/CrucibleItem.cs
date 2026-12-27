using VoxelEngine.Content;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// A vessel for molten metal. Unlike every other item family here the crucible carries per-vessel
/// state — the <c>CrucibleComponent</c> on its <see cref="ItemStack"/> — so two crucibles are
/// never interchangeable and it has to store as a tool instance rather than as a pooled count.
///
/// <para>
/// Most declare no <c>use</c> action: a crucible only ever does something against a kiln or a cast
/// mold, and both of those are block-gated in <c>World</c> (like the quern) so the click is
/// resolved by what is under the crosshair rather than by the item. A milk bucket is also drunk from, a
/// <see cref="Sip"/> at a time, where nothing under the crosshair takes the click.
/// </para>
/// </summary>
public sealed class CrucibleItem : Item
{
    internal CrucibleItem(ItemFactory.ItemSpec spec) : base(spec)
    {
        Sip = spec.Sip;
    }

    /// <summary>What one drink out of it is (<c>use.action: "drink"</c>), or null for a vessel nobody drinks from.</summary>
    public SipProfile? Sip { get; }

    /// <summary>One sip a press, however long the button is held.</summary>
    public override bool UseEndsHold => Sip != null || base.UseEndsHold;

    /// <summary>Less than a sip left is not drunk, so the bucket is never lifted for it.</summary>
    public override bool HasUseTarget(ItemUseContext ctx) => Sip is not { } sip || HoldsASip(ctx.World, sip, out _);

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (Sip is not { } sip || !HoldsASip(world, sip, out var liquid)) return ItemUseResult.Ignored;
        if (!world.IsCreative) world.DrainVessel(liquid, sip.Ml);
        world.Heal(sip.Heals);
        return ItemUseResult.Succeed(null, punch: false);
    }

    private static bool HoldsASip(IItemUseWorld world, SipProfile sip, out byte liquid)
    {
        liquid = ContentRegistry.MoltenMaterialByName(sip.Liquid)?.Id ?? 0;
        return liquid != 0 && world.VesselMl(liquid) >= sip.Ml;
    }

    /// <summary>One inventory entry per vessel, so each one's contents stay its own.</summary>
    public override InventoryCategory StorageCategory => InventoryCategory.Tools;
}
