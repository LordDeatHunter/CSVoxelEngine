using System;
using System.IO;
using Silk.NET.Maths;
using Silk.NET.Input;
using VoxelEngine.App.Navigation;
using VoxelEngine.Interaction;
using VoxelEngine.Magic;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Player.Ledge;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;
using VoxelEngine.VisualTest;

namespace VoxelEngine.App;

/// <summary>A playing world's per-frame polled input, in frame order: the chat, debug, HUD, screenshot, player-list, ESC and [E] keys, the hotbar keys and throws, the right-click use/place/charge chain (a spell table's claim opens the spell builder, a waystone's the waystone screen, a hammer on a stacked anvil its recipe list), then (unless paused) the world update, the chat clock, mining and the middle-click pick. An open [E] panel, spell builder, waystone screen or anvil recipe list owns the mouse (<see cref="PanelOpen"/>), and an open chat frees the cursor so its links and input can be clicked (<see cref="SyncChatCursor"/>). Owns the input edges and the right-click repeat timer. Owned by Program; main thread only.</summary>
internal sealed class GameplayInput
{
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly InventoryView inventoryView;
    private readonly ChatView chatView;
    private readonly PauseMenuView pauseMenuView;
    private readonly InventoryPanelInput panelInput;
    private readonly ArcanaInput arcanaInput;
    private readonly WaystoneInput waystoneInput;
    private readonly MenuInput menuInput;
    private readonly ClientSession session;
    private readonly DevDiagnostics diagnostics;

    private bool hudVisible = true;
    private bool screenshotRequested;
    private bool f1WasPressed;
    private bool f2WasPressed;
    private bool tabHeld;
    private bool xWasPressed;
    private bool qWasPressed;
    private bool fWasPressed;
    private bool rightWasDown;
    // No click on a ledge, and a button held there stays spent until it is let go
    private readonly LedgeHands ledgeHands = new();
    private bool middleWasPressed;
    private bool eWasPressed;
    private bool enterWasPressed;
    private bool chatWasOpen;
    private bool slashWasPressed;
    private bool escWasPressed;
    private bool deathScreenWasUp;
    // Whether the chat freed the cursor: SyncChatCursor acts only when the chat's open state moves off it
    private bool chatCursorFree;

    // TODO: move this to player class
    private const double MAX_PLACE_TIMER = 0.2;
    private static double placeTimer = MAX_PLACE_TIMER;

    internal GameplayInput(InputManager inputManager, RenderManager renderManager, InventoryView inventoryView, ChatView chatView, PauseMenuView pauseMenuView, InventoryPanelInput panelInput, ArcanaInput arcanaInput, WaystoneInput waystoneInput, MenuInput menuInput, ClientSession session, DevDiagnostics diagnostics)
    {
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.inventoryView = inventoryView;
        this.chatView = chatView;
        this.pauseMenuView = pauseMenuView;
        this.panelInput = panelInput;
        this.arcanaInput = arcanaInput;
        this.waystoneInput = waystoneInput;
        this.menuInput = menuInput;
        this.session = session;
        this.diagnostics = diagnostics;
        Scene = new SceneInput(inputManager);
        Forge = new ForgeInput(inputManager, renderManager, session);
        SideConfig = new SideConfigInput(inputManager, renderManager, session);
        OrbTable = new OrbTableInput(inputManager, renderManager, session, panelInput);
        StationTools = new StationToolsInput(inputManager, renderManager, session);
        Sign = new SignInput(inputManager, renderManager, session);
        ChestFilter = new ChestFilterInput(inputManager, renderManager, session);
        CompassPanel = new CompassPanelInput(inputManager, renderManager);
        Fishing = new FishingInput(inputManager, renderManager, session);
        Book = new BookInput(inputManager, renderManager, session);
        Group = new GroupInput(renderManager, session);
        QuestBook = new QuestBookInput(inputManager, renderManager, session, Group);
        Map = new MapInput(inputManager, renderManager, session, chatView, Group);
        QuestBook.View.Group = session.Group;
        Map.View.Group = session.Group;
    }

    /// <summary>The group button and card, shared by the quest book and the map screen.</summary>
    internal GroupInput Group { get; }

    /// <summary>The anvil's recipe list, opened by a hammer's right-click on an anvil holding a metal stack.</summary>
    internal ForgeInput Forge { get; }

    /// <summary>The wrench's side configuration, opened by a wrench's right-click on a pipe, a stamp mill or a sawmill.</summary>
    internal SideConfigInput SideConfig { get; }

    /// <summary>The orb table's screen, opened by a right-click on an orb table with no orb in hand that goes on it.</summary>
    internal OrbTableInput OrbTable { get; }

    /// <summary>A crafting station's window of tools, opened by a crouched right-click on it.</summary>
    internal StationToolsInput StationTools { get; }

    /// <summary>The sign's edit screen, opened by an empty hand's right-click on a sign.</summary>
    internal SignInput Sign { get; }

    /// <summary>The magnifying glass's chest search, opened by its right-click.</summary>
    internal ChestFilterInput ChestFilter { get; }

    /// <summary>The compass's icon switches, opened by a crouched right-click with it.</summary>
    internal CompassPanelInput CompassPanel { get; }

    // Whether something typed goes into a text field
    private bool FieldFocused => (inventoryView.IsOpen && inventoryView.Focus != InventoryFocus.None)
        || waystoneInput.HasFocusedField || chatView.IsOpen || OverlayFieldFocused || Book.Typing || TypingScreenUp;

