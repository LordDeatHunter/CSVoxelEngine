using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Audio;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Chest;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.App;

/// <summary>The [E] panel's input: opening and closing it, the filter chips, clicks and the right-click equip on the inventory list, the scrollbar, the list and grid view switch, the item search's keys, the creative catalog buttons, the hovered row (number-key equips) and the hover tooltip; the side panel's own input is <see cref="Crafting"/>. Every change the server owns is sent through the client session as well. Owned by Program; main thread only.</summary>
internal sealed class InventoryPanelInput
{
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly InventoryView inventoryView;
    private readonly PauseMenuView pauseMenuView;
    private readonly ClientSession session;
    private readonly TextFieldKeys textKeys;

    internal InventoryPanelInput(InputManager inputManager, RenderManager renderManager, InventoryView inventoryView, PauseMenuView pauseMenuView, ClientSession session)
    {
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.inventoryView = inventoryView;
        this.pauseMenuView = pauseMenuView;
        this.session = session;
        textKeys = new TextFieldKeys(inputManager);
        Chest = new ChestInput(inputManager, renderManager, inventoryView, session, this);
        RowDrag = new RowDragInput(renderManager, inventoryView, session, this);
        Amount = new AmountMenuInput(renderManager, inventoryView, this);
        Steps = new RecipeStepsInput(renderManager, inventoryView);
        Crafting = new CraftingPanelInput(renderManager, inventoryView, session, textKeys, this);
    }

    /// <summary>The side panel's input: its pages, the recipe search and the crafting list.</summary>
    internal CraftingPanelInput Crafting { get; }

    /// <summary>The input of the popup with the steps to an item.</summary>
    internal RecipeStepsInput Steps { get; }

    // What a scenario's row, search and tab steps reach: the inventory list, or (after a "crafting" tab step) the
    // recipe list and its search
    private bool _scenarioRecipes;

    /// <summary>Whether the list is the creative catalog: an open lantern browses owned fuel, including for creative
    /// players.</summary>
    internal bool BrowseCreative => ActiveWorld is { } world && world.Camera.IsCreative
        && world.ChestPanel.LanternInstance == null;

    /// <summary>The chest or lantern panel beside this inventory and its row transfers.</summary>
    internal ChestInput Chest { get; }

    /// <summary>Dragging a listed row onto a hotbar or equipment slot.</summary>
    internal RowDragInput RowDrag { get; }

    /// <summary>The "how many?" popup a ctrl-click or Ctrl+Q opens over the panel.</summary>
    internal AmountMenuInput Amount { get; }

    private World? ActiveWorld => Program.ActiveWorld;

    /// <summary>Where a scenario holds the pointer, in canvas units; null leaves it to the mouse. Only the visual
    /// director sets it, so a hover can be filmed without a device cursor.</summary>
    internal Vector2? ScriptedPointer { get; set; }

    /// <summary>The modifier keys a scenario's click holds; null reads the keyboard.</summary>
    internal StackShare? ScriptedShare { get; set; }

    /// <summary>How much of a stack a click moves by the modifier keys held.</summary>
    internal StackShare StackShare => ScriptedShare ?? textKeys.StackShare;

    // The pointer in window pixels (what every hit-test takes): the scripted one, else the mouse.
    internal Vector2? PointerWindow()
    {
        if (ScriptedPointer is { } scripted)
            return scripted * renderManager.Ui.Scale;
        return inputManager?.Mouse is { } mouse ? new Vector2(mouse.Position.X, mouse.Position.Y) : null;
    }

    /// <summary>Whether the mouse's left button is held (never under a scripted pointer), for the pressed button look.</summary>
    internal bool PointerHeld() =>
        ScriptedPointer == null && inputManager?.Mouse is { } mouse && mouse.IsButtonPressed(MouseButton.Left);

    /// <summary>The pointer in canvas units (the scripted one, else the mouse), for button hover looks; null with no pointer.</summary>
    internal Vector2? UiPointerCanvas() =>
        PointerWindow() is { } window && renderManager != null ? renderManager.Ui.ToCanvas(window) : null;

    /// <summary>The pointer in canvas units (the scripted one, else the mouse), for hover looks; null with no pointer
    /// or no open panel.</summary>
    internal Vector2? PointerCanvas() =>
        inventoryView.IsOpen && !pauseMenuView.IsOpen && PointerWindow() is { } window && renderManager != null
            ? renderManager.Ui.ToCanvas(window)
            : null;

    // Hotbar hotkeys 1-0, hoisted so the per-frame poll allocates nothing.
    private readonly bool[] _numberKeyWasDown = new bool[10];

    internal static readonly Key[] NumberKeys =
        [Key.Number1, Key.Number2, Key.Number3, Key.Number4, Key.Number5,
            Key.Number6, Key.Number7, Key.Number8, Key.Number9, Key.Number0];

