using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// A spell staff. Each of its <see cref="Slots"/> holds one spell circle, carried as the
/// <see cref="StaffCirclesComponent"/> on the instance's <see cref="ItemStack"/> beside the selected slot
/// (<see cref="StaffComponent"/>), so two staffs are never interchangeable and a staff stores as a tool instance like a
/// crucible. What a circle on it may hold is its <see cref="Arcana"/>; the binding rule is <see cref="CircleBinding"/>.
/// </summary>
public sealed class StaffItem : Item
{
    internal StaffItem(ItemFactory.ItemSpec spec) : base(spec)
    {
        Tier = spec.StaffTier;
        Arcana = spec.StaffArcana!;
    }

    /// <summary>What spell circles the staff holds (its <c>staff.arcana</c>).</summary>
    public StaffArcanaLimits Arcana { get; }

    /// <summary>How many spells the staff holds, one per slot.</summary>
    public int Slots => Arcana.Spells;

    /// <summary>The staff's tier, 1 or more: what the tooltip shows; <see cref="Arcana"/> does the gating.</summary>
    public int Tier { get; }

    /// <summary>One inventory entry per staff, so each one's bound spells stay its own.</summary>
    public override InventoryCategory StorageCategory => InventoryCategory.Tools;
}