    /// <summary>Whether the player is in the middle of something on the screen that a change of its look would disturb: a text
    /// field in use, a drag or a held button on an open page.</summary>
    internal bool MidGesture => FieldFocused || inventoryView.Drag is { Lifted: true }
        || (panelInput.PointerHeld() && (PanelOpen || pauseMenuView.IsOpen));

    // Whether a screen with a text field that always has the keyboard is up
    private bool TypingScreenUp => Sign.IsOpen || ChestFilter.IsOpen;

    /// <summary>The fishing rod in hand: its bait menu, the cast and the reel minigame's buttons.</summary>
    internal FishingInput Fishing { get; }

    /// <summary>The Codex Arcana in hand: its scans and its menu.</summary>
    internal BookInput Book { get; }

    /// <summary>The [P] quest book.</summary>
    internal QuestBookInput QuestBook { get; }

    /// <summary>The view a scene takes over.</summary>
    private SceneInput Scene { get; }

    /// <summary>The [M] map screen.</summary>
    internal MapInput Map { get; }

    private World? ActiveWorld => Program.ActiveWorld;

    /// <summary>A panel owns the mouse: the [E] panel, the spell builder, the waystone screen, the anvil's recipe list,
    /// the rod's bait menu, the quest book or the map screen is open.</summary>
    /// <summary>Whether a screen that owns the mouse is up.</summary>
    internal bool PanelOpen => inventoryView.IsOpen || arcanaInput.IsOpen || waystoneInput.IsOpen || Forge.IsOpen
                              || SideConfig.IsOpen || OrbTable.IsOpen || StationTools.IsOpen || CompassPanel.IsOpen || TypingScreenUp || Fishing.MenuOpen || Book.MenuOpen || QuestBook.IsOpen || Map.IsOpen;

    // Whether Enter or "/" may open the chat: from play, or over the map or the quest book, which only draw under it (not
    // while a field over them is typing). Any other panel owns the keyboard.
    private bool ChatMayOpen => !PanelOpen || (QuestBook.IsOpen || Map.IsOpen) && !OverlayFieldFocused;

    // Whether a text field over the map or the quest book has the keyboard: the group card's code, a waypoint's name or the
    // waypoint search
    private bool OverlayFieldFocused => Group.View.CodeFocused || Map.HasFocusedField;

    /// <summary>Whether the world holds still this frame (singleplayer only: a server keeps ticking, so a connected
    /// client's body keeps falling, swimming and being hit behind any menu): the pause menu is up, or (with
    /// <see cref="GameSettings.PauseInPanels"/> on) the [E] panel, quest book or map is open. An open chest panel only
    /// freezes the world once the lid has finished swinging open, so the lid animation and its sound still play out.</summary>
    private bool SimulationFrozen(World w) =>
        !w.IsClientMode
        && (pauseMenuView.IsOpen
            || (GameSettings.PauseInPanels
                && (QuestBook.IsOpen || Map.IsOpen || (inventoryView.IsOpen && ChestSettled(w)))));

    // True unless the panel is a chest whose lid is still opening (a lantern panel has no lid)
    private static bool ChestSettled(World w) =>
        w.ChestPanel.OpenCell is not { } c || w.Openables.ChestLids.IsFullyOpen(c.X, c.Y, c.Z);

    /// <summary>Whether the HUD draws (F1).</summary>
    internal bool HudVisible => hudVisible;

    /// <summary>
    /// Saves this frame as a screenshot when one is due: the scripted step's (to its path) or an F2 press's (to
    /// <see cref="ScreenshotPaths.Directory"/>), each cleared once taken. Call after the frame is drawn.
    /// </summary>
    internal void CaptureScreenshotIfDue(VisualDirector? director, Vector2D<int> framebuffer)
    {
        var scripted = director?.TakeScreenshot == true;
        if (!scripted && !screenshotRequested) return;
        var path = scripted ? director!.ScreenshotPath : Path.Combine(ScreenshotPaths.Directory,
            ScreenshotPaths.NameFor(DateTime.Now));
        if (scripted) director!.TakeScreenshot = false;
        else screenshotRequested = false;
        var pixels = VisualCapture.ReadPixels(renderManager.gl, framebuffer.X, framebuffer.Y);
        VisualCapture.QueueSave(pixels, framebuffer.X, framebuffer.Y, path);
    }

    /// <summary>Whether Tab holds the player list up this frame.</summary>
    internal bool TabHeld => tabHeld;

    /// <summary>Drops the input edges and the repeat timer a world switch must not carry over (<see cref="Program"/>'s ResetWorldViews).</summary>
    internal void ResetEdges()
    {
        escWasPressed = eWasPressed = qWasPressed = fWasPressed = rightWasDown = middleWasPressed = false;
        deathScreenWasUp = chatCursorFree = false;
        placeTimer = MAX_PLACE_TIMER;
        ledgeHands.Reset();
        Scene.Reset();
        Sign.View.Close();
        ChestFilter.View.Close();
        CompassPanel.View.Close();
        QuestBook.View.ResetForNewWorld();
        Map.View.ResetForNewWorld();
    }

    /// <summary>Whether the death screen is up: the player is down and every game input stands aside for it.</summary>
    internal bool DeathScreenUp(World w) => session.RespawnPromptOf(w).IsShowing;