    /// <summary>
    /// The tooltip for whatever the cursor hovers while the [E] panel is open: a listed row's item
    /// (a search hit's, a creative catalog row's, or the tool instance a row names), a crafting row or one of its parts, a worn
    /// piece's on the equipment page or a hotbar slot's, with the cursor as the anchor and the hovered item's rarity,
    /// which dresses the box.
    /// Null when nothing hovers.
    /// </summary>
    internal HoverTooltip? HoveredTooltip()
    {
        if (!inventoryView.IsOpen || pauseMenuView.IsOpen || PointerWindow() is not { } position) return null;
        // A dragged row rides the pointer; a tooltip would cover the slot it is aimed at (and the amount popup's controls)
        if (inventoryView.Drag is { Lifted: true } || Amount.IsOpen) return null;
        var world = ActiveWorld;
        if (world == null || renderManager == null) return null;
        var inventory = world.Inventory;
        if (Steps.Covers(position)) return Steps.TooltipAt(position, inventory);

        // A listed row first (the rows sit over the list), then a hotbar slot
        if (EntryAt(position, inventory, BrowseCreative) is { } entry)
        {
            var stack = entry.ToolInstance != 0 ? inventory.GetToolStack(entry.ToolInstance) : null;
            var tip = ItemTooltip.Hover(position, entry.Id, stack, inventory.Equipment) with { Beside = BesideList(position, inventory) };
            return CatalogHint(entry, inventory) is { } hint ? tip with { Lines = [.. tip.Lines, hint] } : tip;
        }

        if (ChestRowAt(position, world) is { } chest)
            return ItemTooltip.Hover(position, chest.Slot.Id, chest.Slot.Instance, inventory.Equipment) with { Beside = chest.Beside };

        if (!Chest.IsOpen && Crafting.TooltipAt(position, inventory) is { } crafting) return crafting;

        // The equipment page's card: a worn piece's row names it, like a listed row does
        if (inventoryView.Page == SidePage.Equipment && !Chest.IsOpen
            && EquipmentCardLayout.SlotAt(renderManager.Ui.ToCanvas(position), renderManager.Ui.ScreenSize) is { } wornSlot
            && inventory.Equipment.StackAt(wornSlot) is { } worn)
            return ItemTooltip.Hover(position, worn.DefinitionId, worn, inventory.Equipment);

        if (renderManager.Ui.Hud.HotbarSlotAt(position) is not { } slot || slot < 0 || inventory.IdAt(slot) == 0)
            return null;
        var tool = inventory.ToolInstanceAt(slot);
        var slotStack = tool != 0 ? inventory.GetToolStack(tool) : null;
        return ItemTooltip.Hover(position, inventory.IdAt(slot), slotStack, inventory.Equipment);
    }

    // What a creative grid cell's clicks and keys do in place of a catalog row's buttons; null where the row has them
    private string? CatalogHint(RowEntry entry, Inventory inventory)
    {
        if (!GameSettings.InventoryGrid || !BrowseCreative || Chest.IsOpen) return null;
        if (entry.ToolInstance != 0) return "Delete removes it";
        const string add = "Click +1, Shift +10, Ctrl +100";
        return Inventory.IsInstanceKind(entry.Id) || inventory.CountFor(entry.Id) == 0 ? add : $"{add}, Delete clears";
    }

    // Where the tooltip of the inventory list's row or cell under a point stands: level with it, beside the panel
    private TooltipBeside? BesideList(Vector2 window, Inventory inventory)
    {
        var list = CurrentList(inventory, BrowseCreative);
        if (renderManager.Ui.Panel.PanelEntryAt(window, list.Offset, list.Shape) is not { } index) return null;
        var screen = renderManager.Ui.ScreenSize;
        var row = list.Shape.Grid
            ? InventoryGridLayout.CellRect(index, list.Offset, screen)
            : UiRect.FromTopLeft(
                new Vector2(InventoryPanelLayout.RowLeft,
                    InventoryPanelLayout.RowCenterY(index, list.Offset) - InventoryPanelLayout.RowHeight * 0.5f),
                new Vector2(InventoryPanelLayout.RowRight(screen, list.Shape) - InventoryPanelLayout.RowLeft,
                    InventoryPanelLayout.RowHeight));
        var card = InventoryPanelLayout.Panel(screen);
        var other = Chest.IsOpen ? ChestCardLayout.Card(screen) : SidePanelLayout.Panel(screen);
        return new TooltipBeside(row, card, other);
    }

    // The open chest's (or lantern's) slot whose row is under a window-pixel point, and where its tooltip stands; null off the rows
    private (ChestSlot Slot, TooltipBeside Beside)? ChestRowAt(Vector2 window, World world)
    {
        var view = world.ChestPanel;
        if (!view.IsOpen || view.Contents is not { } contents) return null;
        var screen = renderManager.Ui.ScreenSize;
        var rows = view.Rows();
        var offset = ChestCardLayout.ClampedOffset(view.ScrollOffset, rows.Count, screen);
        if (ChestCardLayout.RowAt(renderManager.Ui.ToCanvas(window), screen, offset, rows.Count) is not { } row) return null;
        var beside = new TooltipBeside(ChestCardLayout.RowRect(row, screen, offset), ChestCardLayout.Card(screen),
            InventoryPanelLayout.Panel(screen));
        return (contents[rows[row]], beside);
    }

    /// <summary>What a listed row names: its item id and the tool or gear instance it stands for (else 0).</summary>
    internal readonly record struct RowEntry(ushort Id, int ToolInstance);

