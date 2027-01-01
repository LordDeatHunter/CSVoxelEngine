using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Upgrades;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.StationTools;

namespace VoxelEngine.App;

/// <summary>
/// The input of a crafting station's window of tools: a crouched right-click on a workbench
/// (<see cref="RightClickOutcome.StationTools"/>) opens it, and a click on a tool takes it off into the inventory when there
/// is room (<see cref="StationUpgradeInteraction.TryTake"/>); an empty slot does nothing. The cursor is free and the look
/// frozen while it is up; it closes on CLOSE, E or Escape, the pause menu, the death screen, leaving the station's reach or
/// the station going. A take is applied here in singleplayer and sent as a <see cref="NetIntentKind.TakeStationTool"/>
/// intent when connected: nothing is predicted, the window shows what the world holds each frame. Owned by
/// <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class StationToolsInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    /// <summary>The window's state, which the UI pass draws.</summary>
    internal StationToolsView View { get; } = new();

    /// <summary>Whether the window is up (it owns the mouse while it is).</summary>
    internal bool IsOpen => View.IsOpen;

    /// <summary>Opens the window on the station half at <paramref name="cell"/>.</summary>
    internal void Open(World w, (int X, int Y, int Z) cell)
    {
        if (!w.IsPlaying) return;
        View.Open(cell);
        Capture(w, true);
        Update(w);
    }

    /// <summary>Closes the window; <paramref name="recapture"/> false leaves the cursor to whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Every playing frame: closes the window once the station is gone or out of reach, else shows its tools as
    /// the world holds them and the hover.</summary>
    internal void Update(World w)
    {
        if (!View.IsOpen) return;
        if (!w.IsPlaying
            || !w.Interactions.Upgrades.TryReach(w.Camera.AimEye, View.Cell, out var main, out var station, out var state))
        {
            Close();
            return;
        }
        View.Title = station.DisplayName;
        View.Slots.Clear();
        foreach (var upgrade in station.Upgrades)
        {
            var tool = upgrade.IsSet(state) ? w.Stations.StationTools.ToolAt(main, upgrade) : null;
            View.Slots.Add(new StationToolSlot(upgrade.ItemId, upgrade.Label, tool,
                tool != null && StationUpgradeInteraction.Fits(w.Inventory, tool)));
        }
        View.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would do something: what the button click sounds
    /// answer to.</summary>
    internal bool OverButton(Vector2 windowPos) => View.IsOpen && (OverClose(windowPos) || TakeableAt(windowPos) >= 0);

    /// <summary>Routes one left-click: CLOSE closes, a tool there is room for comes off.</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !View.IsOpen) return;
        if (OverClose(windowPos)) Close();
        else if (TakeableAt(windowPos) is var slot and >= 0) Take(w, slot);
    }

    /// <summary>Takes the tool of slot <paramref name="index"/> as a click would (the scenario seam too).</summary>
    internal void Take(World w, int index)
    {
        if (session.Client != null)
            w.Intents.RaiseIntent(WorldIntent.TakeStationTool(w.Camera.AimEye, w.Camera.LastAimDirection, View.Cell, index));
        else
            w.Interactions.Upgrades.TryTake(View.Cell, index, w.LocalPlayer.LocalContext());
        Update(w);
    }

    /// <summary>Rests the pointer on slot <paramref name="index"/> until the next <see cref="Update"/> (the scenario
    /// seam).</summary>
    internal void Hover(int index) =>
        View.Hover = StationToolsLayout.Slot(index, View.Slots.Count, renderManager.Ui.ScreenSize).Center;

    private bool OverClose(Vector2 windowPos) => StationToolsLayout
        .CloseButton(View.Slots.Count, renderManager.Ui.ScreenSize).Contains(renderManager.Ui.ToCanvas(windowPos));

    // The slot under the pointer whose tool a click would take, or -1
    private int TakeableAt(Vector2 windowPos)
    {
        var slot = StationToolsLayout.SlotAt(renderManager.Ui.ToCanvas(windowPos), View.Slots.Count, renderManager.Ui.ScreenSize);
        return slot >= 0 && View.Slots[slot].Fits ? slot : -1;
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
