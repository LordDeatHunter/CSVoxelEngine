using System;
using Silk.NET.Input;
using VoxelEngine.Audio;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.App;

/// <summary>The window's mouse and keyboard events, routed to whatever owns them on the current screen: the main menu, the pause and settings menus, the [E] panel, the spell builder, the waystone screen, the chat, or the right-click repeat timer. Program registers them once in OnLoad; Silk.NET raises them on the main thread.</summary>
internal sealed class InputEvents
{
    // Whether the latest right press began with the [E] panel already up (see OnMouseUp)
    private bool _rightPressedOnPanel;
    private readonly ButtonClickSounds _clicks = new();
    private readonly WheelSteps _wheelSteps = new();
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly MainMenuController menu;
    private readonly InventoryView inventoryView;
    private readonly ChatView chatView;
    private readonly PauseMenuView pauseMenuView;
    private readonly SettingsMenuView settingsMenuView;
    private readonly InventoryPanelInput panelInput;
    private readonly ArcanaInput arcanaInput;
    private readonly WaystoneInput waystoneInput;
    private readonly MenuInput menuInput;
    private readonly ChatInput chatInput;
    private readonly GameplayInput gameplay;

    internal InputEvents(InputManager inputManager, RenderManager renderManager, MainMenuController menu, InventoryView inventoryView, ChatView chatView, PauseMenuView pauseMenuView, SettingsMenuView settingsMenuView, InventoryPanelInput panelInput, ArcanaInput arcanaInput, WaystoneInput waystoneInput, MenuInput menuInput, ChatInput chatInput, GameplayInput gameplay, FieldPointer fieldPointer)
    {
        this.fieldPointer = fieldPointer;
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.menu = menu;
        this.inventoryView = inventoryView;
        this.chatView = chatView;
        this.pauseMenuView = pauseMenuView;
        this.settingsMenuView = settingsMenuView;
        this.panelInput = panelInput;
        this.arcanaInput = arcanaInput;
        this.waystoneInput = waystoneInput;
        this.menuInput = menuInput;
        this.chatInput = chatInput;
        this.gameplay = gameplay;
        textKeys = new TextFieldKeys(inputManager);
    }

    private readonly TextFieldKeys textKeys;
    private readonly KeyRepeat _keyRepeat = new();
    private readonly FieldPointer fieldPointer;

    private AppScreen Screen => Program.Screen;

    private World? ActiveWorld => Program.ActiveWorld;