    /// <summary>
    /// The inventory list's row under a window-pixel point and what it names, read from the list the panel shows this
    /// frame (a search hit, a creative catalog row or one of the player's own rows); null off the rows. The one reading
    /// of "which row is that" the tooltip, the number keys, the right-click and a row drag share, so they never
    /// disagree.
    /// </summary>
    internal RowEntry? EntryAt(Vector2 window, Inventory inventory, bool creative)
    {
        if (Steps.Covers(window)) return null;
        creative &= BrowseCreative;
        var list = CurrentList(inventory, creative);
        return renderManager.Ui.Panel.PanelEntryAt(window, list.Offset, list.Shape) is { } row
            ? EntryOf(row, list, inventory, creative)
            : null;
    }

    // What row of the list on show names, null past its end
    private RowEntry? EntryOf(int row, ListState list, Inventory inventory, bool creative)
    {
        if (list.Hits != null)
            return row < list.Hits.Count ? new RowEntry(list.Hits[row].Id, list.Hits[row].ToolInstance) : null;
        if (creative)
        {
            var entries = CreativeCatalog.Entries(inventoryView.ListedCategories(), inventory);
            return row < entries.Count ? new RowEntry(entries[row].Id, entries[row].InstanceId) : null;
        }
        var rows = InventoryTabs.Entries(inventory, inventoryView.ListedCategories());
        return row < rows.Count ? new RowEntry(rows[row].Id, rows[row].InstanceId) : null;
    }

    /// <summary>
    /// The number keys while the [E] panel is open: the row under the cursor goes into that hotbar
    /// slot, the same equip a click on the slot performs with the row selected. Works on the plain tabs,
    /// the creative catalog and search results.
    /// </summary>
    internal void AssignHoveredRowToHotbar(bool active)
    {
        // The latch tracks every number key each frame, gated or not, so a key held while the panel
        // opens or while a field has focus never reads as a fresh press; one press assigns once.
        var pressedNow = -1;
        for (var i = 0; i < NumberKeys.Length; i++)
        {
            var down = inputManager!.Keyboard?.IsKeyPressed(NumberKeys[i]) == true;
            if (down && !_numberKeyWasDown[i] && pressedNow < 0) pressedNow = i;
            _numberKeyWasDown[i] = down;
        }
        if (active && pressedNow >= 0) AssignHoveredRow(pressedNow);
    }

    /// <summary>Puts the row under the pointer into hotbar slot <paramref name="slot"/>; a creative row the player owns
    /// none of is granted one first.</summary>
    internal void AssignHoveredRow(int slot)
    {
        if (ActiveWorld is not { } world || PointerWindow() is not { } pointer) return;
        var inventory = world.Inventory;
        if (EntryAt(pointer, inventory, BrowseCreative) is not { } entry) return;
        // Applied before the send, like every other equip: the connected server's snapshot overrules it if it refuses.
        // A fresh grant is never a toggle, so a slot still showing what it ran out of keeps it
        var equipped = GrantIfNone(entry.Id, entry.ToolInstance)
            ? RowEquip.DropOnHotbar(inventory, entry.Id, 0, slot)
            : RowEquip.ToggleOnHotbar(inventory, entry.Id, entry.ToolInstance, slot);
        if (equipped is { } intent)
            session.SendInventoryIntent(intent);
    }

    /// <summary>Opens the [E] panel on its crafting page, as a click on a workbench does.</summary>
    internal void OpenCraftingPage()
    {
        SetInventoryOpen(true);
        inventoryView.ShowPage(SidePage.Crafting);
    }

    /// <summary>A big machine picked in the crafting list: the panel closes and its ghost goes into the world, for
    /// <see cref="Book.GhostInput"/> to set down.</summary>
    internal void BuildInWorld(CraftingRecipe recipe)
    {
        if (ActiveWorld is not { IsPlaying: true } world) return;
        SetInventoryOpen(false);
        world.SiteGhost.Show(recipe);
        world.Hud.Toast.Show("Right-click to set it down, left-click to put it away");
    }

    /// <summary>
    /// Opens or closes the [E] panel: the mouse is freed for clicking (and the look frozen)
    /// while it is open, then captured again. Closing also drops any list pick.
    /// </summary>
    internal void SetInventoryOpen(bool open)
    {
        // Only a playing world has a panel; while loading, SuppressLook belongs to the World
        if (ActiveWorld is not { IsPlaying: true } world) return;
        var opening = open && !inventoryView.IsOpen;
        if (opening) world.LocalPlayer.ScanCraftingStations();
        if (open != inventoryView.IsOpen) Program.PlayUi(open ? SfxLibrary.UiOpenGroup : SfxLibrary.UiCloseGroup);
        inventoryView.IsOpen = open;
        if (!open)
        {
            Amount.Close();
            Chest.Close();
            inventoryView.ClearSelection();
            // The search text stays for the next opening; only the keyboard focus drops
            inventoryView.Focus = InventoryFocus.None;
            inventoryView.Crafts.Reset();
            inventoryView.Steps.Close();
            inventoryView.EndThumbDrag();
            inventoryView.Drag = null;
        }
        ActiveWorld.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
        // The released cursor would reappear wherever it was last, maybe over a list row: start it mid-screen
        if (opening && inputManager.Mouse is { } mouse)
            mouse.Position = UiCanvas.CanvasToWindow(renderManager.Ui.ScreenSize / 2f, renderManager.Ui.Scale);
    }

    /// <summary>Number of rows the inventory list shows this frame for its filters; in creative the whole
    /// catalog of those categories.</summary>
    internal int RowCount()
    {
        if (BrowseCreative)
            return CreativeCatalog.Entries(inventoryView.ListedCategories(), ActiveWorld!.Inventory).Count;
        return InventoryTabs.Entries(ActiveWorld!.Inventory, inventoryView.ListedCategories()).Count;
    }

