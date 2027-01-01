using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.App.Navigation;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Player;
using VoxelEngine.Rendering;
using VoxelEngine.UI;
using VoxelEngine.UI.Groups;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.App;

/// <summary>
/// The [M] map screen's input. M toggles it from a clean play state (no chat, pause menu, death screen or other
/// panel). While it is up the cursor is free, the look frozen, and the mouse is the map's:
/// <list type="bullet">
/// <item>a left press that travels <see cref="MapConfig.DragThreshold"/> pans (and stops the view following the
/// player);</item>
/// <item>a release that never traveled presses the button under the pointer: CENTER back on the player at the
/// default zoom, the minimap's shape (square or round, saved with the settings), or WAYPOINTS, the waypoint list;</item>
/// <item>a double click on the map itself makes a waypoint there (<see cref="WaypointInput"/>);</item>
/// <item>the wheel zooms about the pointer;</item>
/// <item>in creative, a right-click teleports the player to the block column under the pointer at the height it is at
/// (<see cref="MapTeleport"/>), through the <c>/tp</c> path, and closes the map; the server judges a client's.</item>
/// </list>
/// M, E and Escape close it (Escape first whatever waypoint page is up; no key while a field is typed in). Owned by <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class MapInput
{
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly ClientSession session;
    private readonly ChatView chatView;
    private readonly GroupInput group;
    private bool mWasPressed;
    // A right press that went down on the open map, so a button held since before it opened never teleports
    private bool _rightPressed;

    internal MapInput(InputManager inputManager, RenderManager renderManager, ClientSession session, ChatView chatView,
        GroupInput group)
    {
        this.session = session;
        this.chatView = chatView;
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.group = group;
        Waypoints = new WaypointInput(inputManager, renderManager, session, View, chatView);
    }

    /// <summary>The waypoint popup and list over the map.</summary>
    internal WaypointInput Waypoints { get; }

    /// <summary>Whether a text field over the map has the keyboard, so no key means anything else.</summary>
    internal bool HasFocusedField => View.IsOpen && View.Waypoints.HasFocusedField;

    /// <summary>Escape: takes the waypoint UI a step back; false when only the map is up.</summary>
    internal bool Back() => View.Waypoints.Back();

    /// <summary>The screen's state, which the UI pass draws.</summary>
    internal MapScreenView View { get; } = new();

    internal bool IsOpen => View.IsOpen;

    internal void Open(World w)
    {
        if (!w.IsPlaying || View.IsOpen) return;
        _rightPressed = false;
        View.Open();
        Capture(w, true);
    }

    /// <summary>Closes the screen; <paramref name="recapture"/> false leaves the cursor to whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        group.View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>The frame's polling: the M toggle (when <paramref name="mayToggle"/>), and while open the pointer and the pan drag.</summary>
    internal void Update(World w, bool mayToggle)
    {
        var mPressed = inputManager.Keyboard?.IsKeyPressed(Key.M) == true;
        if (mPressed && !mWasPressed && mayToggle)
        {
            if (View.IsOpen) Close();
            else Open(w);
        }
        mWasPressed = mPressed;
        View.Teleports = w.Camera.IsCreative;

        if (!View.IsOpen || inputManager.Mouse == null) return;
        var pointer = renderManager.Ui.ToCanvas(inputManager.Mouse.Position);
        View.Hover = pointer;
        if (inputManager.Mouse.IsButtonPressed(MouseButton.Left)) View.TrackPress(pointer);
        else View.EndPress();
        Waypoints.Update(w);
    }

    /// <summary>A left press starts tracking: a click until it travels, then a pan. A press on a button never pans.</summary>
    internal void HandlePress(Vector2 windowPoint)
    {
        var point = renderManager.Ui.ToCanvas(windowPoint);
        if (!OnMap(point)) return;
        View.BeginPress(point);
    }

    // Whether a press lands on the map itself: no button, card or waypoint page over it
    private bool OnMap(Vector2 point) =>
        !View.Waypoints.IsOpen && !MapLayout.OnButton(point, renderManager.Ui.ScreenSize) && !group.Claims(point, GroupButton);

    /// <summary>Whether a left-click at <paramref name="windowPoint"/> would land on one of the screen's own buttons: what
    /// the button click sounds answer to.</summary>
    internal bool OverButton(Vector2 windowPoint)
    {
        var point = renderManager.Ui.ToCanvas(windowPoint);
        return Waypoints.OverButton(point)
               || (!View.Waypoints.IsOpen && MapLayout.OnButton(point, renderManager.Ui.ScreenSize));
    }

    /// <summary>A left release: a press that never panned presses the button under the pointer, or clicks the map.</summary>
    internal void HandleRelease(Vector2 windowPoint, World w)
    {
        var onMap = View.PressAt != null;
        var dragged = View.Dragging;
        View.EndPress();
        var point = renderManager.Ui.ToCanvas(windowPoint);
        if (dragged || Click(w, point) || !onMap) Waypoints.BreakDoubleClick();
        else Waypoints.ClickMap(w, point);
    }

    /// <summary>A right press on the map itself, which its release may answer with a teleport.</summary>
    internal void HandleRightPress(Vector2 windowPoint)
    {
        var point = renderManager.Ui.ToCanvas(windowPoint);
        _rightPressed = OnMap(point);
    }

    /// <summary>A right release: a creative player goes to the block column under the pointer.</summary>
    internal void HandleRightRelease(Vector2 windowPoint, World w)
    {
        var pressed = _rightPressed;
        _rightPressed = false;
        if (pressed && w.Camera.IsCreative) TeleportTo(w, renderManager.Ui.ToCanvas(windowPoint));
    }

    /// <summary>Puts the creative player over the block column at canvas point <paramref name="point"/>, at the height it is
    /// at, and closes the map: here in singleplayer, by the server's leave when connected.</summary>
    internal void TeleportTo(World w, Vector2 point)
    {
        var (x, z) = MapLayout.BlockAt(point, View.Center, View.Zoom, renderManager.Ui.ScreenSize);
        if (session.Client != null)
        {
            w.Intents.RaiseIntent(WorldIntent.MapTeleport(w.Camera.AimEye, w.Camera.LastAimDirection, x, z));
        }
        else
        {
            var self = new LocalCommandPlayer(w, () => chatView.LocalName);
            if (!self.TryTeleport(MapTeleport.FeetOver(x, z, self.Feet), out var refusal))
            {
                w.Hud.Toast.Show(refusal);
                return;
            }
        }
        Close();
    }

    /// <summary>The wheel zooms about the pointer; <paramref name="wheelY"/> above 0 (toward the top) zooms in.</summary>
    internal void HandleScroll(Vector2 windowPoint, float wheelY)
    {
        if (wheelY == 0f || Waypoints.HandleScroll(renderManager.Ui.ToCanvas(windowPoint), wheelY)) return;
        Waypoints.BreakDoubleClick();
        View.ZoomAbout(renderManager.Ui.ToCanvas(windowPoint), renderManager.Ui.ScreenSize, MathF.Pow(MapConfig.ZoomStep, wheelY));
    }

    /// <summary>Scenario seam: the middle of the map screen, in canvas units.</summary>
    internal Vector2 CanvasCenter => renderManager.Ui.ScreenSize * 0.5f;

    /// <summary>Scenario seam: zooms by <paramref name="factor"/> about a canvas point (the canvas center when null).</summary>
    internal void ZoomAt(Vector2? canvasPoint, float factor)
    {
        var canvas = renderManager.Ui.ScreenSize;
        View.ZoomAbout(canvasPoint ?? canvas * 0.5f, canvas, factor);
    }

    /// <summary>Scenario seam: pans as a drag of <paramref name="travel"/> canvas units would.</summary>
    internal void PanBy(Vector2 travel) => View.PanTo(MapLayout.PannedBy(View.Center, travel, View.Zoom));

    /// <summary>The GROUP button's press, for a scenario: opens or closes the group card.</summary>
    internal void ToggleGroup() => group.Click(GroupButton.Center, GroupButton);

    private UiRect GroupButton => GroupLayout.Button(renderManager.Ui.ScreenSize);

    /// <summary>CENTER: back on the player at the default zoom.</summary>
    internal void Recenter() => View.Recenter();

    /// <summary>Sets the minimap's shape and saves the settings.</summary>
    internal void SetMinimapRound(bool round)
    {
        if (GameSettings.MinimapRound == round) return;
        GameSettings.MinimapRound = round;
        GameSettings.Save();
    }

    // Presses what is under the pointer; false when that is only the map. The waypoint pages lie over the group's button,
    // and an open group card over WAYPOINTS.
    private bool Click(World w, Vector2 point)
    {
        var canvas = renderManager.Ui.ScreenSize;
        if (View.Waypoints.IsOpen) return Waypoints.Click(w, point);
        if (group.Click(point, GroupButton) || Waypoints.Click(w, point)) return true;
        if (MapLayout.CenterButton(canvas).Contains(point)) Recenter();
        else if (MapLayout.ShapeButton(canvas).Contains(point)) SetMinimapRound(!GameSettings.MinimapRound);
        else return false;
        return true;
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
