using System.Numerics;
using VoxelEngine.Rendering;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Crafting;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.App;

/// <summary>
/// The "how many?" popup's input (<see cref="AmountMenuView"/>): a ctrl-click on a row of the open chest or on an
/// inventory row while a chest is open, Ctrl+Q over an item in the [E] panel, or a ctrl-click on a crafting row, opens it (<see cref="Open"/>) on what is
/// there. While it is up it owns the keyboard (its own <see cref="InventoryFocus.AmountMenu"/> focus, so the number keys,
/// Q and E rest), the wheel and every click: the slider, 1 / HALF / ALL, CANCEL and the confirm button, a click outside
/// cancels, Enter confirms and Escape (the polled close in <see cref="GameplayInput"/>) cancels. The confirmed count goes
/// through the ordinary chest move, throw or craft, whose server clamps it to what is really there. It closes with the panel or
/// the chest, and when its item runs out. Owned by <see cref="InventoryPanelInput"/>; main thread only.
/// </summary>
internal sealed class AmountMenuInput(RenderManager renderManager, InventoryView inventoryView, InventoryPanelInput panel)
    : AmountMenuControl(renderManager, inventoryView.Amount)
{
    /// <summary>Opens the popup on <paramref name="available"/> units of <paramref name="id"/>, beside the canvas point
    /// <paramref name="anchor"/>; a row drag in progress ends.</summary>
    internal void Open(AmountPurpose purpose, ushort id, int chestSlot, int available, Vector2 anchor, int each = 1)
    {
        View.Open(purpose, id, chestSlot, available, anchor, each);
        if (!View.IsOpen) return;
        inventoryView.Drag = null;
        inventoryView.Focus = InventoryFocus.AmountMenu;
    }

    /// <summary>Closes the popup without moving anything.</summary>
    internal override void Close()
    {
        base.Close();
        if (inventoryView.Focus == InventoryFocus.AmountMenu) inventoryView.Focus = InventoryFocus.None;
    }

    /// <summary>Every playing frame: the count follows what is really there (it closes when nothing is, or the panel or
    /// the chest closed), and a held slider knob follows the pointer.</summary>
    internal void Update(World world)
    {
        if (!View.IsOpen)
        {
            if (inventoryView.Focus == InventoryFocus.AmountMenu) inventoryView.Focus = InventoryFocus.None;
            return;
        }
        if (!inventoryView.IsOpen || !View.SetAvailable(Available(world)))
        {
            Close();
            return;
        }
        TrackSlider(panel.PointerCanvas());
    }

    // How many of the popup's item there are now: the chest slot's units (while that slot still holds the item), or the
    // player's pool of it (a deposit only while a chest is open, and in creative as much as ChestInput.Depositable makes)
    private int Available(World world)
    {
        var chestOpen = world.ChestPanel.IsOpen;
        switch (View.Purpose)
        {
            case AmountPurpose.Take:
                if (!chestOpen || world.ChestPanel.Contents is not { } chest || View.ChestSlot >= chest.SlotCount) return 0;
                var slot = chest[View.ChestSlot];
                return !slot.IsEmpty && slot.Instance == null && slot.Id == View.Id ? slot.Count : 0;
            case AmountPurpose.Deposit:
                return chestOpen ? panel.Chest.Depositable(world, View.Id) : 0;
            case AmountPurpose.Make:
                return inventoryView.Crafts.Asked is { } asked ? CraftOptions.Most(world.Inventory, asked) : 0;
            default:
                return world.Inventory.CountFor(View.Id);
        }
    }

    /// <summary>Moves or throws the chosen count: the ordinary chest move or throw, applied here in singleplayer and sent to
    /// the server, which clamps it, when connected.</summary>
    protected override void Move(World world, AmountPurpose purpose, ushort id, int chestSlot, int count)
    {
        switch (purpose)
        {
            case AmountPurpose.Take:
                panel.Chest.Withdraw(world, chestSlot, count);
                break;
            case AmountPurpose.Deposit:
                panel.Chest.DepositStack(id, count);
                break;
            case AmountPurpose.Throw:
                panel.RowDrag.Throw(world, id, count);
                break;
            case AmountPurpose.Make when inventoryView.Crafts.Asked is { } asked:
                panel.Crafting.Make(world.Inventory, asked, count);
                break;
        }
    }
}