    /// <summary>
    /// A left press on the open panel's scrollbar: the thumb starts a drag (the grab offset
    /// and row count are latched so the per-frame drag never re-sorts the list), the track
    /// above or below it pages by one viewport.
    /// </summary>
    internal void HandleInventoryScrollbarPress(Vector2 position)
    {
        if (inventoryView.Steps.IsOpen) return;
        var canvas = renderManager.Ui.ScreenSize;
        var p = renderManager.Ui.ToCanvas(position);
        var searching = !inventoryView.Search.IsEmpty;
        var list = CurrentList(ActiveWorld!.Inventory, BrowseCreative);
        switch (InventoryPanelLayout.ScrollbarHitAt(p, canvas, list.Offset, list.Shape))
        {
            case ScrollbarHit.Thumb:
                var thumb = InventoryPanelLayout.ThumbRect(canvas, list.Offset, list.Shape);
                inventoryView.ThumbDragGrab = p.Y - (thumb.Center.Y - thumb.Size.Y / 2f);
                inventoryView.ThumbDragRowCount = list.Shape.Count;
                break;
            case ScrollbarHit.TrackAbove:
                EaseListScroll(InventoryPanelLayout.ClampedOffset(
                    ListScroll(searching).Target - InventoryPanelLayout.ListHeight(canvas), list.Shape, canvas), searching);
                break;
            case ScrollbarHit.TrackBelow:
                EaseListScroll(InventoryPanelLayout.ClampedOffset(
                    ListScroll(searching).Target + InventoryPanelLayout.ListHeight(canvas), list.Shape, canvas), searching);
                break;
        }
    }

    /// <summary>Types one printable character into the focused inventory field.</summary>
    internal void HandleInventoryType(char c)
    {
        if (inventoryView.Focus == InventoryFocus.AmountMenu)
        {
            Amount.Type(c);
            return;
        }
        if (inventoryView.Focus == InventoryFocus.ChestSearch)
        {
            Chest.Type(c);
            return;
        }
        if (inventoryView.Focus == InventoryFocus.RecipeSearch)
        {
            Crafting.Type(c);
            return;
        }
        if (inventoryView.Focus != InventoryFocus.Search) return;
        if (!inventoryView.Search.Text.TryAppend(c)) return;
        inventoryView.Search.Highlight = -1;
        inventoryView.Search.ScrollOffset = 0f;
    }

    /// <summary>The non-character keys a focused inventory field reacts to. ESC is left to the
    /// polled panel toggle, so one press never does two things.</summary>
    internal void HandleInventoryKey(Key key)
    {
        // The amount popup owns every key while it is up, Tab included
        if (inventoryView.Focus == InventoryFocus.AmountMenu)
        {
            Amount.HandleKey(key);
            return;
        }
        if (key == Key.Tab)
        {
            inventoryView.CycleFocus(Chest.IsOpen, back: textKeys.ShiftHeld);
            return;
        }
        // Caret, selection, word and clipboard keys go to the focused field; Up and Down stay the
        // suggestion highlight's
        if (inventoryView.Focus == InventoryFocus.ChestSearch)
        {
            if (key is not (Key.Up or Key.Down)) Chest.HandleKey(key);
        }
        else if (inventoryView.Focus == InventoryFocus.RecipeSearch)
        {
            if (ActiveWorld is { } world)
                Crafting.HandleKey(key, world.Inventory);
            return;
        }
        else if (inventoryView.Focus == InventoryFocus.Search
                 && textKeys.TryHandle(inventoryView.Search.Text, key, upDownJump: false, out var changed))
        {
            if (changed)
            {
                inventoryView.Search.Highlight = -1;
                inventoryView.Search.ScrollOffset = 0f;
            }
            return;
        }
        switch (key)
        {
            case Key.Enter or Key.KeypadEnter:
                ApplyHighlightedSearchHit();
                break;
            case Key.Up:
                MoveSearchHighlight(-1);
                break;
            case Key.Down:
                MoveSearchHighlight(1);
                break;
            case Key.Delete when inventoryView.Focus == InventoryFocus.None:
                ClearHovered();
                break;
        }
    }

    private void MoveSearchHighlight(int delta)
    {
        if (inventoryView.Search.IsEmpty) return;
        var count = inventoryView.SearchHits(ActiveWorld!.Inventory, BrowseCreative).Count;
        if (count == 0) return;
        inventoryView.Search.Highlight = inventoryView.Search.Highlight < 0
            ? (delta > 0 ? 0 : count - 1)
            : Math.Clamp(inventoryView.Search.Highlight + delta, 0, count - 1);
        RevealRow(inventoryView.Search.Highlight, InventoryView.ShapeOf(count), searching: true);
    }

    private void ApplyHighlightedSearchHit()
    {
        if (inventoryView.Search.IsEmpty) return;
        var hits = inventoryView.SearchHits(ActiveWorld!.Inventory, BrowseCreative);
        if (hits.Count == 0) return;
        // The highlight is only clamped by the arrow keys; the list can shrink under it (an owned
        // item crafted away, a server inventory sync), so Enter falls back to the first hit.
        var highlight = inventoryView.Search.Highlight;
        if (highlight < 0 || highlight >= hits.Count)
            highlight = 0;
        ApplySearchHit(hits[highlight]);
    }

