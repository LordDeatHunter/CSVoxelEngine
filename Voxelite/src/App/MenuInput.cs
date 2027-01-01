using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Graphics.Vulkan;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.Settings;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.App;

/// <summary>The pause menu's and the shared settings page's input: opening and paging the pause menu, settings clicks and slider drags on either menu, and applying the window-level settings (VSync, mode, size, frame cap) and the leaf style when they change. Owned by Program; main thread only.</summary>
internal sealed class MenuInput
{
    private readonly WindowManager windowManager;
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly MainMenuController menu;
    private readonly PauseMenuView pauseMenuView;
    private readonly SettingsMenuView settingsMenuView;
    private readonly InventoryPanelInput panelInput;
    private readonly InventoryView inventoryView;
    private readonly ArcanaInput arcanaInput;
    private readonly WaystoneInput waystoneInput;
    private bool appliedVSync;
    private WindowMode appliedMode;
    private int appliedResolution = -1;
    private int appliedMaxFps = -1;

    internal MenuInput(WindowManager windowManager, InputManager inputManager, RenderManager renderManager, MainMenuController menu, PauseMenuView pauseMenuView, SettingsMenuView settingsMenuView, InventoryPanelInput panelInput, InventoryView inventoryView, ArcanaInput arcanaInput, WaystoneInput waystoneInput)
    {
        this.windowManager = windowManager;
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.menu = menu;
        this.pauseMenuView = pauseMenuView;
        this.settingsMenuView = settingsMenuView;
        this.panelInput = panelInput;
        this.inventoryView = inventoryView;
        this.arcanaInput = arcanaInput;
        this.waystoneInput = waystoneInput;
        Character = new CharacterInput(inputManager, renderManager, menu);
    }

    /// <summary>The main menu's character page.</summary>
    internal CharacterInput Character { get; }

    private AppScreen Screen => Program.Screen;
    private World? ActiveWorld => Program.ActiveWorld;

    /// <summary>
    /// The one test for "a settings page is up", shared by the drag start (MouseDown), the
    /// per-frame drag tracking (OnUpdate) and the release/save (MouseUp), so a slider drags and
    /// saves identically on the main menu and the pause menu.
    /// </summary>
    internal bool SettingsPageOpen =>
        (Screen == AppScreen.Menu && menu.View.Page == MainMenuPage.Settings)
        || (Screen == AppScreen.Playing && pauseMenuView.Page == PauseMenuPage.Settings);

    internal void SetPauseMenu(PauseMenuPage page)
    {
        // Only a playing world can be paused; while loading, SuppressLook belongs to the World
        if (ActiveWorld is not { IsPlaying: true }) return;
        if (page != PauseMenuPage.Closed && inventoryView.IsOpen)
            panelInput.SetInventoryOpen(false);
        if (page != PauseMenuPage.Closed && arcanaInput.IsOpen)
            arcanaInput.SetOpen(false);
        if (page != PauseMenuPage.Closed)
            waystoneInput.Close();
        pauseMenuView.Page = page;
        if (page == PauseMenuPage.Settings)
        {
            settingsMenuView.DragRow = null;
            settingsMenuView.Prompt = null;
        }
        var open = page != PauseMenuPage.Closed;
        ActiveWorld.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }

    /// <summary>
    /// Applies the window-level settings when they changed (VSync, mode, size, frame cap) and the leaf
    /// style (<see cref="SyncLeafStyle"/>); everything else is read live by the engine. Cached so
    /// the window is only touched on change.
    /// </summary>
    internal void SyncWindowSettings()
    {
        SyncLeafStyle();
        if (appliedResolution < 0)
        {
            appliedVSync = renderManager.VSync;
            appliedMode = GameSettings.WindowMode;
            appliedResolution = GameSettings.ResolutionIndex;
            appliedMaxFps = GameSettings.MaxFpsIndex;
        }
        if (GameSettings.VSync != appliedVSync)
        {
            appliedVSync = GameSettings.VSync;
            renderManager.VSync = appliedVSync;
        }
        if (GameSettings.WindowMode != appliedMode || GameSettings.ResolutionIndex != appliedResolution)
        {
            windowManager.ApplyDisplay();
            // Read back: a mode the desktop refused is Windowed by now
            appliedMode = GameSettings.WindowMode;
            appliedResolution = GameSettings.ResolutionIndex;
            // A swap interval may not outlive a change into or out of fullscreen
            renderManager.VSync = appliedVSync;
        }

        if (GameSettings.MaxFpsIndex == appliedMaxFps) return;
        appliedMaxFps = GameSettings.MaxFpsIndex;
        var fps = GameSettings.MaxFpsOptions[
            Math.Clamp(appliedMaxFps, 0, GameSettings.MaxFpsOptions.Length - 1)];
        windowManager.Window.UpdatesPerSecond = fps;
        windowManager.Window.FramesPerSecond = fps;
    }

    /// <summary>Hands the Leaves setting to the mesher (<see cref="LeafStyle.Apply"/>), which
    /// remeshes the live world's leaves when it changed.</summary>
    private static void SyncLeafStyle() =>
        LeafStyle.Apply(GameSettings.Leaves, Program.ActiveWorld?.GetChunkManager());

