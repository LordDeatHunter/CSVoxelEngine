using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Rendering;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.App;

/// <summary>
/// The "how many?" popup's input (<see cref="AmountMenuView"/>): a shift-click on a row of the open chest or on an
/// inventory row while a chest is open, or Shift+Q over an item in the [E] panel, opens it (<see cref="Open"/>) on what is
/// there. While it is up it owns the keyboard (its own <see cref="InventoryFocus.AmountMenu"/> focus, so the number keys,
/// Q and E rest), the wheel and every click: the slider, 1 / HALF / ALL, CANCEL and the confirm button, a click outside
/// cancels, Enter confirms and Escape (the polled close in <see cref="GameplayInput"/>) cancels. The confirmed count goes
/// through the ordinary chest move or throw, whose server clamps it to what is really there. It closes with the panel or
/// the chest, and when its item runs out. Owned by <see cref="InventoryPanelInput"/>; main thread only.
/// </summary>
internal sealed class AmountMenuInput(RenderManager renderManager, InventoryView inventoryView, InventoryPanelInput panel)
{
    // Shift + the wheel or PageUp/PageDown step this many units at once
    private const int BigStep = 10;

    private AmountMenuView View => inventoryView.Amount;

    /// <summary>Whether the popup is up.</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Opens the popup on <paramref name="available"/> units of <paramref name="id"/>, beside the canvas point
    /// <paramref name="anchor"/>; a row drag in progress ends.</summary>
    internal void Open(AmountPurpose purpose, ushort id, int chestSlot, int available, Vector2 anchor)
    {
        View.Open(purpose, id, chestSlot, available, anchor);
        if (!View.IsOpen) return;
        inventoryView.Drag = null;
        inventoryView.Focus = InventoryFocus.AmountMenu;
    }

    /// <summary>Closes the popup without moving anything.</summary>
    internal void Close()
    {
        View.Close();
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
        if (View.SliderHeld && panel.PointerCanvas() is { } pointer)
            View.SetFraction(AmountMenuLayout.SliderFraction(pointer.X, View.Anchor, renderManager.Ui.ScreenSize));
    }

    // How many of the popup's item there are now: the chest slot's units (while that slot still holds the item), or the
    // player's pool of it (a deposit only while a chest is open)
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
                return chestOpen ? world.Inventory.CountFor(View.Id) : 0;
            default:
                return world.Inventory.CountFor(View.Id);
        }
    }

    /// <summary>Whether a click at <paramref name="window"/> would land on one of the popup's buttons (the click sounds).</summary>
    internal bool OverButton(Vector2 window) =>
        HitAt(window) is AmountMenuHit.One or AmountMenuHit.Half or AmountMenuHit.All or AmountMenuHit.Cancel
            or AmountMenuHit.Confirm;

    /// <summary>A left press: on the slider it grabs the knob there.</summary>
    internal void HandlePress(Vector2 window)
    {
        if (HitAt(window) != AmountMenuHit.Slider) return;
        View.SliderHeld = true;
        View.SetFraction(AmountMenuLayout.SliderFraction(renderManager.Ui.ToCanvas(window).X, View.Anchor,
            renderManager.Ui.ScreenSize));
    }

    /// <summary>A left release: a knob drag ends; otherwise the button under it acts, and outside the popup it cancels.</summary>
    internal void HandleRelease(Vector2 window)
    {
        if (View.SliderHeld)
        {
            View.SliderHeld = false;
            return;
        }
        Press(HitAt(window));
    }

    /// <summary>What a press of the popup's control <paramref name="hit"/> does (a click, or a scenario's press).</summary>
    internal void Press(AmountMenuHit hit)
    {
        switch (hit)
        {
            case AmountMenuHit.One:
                View.Set(1);
                break;
            case AmountMenuHit.Half:
                View.Set(View.Half);
                break;
            case AmountMenuHit.All:
                View.Set(View.Available);
                break;
            case AmountMenuHit.Confirm:
                Confirm();
                break;
            case AmountMenuHit.Cancel or AmountMenuHit.Outside:
                Close();
                break;
        }
    }

    /// <summary>The wheel's whole notches step the count, up for more; with shift held, ten at a time.</summary>
    internal void HandleScroll(int notches, bool shift)
    {
        if (notches != 0) View.Step(notches * (shift ? BigStep : 1));
    }

    /// <summary>A typed character goes into the count field (digits only).</summary>
    internal void Type(char c) => View.Type(c);

    /// <summary>A pressed key: Enter confirms, Backspace erases a digit, the arrows step by one, PageUp/PageDown by ten,
    /// Home and End pick one and all. Escape is the polled close's.</summary>
    internal void HandleKey(Key key)
    {
        switch (key)
        {
            case Key.Enter or Key.KeypadEnter:
                Confirm();
                break;
            case Key.Backspace:
                View.Erase();
                break;
            case Key.Up or Key.Right:
                View.Step(1);
                break;
            case Key.Down or Key.Left:
                View.Step(-1);
                break;
            case Key.PageUp:
                View.Step(BigStep);
                break;
            case Key.PageDown:
                View.Step(-BigStep);
                break;
            case Key.Home:
                View.Set(1);
                break;
            case Key.End:
                View.Set(View.Available);
                break;
        }
    }

    // Moves or throws the chosen count and closes: the ordinary chest move or throw, applied here in singleplayer and sent
    // to the server, which clamps it, when connected
    private void Confirm()
    {
        if (!View.IsOpen || Program.ActiveWorld is not { } world) return;
        var count = View.Count;
        var id = View.Id;
        var purpose = View.Purpose;
        var slot = View.ChestSlot;
        Close();
        switch (purpose)
        {
            case AmountPurpose.Take:
                panel.Chest.Withdraw(world, slot, count);
                break;
            case AmountPurpose.Deposit:
                panel.Chest.DepositStack(id, count);
                break;
            case AmountPurpose.Throw:
                panel.RowDrag.Throw(world, id, count);
                break;
        }
    }

    private AmountMenuHit HitAt(Vector2 window) => !View.IsOpen
        ? AmountMenuHit.Outside
        : AmountMenuLayout.HitAt(renderManager.Ui.ToCanvas(window), View.Anchor, renderManager.Ui.ScreenSize);
}