    /// <summary>Acts on one item search result: an owned item becomes the panel's pick; in creative the kind's row grants one and an instance row picks its instance.</summary>
    private void ApplySearchHit(SearchHit hit)
    {
        if (BrowseCreative)
        {
            // An instance row picks its instance; the kind's own row grants a new one
            if (hit.ToolInstance != 0) PickCreativeInstance(hit.ToolInstance);
            else GrantFromCreative(hit.Id, 1);
            return;
        }

        inventoryView.SelectedId = hit.ToolInstance > 0 ? (ushort)0 : hit.Id;
        inventoryView.SelectedToolInstance = hit.ToolInstance;
    }

    /// <summary>Grants a catalog id to the player and picks it; the catalog's +1/+10/+100 buttons and the row body go
    /// through here. The grant never lands on the hotbar by itself: a click on a slot (or a drop) puts it there.</summary>
    internal void GrantFromCreative(ushort id, int amount)
    {
        var inventory = ActiveWorld!.Inventory;
        if (!inventory.Add(id, amount, autoEquip: false)) return;
        // Applied here at once; on a server only a player it lets be creative keeps it
        session.SendInventoryIntent(InventoryIntent.CreativeGrant(id, amount));
        var instance = RowEquip.FirstInstanceOf(inventory, id);
        inventoryView.SelectedToolInstance = instance;
        inventoryView.SelectedId = instance != 0 ? (ushort)0 : id;
    }

    /// <summary>Grants one of the kind a creative row names when the player owns none of it, so that whatever is done with
    /// the row has something to act on. Returns whether it did.</summary>
    internal bool GrantIfNone(ushort id, int toolInstance)
    {
        if (!BrowseCreative || !RowEquip.NeedsGrant(ActiveWorld!.Inventory, id, toolInstance)) return false;
        GrantFromCreative(id, 1);
        return true;
    }

    private void PickCreativeInstance(int instance)
    {
        inventoryView.SelectedToolInstance = instance;
        inventoryView.SelectedId = 0;
    }

    /// <summary>
    /// Acts on one creative catalog row click: a button grants its amount or clears the id's
    /// counts, the row body grants one. An instance row's X removes that instance alone and its
    /// body picks it. A grid's cell has no buttons: Shift and Ctrl on its click grant ten and a hundred.
    /// </summary>
    private void ApplyCatalogButton(ushort id, int instance, int row, ListState list, Vector2 position)
    {
        var button = InventoryPanelLayout.CatalogButtonAt(renderManager.Ui.ToCanvas(position),
            row, list.Offset, list.Shape, renderManager.Ui.ScreenSize, id, instance);
        if (list.Shape.Grid)
            button = StackShare switch
            {
                StackShare.All => InventoryPanelLayout.CatalogButton.AddTen,
                StackShare.Ask => InventoryPanelLayout.CatalogButton.AddHundred,
                _ => InventoryPanelLayout.CatalogButton.AddOne,
            };
        if (instance != 0)
        {
            if (button != InventoryPanelLayout.CatalogButton.Clear)
            {
                PickCreativeInstance(instance);
                return;
            }
            ClearCreative(id, instance);
            return;
        }
        switch (button)
        {
            case InventoryPanelLayout.CatalogButton.AddOne:
                GrantFromCreative(id, 1);
                break;
            case InventoryPanelLayout.CatalogButton.AddTen:
                GrantFromCreative(id, 10);
                break;
            case InventoryPanelLayout.CatalogButton.AddHundred:
                GrantFromCreative(id, 100);
                break;
            case InventoryPanelLayout.CatalogButton.Clear:
                ClearCreative(id, 0);
                break;
            default:
                GrantFromCreative(id, 1);
                break;
        }
    }

    // Removes one instance, or everything held of a counted id, from a creative player
    private void ClearCreative(ushort id, int instance)
    {
        var inventory = ActiveWorld!.Inventory;
        if (instance != 0)
        {
            if (!inventory.RemoveTool(instance)) return;
            session.SendInventoryIntent(InventoryIntent.CreativeClearInstance(instance));
            if (inventoryView.SelectedToolInstance == instance) inventoryView.ClearSelection();
            return;
        }
        if (!inventory.RemoveAll(id)) return;
        session.SendInventoryIntent(InventoryIntent.CreativeClear(id));
        inventoryView.ClearSelection();
    }

    // The Delete key over a creative catalog entry: what its row's X does, for the grid's cells that have none
    private void ClearHovered()
    {
        if (!BrowseCreative || inventoryView.Drag is { Lifted: true } || PointerWindow() is not { } pointer) return;
        if (EntryAt(pointer, ActiveWorld!.Inventory, creative: true) is not { } entry) return;
        if (InventoryPanelLayout.ShowsCatalogButton(InventoryPanelLayout.CatalogButton.Clear, entry.Id, entry.ToolInstance))
            ClearCreative(entry.Id, entry.ToolInstance);
    }

