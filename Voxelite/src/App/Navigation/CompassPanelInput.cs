using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI;
using VoxelEngine.UI.CompassPanel;

namespace VoxelEngine.App.Navigation;

/// <summary>
/// The compass panel's input: a crouched right-click with the compass in the main hand opens it, wherever it points; a click
/// on a row flips its switch and saves the settings, and E, Escape or a click beside the panel closes it. All of it is this
/// player's own view, so a server hears nothing. The cursor is free and the look frozen while it is up. Owned by
/// <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class CompassPanelInput(InputManager inputManager, RenderManager renderManager)
{
    /// <summary>The panel's state, which the UI pass draws.</summary>
    internal CompassPanelView View { get; } = new();

    /// <summary>Whether the panel is up (it owns the mouse while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Whether the compass is in the player's main hand.</summary>
    internal static bool HoldsCompass(World w) =>
        w.Inventory.HeldItem is { } held && held.Id == ContentRegistry.RequireItem("compass").Id;

    internal void Open(World w)
    {
        if (!w.IsPlaying) return;
        View.Open();
        Capture(w, true);
    }

    /// <summary>Closes the panel; <paramref name="recapture"/> false leaves the cursor to whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Every playing frame: a world that stopped playing puts the panel away.</summary>
    internal void Update(World w)
    {
        if (!w.IsPlaying) Close();
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would flip a switch: what the button click sounds answer
    /// to.</summary>
    internal bool OverButton(Vector2 windowPos) =>
        View.IsOpen && CompassPanelLayout.RowAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, View.Kinds.Count) != null;

    /// <summary>One left-click.</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (View.Click(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize)) GameSettings.Save();
        else if (!View.IsOpen && Program.ActiveWorld is { } w) Capture(w, false);
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
