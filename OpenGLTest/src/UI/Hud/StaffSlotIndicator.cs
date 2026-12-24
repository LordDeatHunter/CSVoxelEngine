using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The HUD line beside the hotbar while a staff is in hand: which spell slot is selected and what is
/// bound in it (<c>Spell 2/3: Fire Spray</c>, or <c>empty</c>; the words are <see cref="StaffSlotText"/>'s).
/// GL-free. The string is cached: it is rebuilt only when the held tool instance, its rune spells, its circles or
/// the player's study (a discovered or renamed spell) change, so an unchanged frame costs a compare and allocates
/// nothing. Main thread only, like the <see cref="ItemStack"/> it reads.
/// </summary>
public sealed class StaffSlotIndicator
{
    private int _instance = -1;
    private StaffItem? _staff;
    private StaffComponent _spells;
    private StaffCirclesComponent _circles;
    private int _studyVersion = -1;
    private string? _label;

    /// <summary>The label for the staff held in <paramref name="inventory"/>, or null when no staff is in hand.</summary>
    public string? Label(Inventory inventory)
    {
        if (!HeldStaff.TryGet(inventory, out var staff, out var stack)) return null;

        var spells = stack.Get<StaffComponent>();
        var circles = stack.Get<StaffCirclesComponent>();
        if (_label != null && _instance == inventory.SelectedToolInstance && ReferenceEquals(_staff, staff)
            && spells.Equals(_spells) && circles.Equals(_circles) && _studyVersion == inventory.Arcana.Version)
            return _label;

        _instance = inventory.SelectedToolInstance;
        _staff = staff;
        _spells = spells;
        _circles = circles;
        _studyVersion = inventory.Arcana.Version;
        _label = $"Spell {spells.Selected + 1}/{staff.Slots}: {StaffSlotText.Of(stack, spells.Selected, inventory.Arcana)}";
        return _label;
    }
}