    // Switches between the list and the grid, saved with the settings; what was at the top of the view stays there
    private void SetGridView(bool grid)
    {
        if (GameSettings.InventoryGrid == grid) return;
        var screen = renderManager.Ui.ScreenSize;
        var list = CurrentList(ActiveWorld!.Inventory, BrowseCreative);
        var top = InventoryPanelLayout.VisibleRange(list.Offset, list.Shape, screen).First;
        GameSettings.InventoryGrid = grid;
        GameSettings.Save();
        SetListScroll(InventoryPanelLayout.ClampedOffset(InventoryPanelLayout.OffsetAtTop(top, grid, screen),
            InventoryView.ShapeOf(list.Shape.Count), screen), searching: list.Hits != null);
    }

    /// <summary>Whether a window-pixel point is on one of a creative catalog row's grant buttons (its own click).</summary>
    internal bool IsOnCatalogButton(Vector2 window, Inventory inventory)
    {
        var list = CurrentList(inventory, creative: true);
        return renderManager.Ui.Panel.PanelEntryAt(window, list.Offset, list.Shape) is { } row
               && EntryAt(window, inventory, creative: true) is { } entry
               && InventoryPanelLayout.CatalogButtonAt(renderManager.Ui.ToCanvas(window), row, list.Offset, list.Shape,
                   renderManager.Ui.ScreenSize, entry.Id, entry.ToolInstance) != null;
    }

    /// <summary>The scroll of the list on show: the search hits' while searching, else the list's own.</summary>
    internal SmoothScroll ListScroll(bool searching) => searching ? inventoryView.Search.Scroll : inventoryView.Scroll;

    /// <summary>Puts the list at <paramref name="offset"/> at once (a thumb drag).</summary>
    internal void SetListScroll(float offset, bool searching) => ListScroll(searching).JumpTo(offset);

    /// <summary>Glides the list toward <paramref name="offset"/> (the wheel, a track click, a reveal).</summary>
    internal void EaseListScroll(float offset, bool searching) => ListScroll(searching).EaseTo(offset);

    // Glides the list just far enough that the row is wholly in view
    private void RevealRow(int row, ListShape shape, bool searching)
    {
        var scroll = ListScroll(searching);
        scroll.EaseTo(InventoryPanelLayout.OffsetToReveal(row, scroll.Target, shape, renderManager.Ui.ScreenSize));
    }

    /// <summary>The list the panel shows this frame: the search hits (null when not searching), how many entries
    /// it has in which view, and the clamped scroll offset.</summary>
    private readonly record struct ListState(IReadOnlyList<SearchHit>? Hits, ListShape Shape, float Offset);

    private ListState CurrentList(Inventory inventory, bool creative)
    {
        var searching = !inventoryView.Search.IsEmpty;
        var hits = searching ? inventoryView.SearchHits(inventory, creative) : null;
        var shape = InventoryView.ShapeOf(hits?.Count ?? RowCount());
        var offset = InventoryPanelLayout.ClampedOffset(
            searching ? inventoryView.Search.ScrollOffset : inventoryView.ScrollOffset,
            shape, renderManager.Ui.ScreenSize);
        return new ListState(hits, shape, offset);
    }

    /// <summary>
    /// A scenario's tab step, the old tabs read as the new controls: a category shows that category alone (the gear
    /// one also turns to the equipment page); <c>Crafting</c> turns to the crafting page and points the following row
    /// and search steps at the recipe list. The list pick drops.
    /// </summary>
    internal void SelectTab(InventoryCategory tab)
    {
        _scenarioRecipes = tab == InventoryCategory.Crafting;
        if (_scenarioRecipes)
            inventoryView.Page = SidePage.Crafting;
        else
            inventoryView.ShowOnly(tab);
        if (tab == InventoryCategory.Gear)
            inventoryView.ShowPage(SidePage.Equipment);
        inventoryView.ClearSelection();
    }

    /// <summary>Types <paramref name="text"/> into the item search (or, after a crafting tab step, the recipe search)
    /// as the keyboard would, focusing it first.</summary>
    internal void TypeSearch(string text, bool clear)
    {
        inventoryView.Focus = _scenarioRecipes ? InventoryFocus.RecipeSearch : InventoryFocus.Search;
        if (clear) (_scenarioRecipes ? inventoryView.RecipeSearch : inventoryView.Search).Clear();
        foreach (var c in text)
            HandleInventoryType(c);
    }

    /// <summary>Clicks the listed row <paramref name="row"/> (0-based) of the inventory list or its search results
    /// (after a crafting tab step, the recipe list), as a click on it would, scrolling it into view first. The creative
    /// catalog rows are buttons at a click position, so they are not reachable this way.</summary>
    internal void PickRow(int row)
    {
        var world = ActiveWorld ?? throw new InvalidOperationException("No world to pick a row in.");
        var creative = BrowseCreative;
        if (_scenarioRecipes)
        {
            Crafting.PickRecipe(row, world.Inventory);
            return;
        }
        var list = CurrentList(world.Inventory, creative);
        if (creative && list.Hits == null)
            throw new InvalidOperationException("Picking a row needs a survival player (creative rows are buttons).");
        if (row < 0 || row >= list.Shape.Count)
            throw new InvalidOperationException($"Row {row + 1} is not listed ({list.Shape.Count} rows).");
        inventoryView.Focus = InventoryFocus.None;
        RevealRow(row, list.Shape, searching: list.Hits != null);
        ApplyRowClick(row, list, world.Inventory, creative, Vector2.Zero);
    }