    /// <summary>The player chose RESPAWN (the button or Enter): a no-op unless the death screen is up.</summary>
    internal void RequestRespawn(World w)
    {
        if (DeathScreenUp(w))
            session.RequestRespawn(w);
    }

    /// <summary>On the frame the death screen appears or goes away: puts every other view down and frees or recaptures the cursor and the look.</summary>
    private void SyncDeathScreen(World w, bool up)
    {
        if (up) CloseScreens();
        w.Camera.SuppressLook = up;
        inputManager.Mouse?.Cursor.CursorMode = up ? CursorMode.Normal : CursorMode.Disabled;
    }

    // Puts the chat, every panel and the pause menu away
    private void CloseScreens()
    {
        chatView.Close();
        panelInput.SetInventoryOpen(false);
        arcanaInput.SetOpen(false);
        waystoneInput.Close();
        Forge.Close();
        SideConfig.Close();
        OrbTable.Close();
        StationTools.Close();
        Sign.Close();
        ChestFilter.Close();
        CompassPanel.Close();
        Fishing.CloseMenu();
        Book.CloseMenu();
        QuestBook.Close();
        Map.Close();
        menuInput.SetPauseMenu(PauseMenuPage.Closed);
    }

    // A frame of a scene: the world runs on with no key and no button in it, and every key counts as held, so none that is
    // still down as the scene ends is taken for a fresh press
    private void UpdateInScene(World w, double deltaTime)
    {
        escWasPressed = eWasPressed = qWasPressed = fWasPressed = xWasPressed = enterWasPressed = slashWasPressed = true;
        rightWasDown = middleWasPressed = true;
        tabHeld = false;
        chatWasOpen = chatCursorFree = false;
        FrameProfiler.End(ProfileSection.ProgramUpdate);
        w.Update((float)deltaTime, null);
        chatView.Update((float)deltaTime);
        if (w.LocalPlayer.TakeDeathMessage() is { } death)
            chatView.AddSystem(death);
    }

    /// <summary>
    /// On the frame the chat opens or closes: the chat frees the cursor and holds the look, so its links and its input
    /// can be clicked. A close hands the cursor back only when nothing else owns it: the death screen, a panel and the
    /// pause menu set their own.
    /// </summary>
    private void SyncChatCursor(World w)
    {
        var open = chatView.IsOpen;
        if (open == chatCursorFree) return;
        chatCursorFree = open;
        if (!open && (DeathScreenUp(w) || PanelOpen || pauseMenuView.IsOpen)) return;
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }

    /// <summary>A right-button release: the next press uses or places at once.</summary>
    internal void ResetPlaceTimer() => placeTimer = MAX_PLACE_TIMER;

    /// <summary>Selects a hotbar slot at once, as the wheel does, and tells the server once: a held key asks every frame,
    /// and a client drops the snapshots answering any intent but its newest, so an intent a frame would hold the switch
    /// back until the key is let go and the last answer is in.</summary>
    private void RequestSelectHotbar(int index)
    {
        var w = ActiveWorld!;
        if (w.LeftClick.IsBlowInFlight || w.Inventory.SelectedIndex == index) return;
        w.Inventory.Select(index);
        MirrorSelection(index);
    }

    /// <summary>
    /// After a local selection change (the wheel, a number key), tells the server about it while connected,
    /// since the server owns the selection and its next inventory sync would otherwise revert the
    /// slot. Nothing to do in singleplayer.
    /// </summary>
    internal void MirrorSelection(int index) => session.SendInventoryIntent(InventoryIntent.Select(index));

    /// <summary>
    /// Steps the held staff's selected spell slot (Left Ctrl + wheel). The cycle is predicted
    /// locally, like the wheel's hotbar step; while connected the absolute slot goes out as an
    /// intent and the server's snapshot keeps or reverts it. In singleplayer the send returns false
    /// and the local change stands.
    /// </summary>
    internal void RequestCycleStaff(int step)
    {
        if (ActiveWorld is not { } w || !HeldStaff.TryCycle(w.Inventory, step, out var selected)) return;
        session.SendInventoryIntent(InventoryIntent.SelectStaffSlot(selected));
    }

    /// <summary>Swaps the selected hotbar slot with the offhand: applied here at once and, while connected, sent as the
    /// intent the server replays against its own copy.</summary>
    private void RequestSwapHands()
    {
        if (!ActiveWorld!.Inventory.SwapHands()) return;
        session.SendInventoryIntent(InventoryIntent.SwapHands());
    }

    /// <summary>Throws the held item: a server intent while connected, a local throw otherwise. An empty
    /// hand throws nothing, so it sends nothing and makes no sound.</summary>
    private void RequestThrowSelected(bool wholeStack)
    {
        if (ActiveWorld!.Inventory.SelectedCount <= 0) return;
        if (!session.SendInventoryIntent(InventoryIntent.Drop(wholeStack)))
            ActiveWorld!.Throws.ThrowSelected(wholeStack);
    }

    private bool CtrlHeld => inputManager.Keyboard?.IsKeyPressed(Key.ControlLeft) == true
                             || inputManager.Keyboard?.IsKeyPressed(Key.ControlRight) == true;

    private bool ShiftHeld => inputManager.Keyboard?.IsKeyPressed(Key.ShiftLeft) == true
                              || inputManager.Keyboard?.IsKeyPressed(Key.ShiftRight) == true;

