using System.Diagnostics;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Map;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Waypoints;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.App.Navigation;

/// <summary>
/// The waypoint UI's input over the [M] map screen: a double click on the bare map opens the popup for a waypoint there,
/// WAYPOINTS the list, whose rows center the map, share a waypoint in the chat, open the popup on it or delete it (the X
/// twice). A click on a waypoint shared in the chat log takes it. While any of it is up the map under it neither pans,
/// zooms nor teleports. Owned by <see cref="MapInput"/>; main thread only.
/// </summary>
internal sealed class WaypointInput(InputManager inputManager, RenderManager renderManager, ClientSession session,
    MapScreenView map, ChatView chatView)
{
    private readonly TextFieldKeys _textKeys = new(inputManager);
    private readonly DoubleClick _doubleClick = new();

    // Enter was pressed: the next Update confirms, once the frame's polled keys have seen the popup up, so the same press
    // never opens the chat
    private bool _confirming;

    private WaypointView View => map.Waypoints;

    /// <summary>Every frame of an open map: an Enter pressed since the last one and the list's rows.</summary>
    internal void Update(World w)
    {
        if (_confirming) Confirm(w);
        _confirming = false;
        if (View.Page == WaypointPage.List) RefreshRows(w);
    }

    private void RefreshRows(World w)
    {
        var eye = w.Camera.Position;
        View.Refresh(w.LocalPlayer.Waypoints, eye with { Y = eye.Y - Player.Camera.EyeHeight }, (x, y, z) => RealmLookup.At(w, x, y, z));
    }

    /// <summary>A left click (a press released without a pan) at a canvas point; true when the popup, the list or the
    /// WAYPOINTS button took it.</summary>
    internal bool Click(World w, Vector2 point)
    {
        if (!View.IsOpen)
        {
            if (!MapLayout.WaypointsButton(renderManager.Ui.ScreenSize).Contains(point)) return false;
            OpenList(w);
            return true;
        }
        var hit = HitAt(point);
        // A click on anything but the armed X lets it be
        if (hit.Kind != WaypointHitKind.Delete) View.Armed = null;
        if (hit.Kind != WaypointHitKind.Search) View.Listing.SearchFocused = false;
        switch (hit.Kind)
        {
            case WaypointHitKind.Ok:
                Confirm(w);
                break;
            case WaypointHitKind.Cancel:
                View.Back();
                break;
            case WaypointHitKind.Color:
                View.Color = (byte)hit.Index;
                break;
            case WaypointHitKind.Search:
                View.Listing.SearchFocused = true;
                break;
            case WaypointHitKind.Outside when View.Page == WaypointPage.List:
                View.Close();
                break;
            case WaypointHitKind.Row or WaypointHitKind.Share or WaypointHitKind.Edit or WaypointHitKind.Delete:
                ClickRow(w, hit);
                break;
        }
        return true;
    }

    private void ClickRow(World w, WaypointHit hit)
    {
        var waypoint = View.Rows[hit.Index].Waypoint;
        switch (hit.Kind)
        {
            case WaypointHitKind.Row:
                map.PanTo(waypoint.Middle);
                View.Close();
                break;
            case WaypointHitKind.Share:
                session.ShareWaypoint(waypoint.Share);
                break;
            case WaypointHitKind.Edit:
                View.BeginEdit(w.LocalPlayer.Waypoints, waypoint.Id);
                break;
            case WaypointHitKind.Delete:
                View.ClickDelete(w.LocalPlayer.Waypoints, waypoint.Id);
                RefreshRows(w);
                break;
        }
    }

    /// <summary>A click on the bare map; the second of a double click opens the popup there.</summary>
    internal void ClickMap(World w, Vector2 point)
    {
        if (_doubleClick.Click(point, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency)) BeginCreate(w, point);
    }

    /// <summary>The map moved, or something else took a click: the next click is a first one.</summary>
    internal void BreakDoubleClick() => _doubleClick.Reset();

    /// <summary>Opens the popup for a waypoint on the block column at a canvas point: at the height the map shows there, else
    /// the player's own.</summary>
    internal void BeginCreate(World w, Vector2 point)
    {
        var (x, z) = MapLayout.BlockAt(point, map.Center, map.Zoom, renderManager.Ui.ScreenSize);
        var feet = VoxelCoords.BlockCellOf(w.Camera.Position with { Y = w.Camera.Position.Y - Player.Camera.EyeHeight });
        View.BeginCreate(w.LocalPlayer.Waypoints, x, SurfaceOf(w, x, z) is { } surface ? surface + 1 : feet.Y, z);
    }

    // The height of the block the map shows at a column, or null where it knows none
    private static int? SurfaceOf(World w, int x, int z)
    {
        if (w.Renderer.Map is not { } tracker
            || !tracker.TryGetTile(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z), out var tile)) return null;
        var height = tile.Heights[MapTile.IndexOf(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
        return height == MapTile.NoHeight ? null : height;
    }

    /// <summary>The WAYPOINTS button.</summary>
    internal void OpenList(World w)
    {
        View.OpenList();
        RefreshRows(w);
    }

    /// <summary>CREATE, SAVE or Enter in the popup.</summary>
    internal void Confirm(World w)
    {
        if (View.Page != WaypointPage.Edit) return;
        if (!View.Confirm(w.LocalPlayer.Waypoints))
        {
            if (View.CanConfirm) w.Hud.Toast.Show(WaypointText.Full);
            return;
        }
        if (View.Page == WaypointPage.List) RefreshRows(w);
    }

    /// <summary>A click on a waypoint shared in the chat: it joins the player's own once, and a chat line says what came of
    /// it.</summary>
    internal void Take(World w, in WaypointShare shared) =>
        chatView.AddSystem(WaypointText.TakenLine(shared.Name, w.LocalPlayer.Waypoints.AddShared(shared)));

    /// <summary>Scenario seam: one click on a control of list row <paramref name="row"/> (0-based); false when no such row
    /// is listed.</summary>
    internal bool PressRow(World w, int row, WaypointHitKind control)
    {
        if (View.Page != WaypointPage.List || row < 0 || row >= View.Rows.Count) return false;
        if (control != WaypointHitKind.Delete) View.Armed = null;
        ClickRow(w, new WaypointHit(control, row));
        return true;
    }

    /// <summary>Scenario seam: a click on the newest card in the chat log; false when it shows none.</summary>
    internal bool TakeNewest(World w)
    {
        for (var i = chatView.Messages.Count - 1; i >= 0; i--)
        {
            if (chatView.Messages[i].Waypoint is not { } shared) continue;
            Take(w, shared);
            return true;
        }
        return false;
    }

    /// <summary>Whether a left-click at a canvas point would press a button of the UI: what the click sounds answer to.</summary>
    internal bool OverButton(Vector2 point) =>
        View.IsOpen
            ? HitAt(point).Kind is not (WaypointHitKind.Outside or WaypointHitKind.Panel or WaypointHitKind.Search)
            : MapLayout.WaypointsButton(renderManager.Ui.ScreenSize).Contains(point);

    private WaypointHit HitAt(Vector2 point) =>
        WaypointLayout.HitAt(View.Page, point, renderManager.Ui.ScreenSize, View.Rows, View.Listing.ScrollOffset);

    /// <summary>The wheel while the popup or the list is up: it scrolls the list over its panel. True when they took it, so
    /// the map does not zoom.</summary>
    internal bool HandleScroll(Vector2 point, float wheelY)
    {
        if (!View.IsOpen) return false;
        var layout = WaypointLayout.ListLayout(renderManager.Ui.ScreenSize);
        if (View.Page == WaypointPage.List && layout.Panel.Contains(point))
            View.Listing.Wheel(layout, wheelY, View.Rows.Count);
        return true;
    }

    /// <summary>A typed character: into the popup's name, or the list's focused search field.</summary>
    internal void Type(char c)
    {
        if (View.Page == WaypointPage.Edit) View.Name.TryAppend(c);
        else if (View.Page == WaypointPage.List) View.Listing.Type(c);
    }

    /// <summary>A pressed key while a field has the keyboard: Enter confirms the popup, the rest edit the field.</summary>
    internal void HandleKey(Key key)
    {
        if (View.Page == WaypointPage.Edit)
        {
            if (key is Key.Enter or Key.KeypadEnter) _confirming = true;
            else _textKeys.TryHandle(View.Name, key, upDownJump: true, out _);
        }
        else if (View.HasFocusedField
                 && _textKeys.TryHandle(View.Listing.Search.Text, key, upDownJump: true, out var changed) && changed)
            View.Listing.ScrollOffset = 0f;
    }
}