    /// <summary>What the survival inventory list's row <paramref name="row"/> (0-based, a search result while searching)
    /// names; the scenario runner's amount steps.</summary>
    internal RowEntry ListedRow(int row)
    {
        var inventory = (ActiveWorld ?? throw new InvalidOperationException("No world to read a row of.")).Inventory;
        var list = CurrentList(inventory, creative: false);
        if (list.Hits != null)
            return row >= 0 && row < list.Hits.Count ? new RowEntry(list.Hits[row].Id, list.Hits[row].ToolInstance)
                : throw new InvalidOperationException($"Row {row + 1} is not listed ({list.Hits.Count} results).");
        var rows = InventoryTabs.Entries(inventory, inventoryView.ListedCategories());
        return row >= 0 && row < rows.Count ? new RowEntry(rows[row].Id, rows[row].InstanceId)
            : throw new InvalidOperationException($"Row {row + 1} is not listed ({rows.Count} rows).");
    }

    // What a click on a listed row does, by what the list holds: a search hit acts (in creative an item hit is a
    // catalog row, like the list's), a creative row is a button at the click, and a plain row picks its item or tool
    // instance. A left click never equips a row; that is the right-click's (HandleInventoryRightClick).
    private void ApplyRowClick(int row, ListState list, Inventory inventory, bool creative, Vector2 position)
    {
        if (TryDepositRow(row, list, inventory, creative, renderManager.Ui.ToCanvas(position))) return;
        if (list.Hits != null)
        {
            if (row >= list.Hits.Count) return;
            var hit = list.Hits[row];
            if (creative)
                ApplyCatalogButton(hit.Id, hit.ToolInstance, row, list, position);
            else
                ApplySearchHit(hit);
            return;
        }
        if (creative)
        {
            var entries = CreativeCatalog.Entries(inventoryView.ListedCategories(), inventory);
            if (row < entries.Count)
                ApplyCatalogButton(entries[row].Id, entries[row].InstanceId, row, list, position);
            return;
        }

        var listed = InventoryTabs.Entries(inventory, inventoryView.ListedCategories())[row];
        if (listed.InstanceId != 0)
        {
            // A click picks the instance (a piece of gear's fitting slots light up), however often; a click on a lit
            // slot or a right-click on the row wears it
            inventoryView.SelectedToolInstance = listed.InstanceId;
            inventoryView.SelectedId = 0;
            RevealRow(row, list.Shape, searching: false);
            return;
        }
        inventoryView.SelectedId = listed.Id;
        inventoryView.SelectedToolInstance = 0;
        RevealRow(row, list.Shape, searching: false);
    }

    // With a chest open, a click on the inventory list moves what the row names into the chest instead of picking it:
    // one unit of a stackable (with shift all of it, with ctrl the amount popup beside the canvas point anchor asks how
    // many), or the whole tool or piece of gear. A creative row deposits too, made if need be; its buttons keep their clicks.
    private bool TryDepositRow(int row, ListState list, Inventory inventory, bool creative, Vector2 anchor)
    {
        if (!Chest.IsOpen) return false;
        if (EntryOf(row, list, inventory, creative) is not { } entry) return true;
        if (creative && InventoryPanelLayout.CatalogButtonAt(anchor, row, list.Offset, list.Shape,
                renderManager.Ui.ScreenSize, entry.Id, entry.ToolInstance) != null)
            return false;
        if (entry.ToolInstance != 0) Chest.DepositInstance(entry.ToolInstance);
        else if (creative || inventory.CountFor(entry.Id) > 0 && !Inventory.IsInstanceKind(entry.Id))
            Chest.ClickDeposit(entry.Id, StackShare, anchor);
        return true;
    }

    // A click on the equipment card: the picked gear goes into the slot when it fits there, otherwise a worn
    // piece comes off.
    private void ClickEquipmentSlot(Inventory inventory, int slot)
    {
        var picked = inventoryView.SelectedToolInstance;
        if (picked != 0 && inventory.Equipment.TryEquip(slot, picked))
        {
            session.SendInventoryIntent(InventoryIntent.EquipGear(slot, picked));
            return;
        }
        if (inventory.Equipment.Unequip(slot))
            session.SendInventoryIntent(InventoryIntent.UnequipGear(slot));
    }

    /// <summary>
    /// Routes one right-click inside the open panel: the listed row under it is equipped in one click
    /// (<see cref="RowEquip"/>: gear is worn or taken off, a tool or a stackable goes into the selected hotbar
    /// slot), where a left click only picks it; the side panel takes its own (<see cref="CraftingPanelInput"/>). A
    /// creative row of something the player owns none of grants one first. Applied here at once and, while connected, sent
    /// as the intents the server replays against its own copy.
    /// </summary>
    internal void HandleInventoryRightClick(Vector2 position)
    {
        if (ActiveWorld is not { } world) return;
        if (inventoryView.Steps.IsOpen)
        {
            if (!Steps.Covers(position)) inventoryView.Steps.Close();
            return;
        }
        var inventory = world.Inventory;
        if (renderManager.Ui.Hud.HotbarSlotAt(position) is { } hotbar)
        {
            UnbindHotbarSlot(inventory, hotbar);
            return;
        }
        if (!Chest.IsOpen && Crafting.HandleRightClick(position, inventory)) return;
        if (EntryAt(position, inventory, BrowseCreative) is not { } entry) return;
        var equipped = GrantIfNone(entry.Id, entry.ToolInstance)
            ? RowEquip.ApplyGranted(inventory, entry.Id)
            : RowEquip.Apply(inventory, entry.Id, entry.ToolInstance);
        if (equipped is { } intent)
            session.SendInventoryIntent(intent);
    }