    /// <summary>The playing frame's input after the network pump: from the input shell through the pause-gated world update. <paramref name="w"/> is the playing world.</summary>
    internal void Update(World w, double deltaTime)
    {
        FrameProfiler.Begin(ProfileSection.ProgramUpdate);

        placeTimer = Math.Min(MAX_PLACE_TIMER, placeTimer + deltaTime);

        // The death screen owns the player while it is up: no keys, clicks or look reach the world
        var deathUp = DeathScreenUp(w);
        // From the first dead frame, while the body still falls, nothing attacks, uses or places
        var downed = session.RespawnPromptOf(w).IsDead;
        if (deathUp != deathScreenWasUp)
        {
            deathScreenWasUp = deathUp;
            SyncDeathScreen(w, deathUp);
        }

        // A scene that took the view takes the input too
        switch (Scene.Update(w, (float)deltaTime))
        {
            case SceneInput.Frame.Began:
                CloseScreens();
                inputManager.Mouse?.Cursor.CursorMode = CursorMode.Disabled;
                w.Camera.SuppressLook = false;
                GiveUpHands(w);
                goto case SceneInput.Frame.Held;
            case SceneInput.Frame.Held:
                UpdateInScene(w, deltaTime);
                return;
        }

        // Enter opens the chat where it may (ChatMayOpen), so it is never a hotkey while a panel with keys of
        // its own, the pause menu or the chat itself already owns the keyboard. The chat must also have been
        // closed on the previous frame, or the Enter that just sent a line would reopen it at once.
        var enterPressed = inputManager.Keyboard?.IsKeyPressed(Key.Enter) == true
            || inputManager.Keyboard?.IsKeyPressed(Key.KeypadEnter) == true;
        if (enterPressed && !enterWasPressed && !chatWasOpen && !chatView.IsOpen && !pauseMenuView.IsOpen
            && ChatMayOpen && !deathUp)
            chatView.Open();
        enterWasPressed = enterPressed;
        chatWasOpen = chatView.IsOpen;

        // "/" opens the chat with the slash already typed, ready for a command
        var slashPressed = inputManager.Keyboard?.IsKeyPressed(Key.Slash) == true;
        if (slashPressed && !slashWasPressed && !chatView.IsOpen && !pauseMenuView.IsOpen
            && ChatMayOpen && !deathUp)
        {
            chatView.Open();
            chatView.Input.Insert("/");
        }
        slashWasPressed = slashPressed;

        var xPressed = inputManager.Keyboard?.IsKeyPressed(Key.X) == true;
        if (xPressed && !xWasPressed && !chatView.IsOpen && inventoryView.Focus == InventoryFocus.None
            && !waystoneInput.HasFocusedField && !OverlayFieldFocused && !Book.Typing && !TypingScreenUp)
        {
            diagnostics.DebugEnabled = !diagnostics.DebugEnabled;
            Log.WriteLine($"Debug {(diagnostics.DebugEnabled ? "ON" : "OFF")}");
        }
        xWasPressed = xPressed;

        // F1 toggles the HUD (the screenshot path's hideHud); F2 saves a PNG beside the saves
        var f1Pressed = inputManager.Keyboard?.IsKeyPressed(Key.F1) == true;
        if (f1Pressed && !f1WasPressed)
            hudVisible = !hudVisible;
        f1WasPressed = f1Pressed;

        var f2Pressed = inputManager.Keyboard?.IsKeyPressed(Key.F2) == true;
        if (f2Pressed && !f2WasPressed)
            screenshotRequested = true;
        f2WasPressed = f2Pressed;

        // Tab lists who is online while it is held (a server session; the chat owns Tab otherwise)
        tabHeld = inputManager.Keyboard?.IsKeyPressed(Key.Tab) == true
                  && !chatView.IsOpen && !pauseMenuView.IsOpen && !PanelOpen;

        // ESC toggles the pause menu instead of closing the game: first press opens it,
        // ESC on the settings page steps back to the main page, ESC there resumes the game.
        // An open [E] panel or chat is closed first so they never overlap the menu.
        var escPressed = inputManager.Keyboard?.IsKeyPressed(Key.Escape) == true;
        if (escPressed && !escWasPressed && !deathUp)
        {
            if (chatView.IsOpen)
                chatView.Close();
            // The amount and steps popups close before the panel under it
            else if (panelInput.Amount.IsOpen)
                panelInput.Amount.Close();
            else if (inventoryView.Steps.IsOpen)
                inventoryView.Steps.Close();
            else if (inventoryView.IsOpen)
                panelInput.SetInventoryOpen(false);
            else if (arcanaInput.IsOpen)
                arcanaInput.SetOpen(false);
            else if (waystoneInput.IsOpen)
                waystoneInput.Back();
            else if (Sign.IsOpen)
                Sign.Finish();
            else if (ChestFilter.IsOpen)
                ChestFilter.Close();
            else if (CompassPanel.IsOpen)
                CompassPanel.Close();
            else if (Forge.IsOpen)
                Forge.Close();
            else if (SideConfig.IsOpen)
                SideConfig.Close();
            else if (OrbTable.IsOpen)
                OrbTable.Back();
            else if (StationTools.IsOpen)
                StationTools.Close();
            else if (Fishing.MenuOpen)
                Fishing.CloseMenu();
            else if (Book.MenuOpen)
                Book.CloseMenu();
            // An open group card closes before the screen under it
            else if (Group.IsOpen && (QuestBook.IsOpen || Map.IsOpen))
                Group.View.Close();
            else if (QuestBook.IsOpen)
                QuestBook.Close();
            // The waypoint popup and list step back before the map under them closes
            else if (Map.IsOpen)
            {
                if (!Map.Back()) Map.Close();
            }
            else if (!menuInput.DismissPrompt()) switch (pauseMenuView.Page)
            {
                case PauseMenuPage.Closed:
                case PauseMenuPage.Settings:
                    menuInput.SetPauseMenu(PauseMenuPage.Main);
                    break;
                default:
                    menuInput.SetPauseMenu(PauseMenuPage.Closed);
                    break;
            }
        }
        escWasPressed = escPressed;

        // Every chat open (Enter, '/') and close (Enter in the event pump, ESC, the death sync) of the frame has happened by
        // now, and a panel that opens later in the frame sets its own cursor
        SyncChatCursor(w);

        menuInput.SyncWindowSettings();
        menuInput.TrackSettingsDrag();

        // A scrollbar thumb drag tracks the cursor every frame; only MouseUp (or closing the
        // panel) ends it, so there is deliberately no button-released branch here.
        if (inventoryView.IsOpen && inventoryView.ThumbDragGrab is { } grab && inputManager.Mouse != null)
        {
            var canvas = renderManager.Ui.ScreenSize;
            var p = renderManager.Ui.ToCanvas(inputManager.Mouse.Position);
            var value = InventoryPanelLayout.OffsetForThumbTop(
                p.Y - grab, InventoryView.ShapeOf(inventoryView.ThumbDragRowCount), canvas);
            panelInput.SetListScroll(value, !inventoryView.Search.IsEmpty);
        }
        // ...and so does a row drag, which lifts once the pointer leaves the press
        if (inventoryView.IsOpen)
            panelInput.RowDrag.Track();

        // The [E] panel owns the mouse: clicks equip, hotbar keys rest, and the world runs on.
        // While a text field has focus, E is typing, not a close.
        var ePressed = inputManager.Keyboard?.IsKeyPressed(Key.E) == true;
        if (ePressed && !eWasPressed && !pauseMenuView.IsOpen && !chatView.IsOpen && !downed
            && inventoryView.Focus == InventoryFocus.None && !waystoneInput.HasFocusedField && !OverlayFieldFocused
            && !Book.Typing && !TypingScreenUp)
        {
            // E closes an open spell builder, waystone screen or anvil recipe list rather than opening the [E] panel over it
            if (arcanaInput.IsOpen)
                arcanaInput.SetOpen(false);
            else if (waystoneInput.IsOpen)
                waystoneInput.Close();
            else if (CompassPanel.IsOpen)
                CompassPanel.Close();
            else if (Forge.IsOpen)
                Forge.Close();
            else if (SideConfig.IsOpen)
                SideConfig.Close();
            else if (OrbTable.IsOpen)
                OrbTable.Back();
            else if (StationTools.IsOpen)
                StationTools.Close();
            else if (Fishing.MenuOpen)
                Fishing.CloseMenu();
            else if (Book.MenuOpen)
                Book.CloseMenu();
            else if (QuestBook.IsOpen)
                QuestBook.Close();
            else if (Map.IsOpen)
                Map.Close();
            else
                panelInput.SetInventoryOpen(!inventoryView.IsOpen);
        }
        eWasPressed = ePressed;

        // P toggles the quest book from a clean play state; with the book up, P closes it
        // (neither while a field over them is typing)
        QuestBook.Update(w, !chatView.IsOpen && !pauseMenuView.IsOpen && !deathUp && !OverlayFieldFocused
                            && (QuestBook.IsOpen || !PanelOpen));
        // M toggles the map screen the same way
        Map.Update(w, !chatView.IsOpen && !pauseMenuView.IsOpen && !deathUp && !OverlayFieldFocused
                      && (Map.IsOpen || !PanelOpen));

        var qPressed = inputManager.Keyboard?.IsKeyPressed(Key.Q) == true;
        var fPressed = inputManager.Keyboard?.IsKeyPressed(Key.F) == true;
        // With the panel open, the number keys put the hovered row into that hotbar slot instead
        // (the equip a click on the slot performs with the row selected)
        panelInput.AssignHoveredRowToHotbar(
            inventoryView.IsOpen && inventoryView.Focus == InventoryFocus.None && !pauseMenuView.IsOpen);

        if (!PanelOpen && !pauseMenuView.IsOpen && !chatView.IsOpen && !downed)
        {
            // 1-10 grabs the hotbar slot directly; scroll still walks it one step at a time
            for (var i = 0; i < InventoryPanelInput.NumberKeys.Length; i++)
                if (inputManager.Keyboard?.IsKeyPressed(InventoryPanelInput.NumberKeys[i]) == true)
                    RequestSelectHotbar(i);

            // One throw per press, so holding Q doesn't empty the slot; Ctrl+Q throws the stack
            if (qPressed && !qWasPressed) RequestThrowSelected(CtrlHeld);

            // F swaps the selected slot with the offhand, once per press
            if (fPressed && !fWasPressed) RequestSwapHands();
        }
        // With the panel open, Q throws the item under the pointer instead, Shift + Q all of it and Ctrl + Q
        // asks how many (the amount popup, which then owns the keyboard so Q rests)
        else if (qPressed && !qWasPressed && inventoryView.IsOpen && inventoryView.Focus == InventoryFocus.None
                 && !pauseMenuView.IsOpen && !chatView.IsOpen && !downed)
            panelInput.RowDrag.ThrowHovered(StackShares.Of(ShiftHeld, CtrlHeld));
        // The latch tracks the key every frame, gated or not: a Q typed into the chat or the search
        // field must not read as a fresh press the moment the field lets the keyboard go.
        qWasPressed = qPressed;
        fWasPressed = fPressed;
        FrameProfiler.End(ProfileSection.ProgramUpdate);

        // Right-click use/place does real work (raycast plus a synchronous remesh on bucket
        // pours and single-block placements), so it gets its own span instead of hiding in
        // the input shell. The block interaction always runs first, on the press edge and then
        // on the repeat timer; a throwable only starts charging when nothing claimed the click,
        // so a mudball cooks on a lit campfire instead of sailing over it. Hold to charge,
        // release to throw.
        var rightDown = inputManager.Mouse?.IsButtonPressed(MouseButton.Right) == true;
        // A fish on the line takes both buttons for the reel minigame: neither uses, places nor breaks meanwhile
        var reeling = FishingInput.Reeling(w);
        if (reeling)
        {
            var free = !PanelOpen && !pauseMenuView.IsOpen && !chatView.IsOpen && !downed;
            free &= !w.Camera.HandsTaken;
            Fishing.UpdateReel(w, free && inputManager.Mouse?.IsButtonPressed(MouseButton.Left) == true, free && rightDown);
        }
        else
            Fishing.ResetReel();
        var rightHeld = rightDown && !reeling && !PanelOpen && !pauseMenuView.IsOpen && !chatView.IsOpen && !downed
                        && ledgeHands.MayRightAct(w.Camera.HandsTaken);
        var rightPressed = rightHeld && !rightWasDown;
        // A crouched click on a saddled mount takes a saddle off before anything in hand acts, a rod or a book included
        var saddleClick = rightHeld && w.RightClick.Taming.ClaimsSaddleClick(w.LocalPlayer.LocalContext(), World.InteractionReach);
        // A crucible pours into a mold only while the button is held (CastingManager)
        w.RightClick.SetUseHeld(rightHeld);
        Book.Update(w, rightHeld && !saddleClick);
        switch (rightHeld)
        {
            // A press that set a ghost down is spent, whatever is in hand
            case true when Book.GhostHoldsRight:
                break;
            // A raised guard holds for as long as the button does: no repeated use or placement under it
            case true when w.LocalPlayer.Guard.Held:
                break;
            // So does a pour: the press bound it, and repeating the click would only bind it again
            case true when w.RightClick.PourHoldCell != null:
                break;
            // And a tap: latex runs for as long as the button stays down on the hole
            case true when w.RightClick.TapHole != null:
                break;
            // And a milking, for as long as it stays down on the animal
            case true when w.RightClick.MilkedAnimal != null:
                break;
            // Nor does a hold whose use emptied the hand go on with whatever a bare hand would do there
            case true when w.RightClick.IsHoldSpent:
                break;
            case true when w.RightClick.IsUseCharging:
                w.RightClick.UpdateUseCharge((float)deltaTime);
                break;
            // A spell being charged holds until the button is let go; a charge that broke does nothing more this hold
            case true when w.RightClick.Charge.IsCharging || w.RightClick.Charge.DroppedThisHold:
                break;
            case true when w.Throws.IsThrowCharging:
                w.Throws.UpdateThrowCharge((float)deltaTime);
                break;
            case true when Fishing.IsCharging:
                Fishing.UpdateCharge(w, (float)deltaTime);
                break;
            case true when rightPressed || placeTimer >= MAX_PLACE_TIMER:
            {
                placeTimer = 0;
                // A rod in hand claims the click from every block: the bait menu, a reel or the wind-up, once per press
                if (FishingInput.HoldsRod(w) && !saddleClick)
                {
                    if (rightPressed) Fishing.Press(w);
                    break;
                }
                // So does the open book: its hold scans, its click opens its menu or fixes the outline it shows (BookInput)
                if (Book.ClaimsRight(w) && !saddleClick) break;
                // And a compass while crouching, for its panel. Ctrl counts in the air and the water too, where it does
                // not crouch
                if ((w.Camera.IsSneaking || CtrlHeld) && CompassPanelInput.HoldsCompass(w) && !saddleClick)
                {
                    if (rightPressed) CompassPanel.Open(w);
                    break;
                }
                // And a clock the same way, for its other face
                if ((w.Camera.IsSneaking || CtrlHeld) && ClockInput.HoldsClock(w) && !saddleClick)
                {
                    if (rightPressed) ClockInput.SwitchFace();
                    break;
                }
                FrameProfiler.Begin(ProfileSection.UsePlace);
                // A timed use (use.seconds) charges instead of firing on the click, and runs only
                // when the hold completes, but only once no block under the crosshair claimed the click
                // (a chest opens, not a bandage); anything else uses or places on the click
                var claimed = w.RightClick.TryUseOrBeginCharge(World.InteractionReach, out var outcome);
                FrameProfiler.End(ProfileSection.UsePlace);
                // A spell table opens the builder on this side only (the click itself changes nothing), on a press: a
                // held staff that swept onto it is told why its cast stopped instead
                if (outcome == RightClickOutcome.SpellTable && rightPressed)
                    arcanaInput.OpenFromStation(w);
                else if (outcome == RightClickOutcome.SpellTable && HeldStaff.TryGet(w.Inventory, out _, out _))
                    w.RightClick.Refusals.Tell(CastRefusalNotice.SpellTableText, w.Hud.Toast);
                // A chest opens its panel beside the [E] list (the click itself changes nothing here)
                if (outcome == RightClickOutcome.Lantern)
                    panelInput.Chest.OpenLantern(w, w.RightClick.Lantern.Instance, w.RightClick.Lantern.Cell);
                if (outcome == RightClickOutcome.Container)
                    panelInput.Chest.Open(w, w.RightClick.LastContainerCell);
                // A workbench opens the [E] panel on its crafting page
                if (outcome == RightClickOutcome.Workbench && rightPressed)
                    panelInput.OpenCraftingPage();
                // A chest cart opens the same panel on its chest
                if (outcome == RightClickOutcome.Rail && rightPressed && w.Railway.Clicks.ChestCartClicked is { } chestCart)
                    panelInput.Chest.OpenCart(w, chestCart);
                // So do the chests a tamed mount carries
                if (outcome == RightClickOutcome.Station && rightPressed && w.RightClick.Taming.ChestsClicked is > 0 and var chests)
                    panelInput.Chest.OpenMount(w, chests);
                // A waystone is discovered and its screen opened here (the click itself changes nothing)
                if (outcome == RightClickOutcome.Waystone)
                    waystoneInput.OpenFromStation(w, w.RightClick.LastWaystoneCell);
                // A hammer on an anvil holding a metal stack opens its recipe list (the click itself changes nothing)
                if (outcome == RightClickOutcome.Forge)
                    Forge.Open(w, w.RightClick.LastForgeCell);
                // A wrench on a pipe or a machine opens its side configuration the same way
                if (outcome == RightClickOutcome.SideConfig && rightPressed)
                    SideConfig.Open(w, w.RightClick.LastSideConfigCell);
                // An orb table opens its screen
                if (outcome == RightClickOutcome.OrbTable && rightPressed)
                    OrbTable.Open(w, w.RightClick.LastOrbTableCell);
                // A crouched click on a workbench opens the window of the tools on it
                if (outcome == RightClickOutcome.StationTools && rightPressed)
                    StationTools.Open(w, w.RightClick.LastStationToolsCell);
                // An empty hand on a sign opens it to write
                if (outcome == RightClickOutcome.Sign && rightPressed)
                    Sign.Open(w, w.RightClick.LastSignCell);
                // A magnifying glass opens its chest search
                if (outcome == RightClickOutcome.ChestFilter && rightPressed)
                    ChestFilter.Open(w);
                // An empty hand on a smeltery opens its metal list the same way
                if (outcome == RightClickOutcome.MetalList && rightPressed)
                    Forge.OpenMetals(w, w.RightClick.LastMetalListCell);
                // A tower altar says what the click came to, once per press: a held button repeats the use on the
                // place timer (harmless, the ritual's start is idempotent) but must not repeat the toast
                if (outcome == RightClickOutcome.Altar && rightPressed)
                    w.Hud.Toast.Show(TowerReadout.AltarToast(w.RightClick.LastAltarVerdict));
                // ...and so does a garden's gate that stays shut
                if (outcome == RightClickOutcome.GardenGate && rightPressed
                    && GardenGateToast.Of(w.RightClick.LastGateAnswer) is { } gateToast)
                    w.Hud.Toast.Show(gateToast);
                // Nothing in the main hand claimed the click and something in hand guards: raise it, on the press or
                // as soon as a button already held gets something to guard with
                if (outcome == RightClickOutcome.Guard)
                {
                    w.LocalPlayer.Guard.Begin();
                    break;
                }
                if (!claimed)
                    w.Throws.TryBeginThrowCharge();
                break;
            }
            case false when w.LocalPlayer.Guard.Held:
                w.LocalPlayer.Guard.End();
                break;
            case false when Fishing.IsCharging:
                // Only a button really let go casts; a menu or chat taking it lowers the rod
                if (rightDown) Fishing.CancelCharge(w);
                else Fishing.ReleaseCharge(w);
                placeTimer = 0;
                break;
            case false when w.RightClick.Charge.IsCharging:
                // Only a button really let go casts; a menu or chat taking it drops the charge
                if (rightDown) w.RightClick.Charge.Cancel();
                else w.RightClick.Charge.Release();
                placeTimer = 0;
                break;
            case false when w.Throws.IsThrowCharging || w.RightClick.IsUseCharging:
            {
                FrameProfiler.Begin(ProfileSection.UsePlace);
                // Only a button really let go releases (a drawn bow shoots); a menu or chat taking it lowers
                if (w.RightClick.IsUseCharging && rightDown)
                    w.RightClick.CancelUseCharge();
                else if (w.RightClick.IsUseCharging)
                    w.RightClick.ReleaseUseCharge();
                else
                    w.Throws.ReleaseThrow();
                placeTimer = 0;
                FrameProfiler.End(ProfileSection.UsePlace);
                break;
            }
        }
        rightWasDown = rightDown;
        arcanaInput.Update(w);
        waystoneInput.Update(w);
        // The pause menu takes the cursor over from the recipe list, which only steps aside
        if (pauseMenuView.IsOpen)
        {
            Forge.Close(recapture: false);
            SideConfig.Close(recapture: false);
            OrbTable.Close(recapture: false);
            StationTools.Close(recapture: false);
            Sign.Close(recapture: false);
            ChestFilter.Close(recapture: false);
            CompassPanel.Close(recapture: false);
            Fishing.CloseMenu(recapture: false);
            Book.CloseMenu(recapture: false);
        }
        Forge.Update(w);
        SideConfig.Update(w);
        OrbTable.Update(w);
        StationTools.Update(w);
        Sign.Update(w);
        ChestFilter.Update(w);
        CompassPanel.Update(w);
        Fishing.Update(w);
        panelInput.Chest.Update(w);
        panelInput.Amount.Update(w);
        if (!rightHeld && (PanelOpen || pauseMenuView.IsOpen || chatView.IsOpen || downed))
        {
            if (w.Throws.IsThrowCharging) w.Throws.CancelThrowCharge();
            if (Fishing.IsCharging) Fishing.CancelCharge(w);
            if (w.RightClick.IsUseCharging) w.RightClick.CancelUseCharge();
            if (w.LocalPlayer.Guard.Held) w.LocalPlayer.Guard.End();
        }

        // In singleplayer the menu freezes the simulation: the world keeps rendering behind the overlay
        // but physics, chunks, fluids and mining all hold still until resume. Connected, the world runs on
        // behind it (the server never pauses), with the keyboard and the mouse taken away from the body.
        // The update below times itself; the shell spans above and below stay outside it.
        if (!SimulationFrozen(w))
        {
            // A focused text field owns the keyboard: pass no board so the camera cannot act on
            // the very keys being typed (E, C, Space, WASD) while the panel or chat is up, nor
            // on any key while the pause menu is up.
            var board = FieldFocused || deathUp || pauseMenuView.IsOpen
                ? null
                : inputManager.Keyboard;
            w.Update((float)deltaTime, board);
            LetTakenHandsGo(w);

            // The chat log fades its old lines while closed; its clock runs every playing frame
            chatView.Update((float)deltaTime);
            // A death posts one system line (singleplayer; a server broadcasts its own)
            if (w.LocalPlayer.TakeDeathMessage() is { } death)
                chatView.AddSystem(death);

            FrameProfiler.Begin(ProfileSection.Breaking);
            var leftHeld = !PanelOpen && !chatView.IsOpen && !downed && !pauseMenuView.IsOpen && !FishingInput.Reeling(w)
                           && ledgeHands.MayLeftAct(w.Camera.HandsTaken)
                           && inputManager.Mouse?.IsButtonPressed(MouseButton.Left) == true;
            w.LeftClick.UpdateBlockBreaking(deltaTime, leftHeld && !Book.ClaimsLeft(w, leftHeld));
            FrameProfiler.End(ProfileSection.Breaking);

            var middlePressed = !PanelOpen && !chatView.IsOpen && !downed && !pauseMenuView.IsOpen
                && inputManager.Mouse?.IsButtonPressed(MouseButton.Middle) == true;
            if (middlePressed && !middleWasPressed)
            {
                // A pick selects the slot already holding the block or equips it into the
                // selected one; while connected the inventory is the server's, so the pick is
                // also sent as an intent, or the next inventory sync would undo it.
                if (w.Placer.TryPickTargetedBlock(w.Inventory, out var pickedId))
                    session.SendInventoryIntent(InventoryIntent.PickBlock(pickedId));
            }
            middleWasPressed = middlePressed;
        }
        else
        {
            middleWasPressed = false;
            w.Clock.HoldLightingClock(deltaTime);
            // A quest card and its chime play on while the world holds still (World.Update, which steps them, is skipped)
            w.LocalPlayer.UpdateQuestToasts((float)deltaTime);
        }
    }