    /// <summary>A released button: menu and pause clicks, slider-drag saves, the right-click repeat reset and [E] panel row equip, a click on a link in the open chat's log (it suggests the link's command), spell builder clicks and [E] panel clicks.</summary>
    internal void OnMouseUp(MouseButton button)
    {
        // Asked before the click acts, which may close the very screen the button was on
        if (button == MouseButton.Left) Program.PlayUi(_clicks.Release(PointerOnButton()));
        if (Screen == AppScreen.Menu)
        {
            if (button == MouseButton.Left && inputManager.Mouse != null)
            {
                var pos = inputManager.Mouse.Position;
                if (menu.View.Page == MainMenuPage.Settings)
                    menuInput.HandleSettingsClick(pos);
                else if (menuInput.Character.IsOpen)
                    menuInput.Character.HandleRelease(pos);
                else
                    Program.HandleMenuAction(menu.Click(renderManager.Ui.Menu.MainMenuHitAt(pos, menu.View)));
            }
            if (settingsMenuView.DragRow.HasValue)
                GameSettings.Save();
            settingsMenuView.DragRow = null;
            return;
        }
        if (Screen != AppScreen.Playing) return;

        // The death screen's RESPAWN button; every other click is dead weight while it is up
        if (gameplay.DeathScreenUp(ActiveWorld!))
        {
            if (button == MouseButton.Left && inputManager.Mouse != null
                && renderManager.Ui.Menu.DeathScreenHitsRespawn(inputManager.Mouse.Position))
                gameplay.RequestRespawn(ActiveWorld!);
            return;
        }

        if (pauseMenuView.IsOpen)
        {
            if (button == MouseButton.Left && inputManager.Mouse != null)
            {
                if (pauseMenuView.Page == PauseMenuPage.Settings)
                    menuInput.HandleSettingsClick(inputManager.Mouse.Position);
                else
                    menuInput.HandleMenuClick(inputManager.Mouse.Position);
            }
            if (settingsMenuView.DragRow.HasValue)
                GameSettings.Save();
            settingsMenuView.DragRow = null;
            return;
        }
        switch (button)
        {
            case MouseButton.Right when gameplay.QuestBook.IsOpen && inputManager.Mouse != null:
                gameplay.QuestBook.HandleRightRelease(inputManager.Mouse.Position, ActiveWorld!);
                break;
            case MouseButton.Right when gameplay.Map.IsOpen && !chatView.IsOpen && inputManager.Mouse != null:
                gameplay.ResetPlaceTimer();
                gameplay.Map.HandleRightRelease(inputManager.Mouse.Position, ActiveWorld!);
                break;
            case MouseButton.Right:
                gameplay.ResetPlaceTimer();
                // A right-click on an [E] panel row equips it; the world's use and place stand aside while it is open.
                // A press that began in the world (a chest it just opened) never equips on its release.
                if (inventoryView.IsOpen && _rightPressedOnPanel && !chatView.IsOpen && !waystoneInput.IsOpen && !arcanaInput.IsOpen
                    && !panelInput.Amount.IsOpen && inputManager.Mouse != null)
                    panelInput.HandleInventoryRightClick(inputManager.Mouse.Position);
                break;
            // Only a drawn link or a shared waypoint's card is clickable, and the click never reaches the world: mining, use and the middle
            // pick already stand aside while the chat is open
            case MouseButton.Left when chatView.IsOpen && gameplay.HudVisible && inputManager.Mouse != null:
                // A drag begun before the chat opened over the map or the quest book ends with the button
                gameplay.QuestBook.View.EndPress();
                gameplay.Map.View.EndPress();
                if (renderManager.Ui.Chat.WaypointAt(inputManager.Mouse.Position, chatView) is { } shared)
                    gameplay.Map.Waypoints.Take(ActiveWorld!, shared);
                else if (renderManager.Ui.Chat.LinkCommandAt(inputManager.Mouse.Position, chatView) is { } command)
                    chatView.Suggest(command);
                break;
            case MouseButton.Left when waystoneInput.IsOpen && inputManager.Mouse != null:
                waystoneInput.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.Forge.IsOpen && inputManager.Mouse != null:
                gameplay.Forge.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.SideConfig.IsOpen && inputManager.Mouse != null:
                gameplay.SideConfig.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.OrbTable.IsOpen && inputManager.Mouse != null:
                gameplay.OrbTable.HandleRelease(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.StationTools.IsOpen && inputManager.Mouse != null:
                gameplay.StationTools.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.Sign.IsOpen && inputManager.Mouse != null:
                gameplay.Sign.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.ChestFilter.IsOpen && inputManager.Mouse != null:
                gameplay.ChestFilter.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.CompassPanel.IsOpen && inputManager.Mouse != null:
                gameplay.CompassPanel.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.Fishing.MenuOpen && inputManager.Mouse != null:
                gameplay.Fishing.HandleClick(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.Book.MenuOpen && inputManager.Mouse != null:
                gameplay.Book.HandleRelease(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when gameplay.QuestBook.IsOpen && inputManager.Mouse != null:
                gameplay.QuestBook.HandleRelease(inputManager.Mouse.Position, ActiveWorld!);
                break;
            case MouseButton.Left when gameplay.Map.IsOpen && inputManager.Mouse != null:
                gameplay.Map.HandleRelease(inputManager.Mouse.Position, ActiveWorld!);
                break;
            case MouseButton.Left when arcanaInput.IsOpen && inputManager.Mouse != null:
                arcanaInput.HandleRelease(inputManager.Mouse.Position);
                break;
            // The amount popup over the panel takes every left release while it is up
            case MouseButton.Left when inventoryView.IsOpen && panelInput.Amount.IsOpen && inputManager.Mouse != null:
                panelInput.Amount.HandleRelease(inputManager.Mouse.Position);
                break;
            case MouseButton.Left when inventoryView.IsOpen && inputManager.Mouse != null:
            {
                // Releasing a thumb drag ends it here and nowhere else while the panel is
                // open, so the release never equips or picks whatever is under the cursor.
                if (inventoryView.ThumbDragGrab.HasValue)
                {
                    inventoryView.EndThumbDrag();
                    return;
                }
                // ...and a row dragged off its press drops into the slot under it instead of clicking
                if (panelInput.RowDrag.TryDrop(inputManager.Mouse.Position)) return;
                panelInput.HandleInventoryClick(inputManager.Mouse.Position);
                break;
            }
        }
    }

    // Whether the pointer is on something a left-click would press, on whichever screen owns the mouse now: the same
    // routing as OnMouseUp, asked on both ends of a click for its two sounds (ButtonClickSounds)
    private bool PointerOnButton()
    {
        if (inputManager.Mouse is not { } mouse) return false;
        var at = mouse.Position;
        if (Screen == AppScreen.Menu)
            return menu.View.Page == MainMenuPage.Settings
                ? menuInput.OverSettingsButton(at)
                : menuInput.Character.IsOpen
                ? menuInput.Character.OverButton(at)
                : renderManager.Ui.Menu.MainMenuHitAt(at, menu.View).Kind != MainMenuHitKind.None;
        if (Screen != AppScreen.Playing) return false;
        if (gameplay.DeathScreenUp(ActiveWorld!)) return renderManager.Ui.Menu.DeathScreenHitsRespawn(at);
        if (pauseMenuView.IsOpen)
            return pauseMenuView.Page == PauseMenuPage.Settings
                ? menuInput.OverSettingsButton(at)
                : menuInput.OverPauseButton(at);
        if (chatView.IsOpen) return false;
        if (waystoneInput.IsOpen) return waystoneInput.OverButton(at);
        if (gameplay.Forge.IsOpen) return gameplay.Forge.OverButton(at);
        if (gameplay.SideConfig.IsOpen) return gameplay.SideConfig.OverButton(at);
        if (gameplay.OrbTable.IsOpen) return gameplay.OrbTable.OverButton(at);
        if (gameplay.StationTools.IsOpen) return gameplay.StationTools.OverButton(at);
        if (gameplay.Sign.IsOpen) return gameplay.Sign.OverButton(at);
        if (gameplay.ChestFilter.IsOpen) return gameplay.ChestFilter.OverButton(at);
        if (gameplay.CompassPanel.IsOpen) return gameplay.CompassPanel.OverButton(at);
        if (gameplay.Fishing.MenuOpen) return gameplay.Fishing.OverButton(at);
        if (gameplay.Book.MenuOpen) return gameplay.Book.OverButton(at);
        if (gameplay.QuestBook.IsOpen) return gameplay.QuestBook.OverButton(at, ActiveWorld!);
        if (gameplay.Map.IsOpen) return gameplay.Map.OverButton(at);
        if (arcanaInput.IsOpen) return false;
        return inventoryView.IsOpen && panelInput.OverButton(at);
    }

    /// <summary>A pressed button: the settings sliders start a drag, the [E] panel scrollbar a thumb drag and a listed
    /// row a row drag.</summary>
    internal void OnMouseDown(MouseButton button)
    {
        switch (Screen)
        {
            case AppScreen.Loading or AppScreen.Saving:
                return;
        }
        if (button == MouseButton.Left) Program.PlayUi(_clicks.Press(PointerOnButton()));
        if (button is MouseButton.Left or MouseButton.Right) fieldPointer.Press(clear: button == MouseButton.Right);
        if (button == MouseButton.Right) _rightPressedOnPanel = inventoryView.IsOpen;
        switch (Screen)
        {
            case AppScreen.Menu when menuInput.Character.IsOpen && button == MouseButton.Left && inputManager.Mouse != null:
                menuInput.Character.HandlePress(inputManager.Mouse.Position);
                return;
            case AppScreen.Playing when inventoryView.IsOpen && panelInput.Amount.IsOpen && !pauseMenuView.IsOpen
                                        && button == MouseButton.Left && inputManager.Mouse != null:
                panelInput.Amount.HandlePress(inputManager.Mouse.Position);
                return;
            case AppScreen.Playing when inventoryView.IsOpen && !pauseMenuView.IsOpen
                                                             && button == MouseButton.Left && inputManager.Mouse != null:
                panelInput.HandleInventoryScrollbarPress(inputManager.Mouse.Position);
                panelInput.RowDrag.Press(inputManager.Mouse.Position);
                return;
            // The chat over the map or the quest book takes the mouse until it closes
            case AppScreen.Playing when chatView.IsOpen && (gameplay.QuestBook.IsOpen || gameplay.Map.IsOpen):
                return;
            case AppScreen.Playing when gameplay.QuestBook.IsOpen && !pauseMenuView.IsOpen
                                                                  && button == MouseButton.Left && inputManager.Mouse != null:
                gameplay.QuestBook.HandlePress(inputManager.Mouse.Position, ActiveWorld!);
                return;
            case AppScreen.Playing when gameplay.Book.MenuOpen && !pauseMenuView.IsOpen
                                                               && button == MouseButton.Left && inputManager.Mouse != null:
                gameplay.Book.HandlePress(inputManager.Mouse.Position);
                return;
            case AppScreen.Playing when arcanaInput.IsOpen && !pauseMenuView.IsOpen
                                                           && button == MouseButton.Left && inputManager.Mouse != null:
                arcanaInput.HandlePress(inputManager.Mouse.Position);
                return;
            case AppScreen.Playing when arcanaInput.IsOpen && !pauseMenuView.IsOpen
                                                           && button == MouseButton.Right && inputManager.Mouse != null:
                arcanaInput.HandleRightPress(inputManager.Mouse.Position);
                return;
            case AppScreen.Playing when gameplay.OrbTable.IsOpen && !pauseMenuView.IsOpen
                                                                 && button == MouseButton.Left && inputManager.Mouse != null:
                gameplay.OrbTable.HandlePress(inputManager.Mouse.Position);
                return;
            case AppScreen.Playing when gameplay.Map.IsOpen && !pauseMenuView.IsOpen
                                                            && button == MouseButton.Left && inputManager.Mouse != null:
                gameplay.Map.HandlePress(inputManager.Mouse.Position);
                return;
            case AppScreen.Playing when gameplay.Map.IsOpen && !pauseMenuView.IsOpen
                                                            && button == MouseButton.Right && inputManager.Mouse != null:
                gameplay.Map.HandleRightPress(inputManager.Mouse.Position);
                return;
        }

        if (!menuInput.SettingsPageOpen || button != MouseButton.Left || inputManager.Mouse == null)
            return;
        var hit = renderManager.Ui.Menu.SettingsHitAt(inputManager.Mouse.Position, settingsMenuView);
        if (hit.Kind != SettingsHitKind.Slider || SettingsRows.All[hit.Row] is not SliderRow slider) return;
        settingsMenuView.DragRow = hit.Row;
        slider.Set(SettingsLayout.SliderValue(slider, hit.Fraction));
    }

    /// <summary>The wheel: the main menu lists and the character page, the hotbar (or, with Left Ctrl held, a held staff's spell slot or the end of track being placed) and the [E] panel's lists; nothing while the spell builder is open.</summary>
    internal void OnScroll(ScrollWheel wheel)
    {
        if (Screen == AppScreen.Menu)
        {
            // wheel.Y > 0 is toward the top, i.e. a smaller offset
            if (inputManager.Mouse != null && menuInput.Character.IsOpen)
                menuInput.Character.HandleScroll(inputManager.Mouse.Position, wheel.Y);
            else if (inputManager.Mouse != null && menu.View.Page is MainMenuPage.Worlds or MainMenuPage.Host
                && renderManager.Ui.Menu.IsOverWorldList(inputManager.Mouse.Position))
                menu.Scroll(-wheel.Y * MainMenuLayout.WheelStepRows, renderManager.Ui.ScreenSize);
            else if (inputManager.Mouse != null && menu.View.Page == MainMenuPage.Multiplayer
                && renderManager.Ui.Menu.IsOverServerList(inputManager.Mouse.Position))
                menu.Scroll(-wheel.Y * MainMenuLayout.WheelStepRows, renderManager.Ui.ScreenSize);
            return;
        }
        if (Screen != AppScreen.Playing) return;
        var w = ActiveWorld!;

        if (chatView.IsOpen || gameplay.DeathScreenUp(w) || w.Camera.Scene.HoldsPlayer) return;
        // An open arcana screen owns the mouse: the wheel never steps the hotbar or the staff slot behind it
        if (arcanaInput.IsOpen) return;
        // ...and so does the waystone screen, whose list takes the wheel over its panel
        if (inputManager.Mouse != null && waystoneInput.HandleScroll(inputManager.Mouse.Position, wheel.Y)) return;
        // ...and the anvil's recipe list, so the wheel never steps the hammer out of the hand behind it
        // ...and the rod's bait menu or a fish on the line, which must not lose the rod to the wheel
        if (gameplay.Forge.IsOpen || gameplay.SideConfig.IsOpen || gameplay.StationTools.IsOpen || gameplay.Sign.IsOpen || gameplay.ChestFilter.IsOpen
            || gameplay.CompassPanel.IsOpen || gameplay.Fishing.MenuOpen || FishingInput.Reeling(w)) return;
        // ...and the orb table's screen, whose amount popup takes it
        if (gameplay.OrbTable.IsOpen)
        {
            if (gameplay.OrbTable.Amount.IsOpen) gameplay.OrbTable.Amount.HandleScroll(_wheelSteps.Add(wheel.Y), textKeys.ShiftHeld);
            return;
        }
        // ...and the open Codex Arcana, whose lists it scrolls
        if (gameplay.Book.MenuOpen)
        {
            gameplay.Book.HandleScroll(_wheelSteps.Add(wheel.Y));
            return;
        }
        // ...and the quest book, where it zooms
        if (gameplay.QuestBook.IsOpen)
        {
            if (inputManager.Mouse != null) gameplay.QuestBook.HandleScroll(inputManager.Mouse.Position, wheel.Y);
            return;
        }
        // ...and the map screen, where it zooms too
        if (gameplay.Map.IsOpen)
        {
            if (inputManager.Mouse != null) gameplay.Map.HandleScroll(inputManager.Mouse.Position, wheel.Y);
            return;
        }
        switch (inventoryView.IsOpen)
        {
            case false when !pauseMenuView.IsOpen:
                // Left Ctrl + wheel with a staff in hand cycles its spell slot instead of the hotbar;
                // wheel up (positive) steps to the previous slot, as the hotbar scroll does
                if (inputManager.Keyboard?.IsKeyPressed(Key.ControlLeft) == true
                    && HeldStaff.TryGet(w.Inventory, out _, out _))
                {
                    gameplay.RequestCycleStaff(-_wheelSteps.Add(wheel.Y));
                    break;
                }
                // ...and with rails in hand it turns the end of track placed next, a notch of the sixteen headings a step
                if (inputManager.Keyboard?.IsKeyPressed(Key.ControlLeft) == true
                    && w.Inventory.HeldItem?.Rail == RailRole.Track)
                {
                    if (wheel.Y != 0f) w.Railway.TurnLocal(Math.Sign(wheel.Y));
                    break;
                }
                if (w.LeftClick.IsBlowInFlight) break;
                var steps = _wheelSteps.Add(wheel.Y);
                if (steps == 0) break;
                w.Inventory.Scroll(steps);
                // While connected the server owns the selection: mirror the step as an intent, or
                // the next inventory sync would put the slot straight back.
                gameplay.MirrorSelection(w.Inventory.SelectedIndex);
                break;
            case true when !pauseMenuView.IsOpen && inputManager.Mouse != null:
            {
                // The amount popup takes the wheel while it is up: up for more, ten at a time with shift
                if (panelInput.Amount.IsOpen)
                {
                    panelInput.Amount.HandleScroll(_wheelSteps.Add(wheel.Y), inputManager.Keyboard?.IsKeyPressed(Key.ShiftLeft) == true
                                                             || inputManager.Keyboard?.IsKeyPressed(Key.ShiftRight) == true);
                    break;
                }
                if (panelInput.Steps.HandleScroll(inputManager.Mouse.Position, wheel.Y)) break;
                // The wheel scrolls the list only while hovering it; wheel.Y > 0 is toward the top.
                if (panelInput.Chest.HandleScroll(inputManager.Mouse.Position, wheel.Y)) break;
                var canvas = renderManager.Ui.ScreenSize;
                var p = renderManager.Ui.ToCanvas(inputManager.Mouse.Position);
                if (InventoryPanelLayout.IsOverList(p, canvas))
                {
                    var searching = !inventoryView.Search.IsEmpty;
                    var rowCount = searching
                        ? inventoryView.SearchHits(w.Inventory, w.Camera.IsCreative).Count
                        : panelInput.RowCount();
                    var delta = -wheel.Y * InventoryPanelLayout.WheelStep(GameSettings.InventoryGrid, canvas);
                    panelInput.EaseListScroll(InventoryPanelLayout.ClampedOffset(
                        panelInput.ListScroll(searching).Target + delta, InventoryView.ShapeOf(rowCount), canvas), searching);
                }
                else if (!panelInput.Chest.IsOpen)
                {
                    panelInput.Crafting.HandleScroll(inputManager.Mouse.Position, wheel.Y);
                }

                break;
            }
        }
    }

    /// <summary>A typed character: the menu fields, the chat or the [E] search field.</summary>
    internal void OnKeyChar(char c)
    {
        switch (Screen)
        {
            case AppScreen.Menu:
                menu.Type(c);
                break;
            case AppScreen.Playing when chatView.IsOpen && !pauseMenuView.IsOpen:
                chatView.Type(c);
                break;
            case AppScreen.Playing when waystoneInput.IsOpen && !pauseMenuView.IsOpen:
                waystoneInput.Type(c);
                break;
            case AppScreen.Playing when gameplay.Sign.IsOpen && !pauseMenuView.IsOpen:
                gameplay.Sign.Type(c);
                break;
            case AppScreen.Playing when gameplay.ChestFilter.IsOpen && !pauseMenuView.IsOpen:
                gameplay.ChestFilter.Type(c);
                break;
            case AppScreen.Playing when gameplay.OrbTable.Amount.IsOpen && !pauseMenuView.IsOpen:
                gameplay.OrbTable.Amount.Type(c);
                break;
            case AppScreen.Playing when gameplay.Book.Typing && !pauseMenuView.IsOpen:
                gameplay.Book.Type(c);
                break;
            case AppScreen.Playing when gameplay.Group.View.CodeFocused && !pauseMenuView.IsOpen:
                gameplay.Group.Type(c);
                break;
            case AppScreen.Playing when gameplay.Map.HasFocusedField && !pauseMenuView.IsOpen:
                gameplay.Map.Waypoints.Type(c);
                break;
            case AppScreen.Playing when inventoryView.IsOpen && !pauseMenuView.IsOpen:
                panelInput.HandleInventoryType(c);
                break;
        }
    }

    /// <summary>A pressed key goes to whatever owns the keyboard, and an editing key repeats while it is held
    /// (<see cref="Update"/>).</summary>
    internal void OnKeyDown(Key key)
    {
        _keyRepeat.Press(textKeys.Repeats(key) ? key : null);
        HandleKey(key);
    }

    /// <summary>Every frame: presses a held editing key again when it is due (<see cref="KeyRepeat"/>).</summary>
    internal void Update(double deltaTime)
    {
        if (_keyRepeat.Step(deltaTime, textKeys.Repeats) is { } key) HandleKey(key);
    }

    // The chat and [E] panel keys while playing, the menu control keys on the main menu
    private void HandleKey(Key key)
    {
        if (Screen == AppScreen.Playing)
        {
            if (chatView.IsOpen && !pauseMenuView.IsOpen)
                chatInput.HandleChatKey(key);
            else if (waystoneInput.IsOpen && !pauseMenuView.IsOpen)
                waystoneInput.HandleKey(key);
            else if (arcanaInput.IsOpen && !pauseMenuView.IsOpen)
                arcanaInput.HandleKey(key);
            else if (gameplay.Sign.IsOpen && !pauseMenuView.IsOpen)
                gameplay.Sign.HandleKey(key);
            else if (gameplay.ChestFilter.IsOpen && !pauseMenuView.IsOpen)
                gameplay.ChestFilter.HandleKey(key);
            else if (gameplay.OrbTable.Amount.IsOpen && !pauseMenuView.IsOpen)
                gameplay.OrbTable.Amount.HandleKey(key);
            else if (gameplay.Book.Typing && !pauseMenuView.IsOpen)
                gameplay.Book.HandleKey(key);
            else if (inventoryView.IsOpen && !pauseMenuView.IsOpen)
                panelInput.HandleInventoryKey(key);
            else if (gameplay.Group.View.CodeFocused && !pauseMenuView.IsOpen)
                gameplay.Group.HandleKey(key);
            else if (gameplay.Map.HasFocusedField && !pauseMenuView.IsOpen)
                gameplay.Map.Waypoints.HandleKey(key);
            else if (key is Key.Enter or Key.KeypadEnter && ActiveWorld is { } world)
                gameplay.RequestRespawn(world);
            return;
        }
        if (Screen != AppScreen.Menu) return;
        // Caret, selection, word and clipboard keys edit the focused field; Up and Down jump to its ends
        if (menu.View.FocusedField is { } field && textKeys.TryHandle(field, key, upDownJump: true, out _))
            return;
        var menuKey = key switch
        {
            Key.Backspace => MenuKey.Backspace,
            Key.Tab => MenuKey.Tab,
            Key.Enter or Key.KeypadEnter => MenuKey.Enter,
            Key.Escape => MenuKey.Escape,
            _ => (MenuKey?)null,
        };
        switch (menuKey)
        {
            case null:
                return;
            case MenuKey.Escape when menuInput.DismissPrompt():
                return;
            // ESC leaves the settings page; a live slider drag is saved like a release would
            case MenuKey.Escape when menu.View.Page == MainMenuPage.Settings:
            {
                if (settingsMenuView.DragRow.HasValue)
                    GameSettings.Save();
                settingsMenuView.DragRow = null;
                break;
            }
        }

        Program.HandleMenuAction(menu.Key(menuKey.Value));
    }
}