    private void UnbindHotbarSlot(Inventory inventory, int slot)
    {
        if (RowEquip.Unbind(inventory, slot) is { } intent)
            session.SendInventoryIntent(intent);
    }

    /// <summary>Whether a left-click at <paramref name="position"/> would land on one of the open panel's buttons (STACK TO
    /// NEARBY CHESTS, a view button, a filter tab, a side page tab or a button of the crafting list): what the button click sounds answer to. Rows
    /// and slots are not buttons; picking and equipping have their own sounds.</summary>
    internal bool OverButton(Vector2 position) =>
        Amount.IsOpen ? Amount.OverButton(position)
        : inventoryView.Steps.IsOpen ? Steps.OverButton(position) || !Steps.Covers(position) && Crafting.OverHelp(position, ActiveWorld!.Inventory)
        : OverStackButton(position) || ViewButtonAt(position) != null
        || renderManager.Ui.Panel.FilterAt(position) != null
        || !Chest.IsOpen && Crafting.OverButton(position, ActiveWorld!.Inventory);

    private bool OverStackButton(Vector2 position) =>
        InventoryPanelLayout.StackButton(renderManager.Ui.ScreenSize).Contains(renderManager.Ui.ToCanvas(position));

    private bool? ViewButtonAt(Vector2 position) =>
        InventoryPanelLayout.ViewButtonAt(renderManager.Ui.ToCanvas(position), renderManager.Ui.ScreenSize);

    /// <summary>
    /// Routes one left-click inside the open panel: the field boxes focus, filter chips toggle, rows pick for preview
    /// (or act on a search result), the side panel takes its own (<see cref="CraftingPanelInput"/>), and hotbar slots
    /// equip the pick (clicking what the slot already shows clears it).
    /// </summary>
    internal void HandleInventoryClick(Vector2 position)
    {
        var inventory = ActiveWorld!.Inventory;
        var creative = BrowseCreative;

        // The steps popup takes the click on it; one beside it only closes it, but for another row's [?]
        if (inventoryView.Steps.IsOpen)
        {
            if (Steps.Covers(position)) Steps.HandleClick(position);
            else if (Crafting.OverHelp(position, inventory)) Crafting.HandleClick(position, inventory);
            else inventoryView.Steps.Close();
            return;
        }

        // The search box takes the click before anything else; clicking elsewhere drops focus.
        if (renderManager.Ui.Panel.SearchBoxAt(position))
        {
            inventoryView.Focus = InventoryFocus.Search;
            return;
        }
        inventoryView.Focus = InventoryFocus.None;

        if (OverStackButton(position))
        {
            Chest.StackNearby();
            return;
        }
        if (ViewButtonAt(position) is { } grid)
        {
            SetGridView(grid);
            return;
        }

        // The chest card (beside the list, while a chest is open) takes its own clicks
        if (Chest.HandleClick(position)) return;

        if (renderManager.Ui.Panel.FilterAt(position) is { } filter)
        {
            inventoryView.SelectTab(filter);
            return;
        }

        var list = CurrentList(inventory, creative);
        // The scrollbar is handled on press; its release must not fall through to the
        // crafting list or hotbar tests below.
        if (InventoryPanelLayout.ScrollbarHitAt(renderManager.Ui.ToCanvas(position),
                renderManager.Ui.ScreenSize, list.Offset, list.Shape) != ScrollbarHit.None)
            return;
        var row = renderManager.Ui.Panel.PanelEntryAt(position, list.Offset, list.Shape);
        if (row.HasValue)
        {
            ApplyRowClick(row.Value, list, inventory, creative, position);
            return;
        }

        // An open chest's card covers the side panel, so neither the crafting page nor the equipment card takes a
        // click under it
        if (!Chest.IsOpen && Crafting.HandleClick(position, inventory)) return;
        if (inventoryView.Page == SidePage.Equipment && !Chest.IsOpen
            && EquipmentCardLayout.SlotAt(renderManager.Ui.ToCanvas(position), renderManager.Ui.ScreenSize) is { } slot)
        {
            ClickEquipmentSlot(inventory, slot);
            return;
        }

        // Equipped here at once and, while connected, sent as an intent: the server applies the
        // same equip to its copy (only for something this player owns), so the next sync keeps it.
        var hotbar = renderManager.Ui.Hud.HotbarSlotAt(position);
        if (!hotbar.HasValue) return;
        // Shift-click takes the slot's item off the hotbar (it stays in the inventory), and never equips the pick
        if (textKeys.ShiftHeld)
        {
            UnbindHotbarSlot(inventory, hotbar.Value);
            return;
        }
        var picked = inventoryView.SelectedToolInstance;
        if (picked != 0)
        {
            if (inventory.GetToolStack(picked) == null) return;
            inventory.EquipTool(hotbar.Value, picked);
            session.SendInventoryIntent(InventoryIntent.EquipTool(hotbar.Value, picked));
        }
        else if (inventoryView.SelectedId != 0)
        {
            inventory.EquipStackable(hotbar.Value, inventoryView.SelectedId);
            session.SendInventoryIntent(InventoryIntent.EquipStackable(hotbar.Value, inventoryView.SelectedId));
        }
    }
}