    /// <summary>
    /// Both hands on a ledge (hanging or climbing, <see cref="LedgeClimb"/>) or on an open glider do nothing else
    /// (<see cref="Camera.HandsTaken"/>): whatever was under way is given up (a use, bow, throw or cast being charged, a raised guard, a swing, a heavy blow, a break),
    /// and a button held meanwhile stays spent until it is let go (<see cref="LedgeHands"/>). Run right after the physics
    /// that caught the ledge or opened the glider.
    /// </summary>
    private void LetTakenHandsGo(World w)
    {
        var taken = w.Camera.HandsTaken;
        ledgeHands.Update(taken, inputManager.Mouse?.IsButtonPressed(MouseButton.Left) == true,
            inputManager.Mouse?.IsButtonPressed(MouseButton.Right) == true);
        if (taken) GiveUpHands(w);
    }

    // Whatever the hands were at is given up
    private void GiveUpHands(World w)
    {
        if (w.Throws.IsThrowCharging) w.Throws.CancelThrowCharge();
        if (Fishing.IsCharging) Fishing.CancelCharge(w);
        if (w.RightClick.IsUseCharging) w.RightClick.CancelUseCharge();
        if (w.LocalPlayer.Guard.Held) w.LocalPlayer.Guard.End();
        w.RightClick.SetUseHeld(false);
        w.LeftClick.StandDown();
    }
}