    /// <summary>
    /// A slider drag tracks the cursor every frame until release (which saves), on whichever
    /// menu's settings page is open (<see cref="SettingsPageOpen"/>).
    /// </summary>
    internal void TrackSettingsDrag()
    {
        if (!SettingsPageOpen || !settingsMenuView.DragRow.HasValue
            || SettingsRows.All[settingsMenuView.DragRow.Value] is not SliderRow drag
            || inputManager.Mouse == null)
            return;

        var dragRow = settingsMenuView.DragRow.Value;
        if (!inputManager.Mouse.IsButtonPressed(MouseButton.Left))
        {
            settingsMenuView.DragRow = null;
            GameSettings.Save();
        }
        else
        {
            var canvas = renderManager.Ui.ScreenSize;
            drag.Set(SettingsLayout.SliderValue(drag,
                SettingsLayout.SliderFraction(renderManager.Ui.ToCanvas(inputManager.Mouse.Position).X, dragRow, canvas)));
        }
    }

    /// <summary>Shows settings tab <paramref name="tab"/> (an index into <see cref="SettingsRows.Tabs"/>), as its chip does.</summary>
    internal void ShowSettingsTab(int tab)
    {
        settingsMenuView.Tab = Math.Clamp(tab, 0, SettingsRows.Tabs.Length - 1);
        settingsMenuView.DragRow = null;
    }

    /// <summary>Whether a left-click at <paramref name="position"/> would land on a control of the settings page (a tab,
    /// a row's control, BACK): what the button click sounds answer to.</summary>
    internal bool OverSettingsButton(Vector2 position) =>
        renderManager.Ui.Menu.SettingsHitAt(position, settingsMenuView).Kind != SettingsHitKind.None;

    /// <summary>Whether a left-click at <paramref name="position"/> would land on one of the pause menu's buttons.</summary>
    internal bool OverPauseButton(Vector2 position) =>
        renderManager.Ui.Menu.PauseMenuHitAt(position, pauseMenuView) != PauseMenuHit.None;

    internal void HandleSettingsClick(Vector2 position)
    {
        var hit = renderManager.Ui.Menu.SettingsHitAt(position, settingsMenuView);
        switch (hit.Kind)
        {
            case SettingsHitKind.Tab:
                ShowSettingsTab(hit.Row);
                break;
            case SettingsHitKind.Button when SettingsRows.All[hit.Row] is ButtonRow button:
                button.Press();
                GameSettings.Save();
                break;
            case SettingsHitKind.Back:
                if (Screen == AppScreen.Menu)
                    menu.CloseSettings();
                else
                    SetPauseMenu(PauseMenuPage.Main);
                break;
            case SettingsHitKind.Toggle when SettingsRows.All[hit.Row] is ToggleRow toggle:
                toggle.Set(!toggle.Get());
                GameSettings.Save();
                break;
            case SettingsHitKind.Slider when SettingsRows.All[hit.Row] is SliderRow slider:
                slider.Set(SettingsLayout.SliderValue(slider, hit.Fraction));
                GameSettings.Save();
                break;
            case SettingsHitKind.Options when SettingsRows.All[hit.Row] is OptionsRow options:
                SettingsRows.Step(options, SettingsLayout.OptionStep(hit.Fraction, hit.Row, renderManager.Ui.ScreenSize));
                if (ReferenceEquals(options, SettingsRows.RendererRow)) OnRendererPicked();
                GameSettings.Save();
                break;
            case SettingsHitKind.Restart:
                DismissPrompt();
                Program.RequestRestart();
                break;
            case SettingsHitKind.DismissPrompt:
                DismissPrompt();
                break;
        }
    }

    // A new renderer needs a new window: asks for the restart, or takes Vulkan back where it cannot run
    private void OnRendererPicked()
    {
        if (GameSettings.Renderer == RendererKind.Vulkan && RendererChoice.Running != RendererKind.Vulkan
            && VulkanDevice.Unsupported() is { } reason)
        {
            GameSettings.Renderer = RendererKind.OpenGl;
            settingsMenuView.Prompt = RestartPrompt.Unavailable(reason);
            return;
        }
        ShowRestartPrompt(GameSettings.Renderer);
    }

    /// <summary>Puts up the question a pick of <paramref name="renderer"/> asks, if it asks one.</summary>
    internal void ShowRestartPrompt(RendererKind renderer) =>
        settingsMenuView.Prompt = RestartPrompt.For(renderer, RendererChoice.Running, ActiveWorld != null);

    /// <summary>Closes the settings page's popup (LATER, OK, ESC); false when none is up.</summary>
    internal bool DismissPrompt()
    {
        if (settingsMenuView.Prompt == null) return false;
        settingsMenuView.Prompt = null;
        return true;
    }

    internal void HandleMenuClick(Vector2 position)
    {
        var hit = renderManager.Ui.Menu.PauseMenuHitAt(position, pauseMenuView);
        switch (hit)
        {
            case PauseMenuHit.Resume:
                SetPauseMenu(PauseMenuPage.Closed);
                break;
            case PauseMenuHit.Settings:
                SetPauseMenu(PauseMenuPage.Settings);
                break;
            case PauseMenuHit.Exit:
                // SAVE & QUIT: the saving frame first, the teardown on the next update
                Program.RequestSaveAndQuit();
                break;
            case PauseMenuHit.Back:
                SetPauseMenu(PauseMenuPage.Main);
                break;
        }
    }
}
