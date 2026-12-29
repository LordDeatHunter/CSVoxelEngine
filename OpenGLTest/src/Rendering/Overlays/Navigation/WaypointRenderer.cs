using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI;
using VoxelEngine.UI.Waypoints;
using VoxelEngine.UI.Waystone;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Navigation;

/// <summary>
/// The waypoint UI over the map screen: the popup that makes or edits a waypoint and the searched list, each row an icon,
/// the name, the realm tag, the distance and the row's buttons. Every rectangle comes from <see cref="WaypointLayout"/>,
/// which the clicks read too. Render thread only.
/// </summary>
internal sealed class WaypointRenderer(UIRenderer ui)
{
    private const float Margin = 10f;
    private const float IconSize = 24f;
    private const float RealmColumn = 120f;
    private const float DistanceColumn = 130f;

    private static readonly Rgba RowFill = Look.InsetHover.FillTop.WithAlpha(0.35f);
    private static readonly Rgba DeleteRed = new(238, 66, 56);

    internal void Draw(WaypointView view, float time)
    {
        switch (view.Page)
        {
            case WaypointPage.Closed:
                return;
            case WaypointPage.Edit:
                DrawPopup(view, time);
                break;
            case WaypointPage.List:
                DrawList(view, time);
                break;
        }
        ui.IconButtons.DrawTooltip(time);
    }

    private void DrawPopup(WaypointView view, float time)
    {
        var canvas = ui.ScreenSize;
        ui.Bevel.Dialog(WaypointLayout.Popup(canvas));
        ui.DrawTextMiddle(view.Editing == null ? "NEW WAYPOINT" : "EDIT WAYPOINT", WaypointLayout.PopupTitleCenter(canvas),
            ui.HeadScale, AccentAmber);
        var (x, y, z) = view.Block;
        using (ui.UseFont(UiFont.Body))
            ui.DrawTextMiddle($"X {x}   Y {y}   Z {z}", WaypointLayout.PopupBlockCenter(canvas), ui.CountScale, TextDim);

        var field = WaypointLayout.NameField(canvas);
        ui.DrawInputField(field.Center, field.Size, view.Name, focused: true, "Name", time);

        for (var i = 0; i < WaypointPalette.Count; i++)
        {
            var swatch = WaypointLayout.Swatch(canvas, i);
            if (i == view.Color) ui.DrawRect(swatch.Center, swatch.Size, SelectedBorderColor);
            else if (ui.IsHovered(swatch.Center, swatch.Size)) ui.DrawRect(swatch.Center, swatch.Size, SlotBorderColor);
            ui.DrawRect(swatch.Center, swatch.Inset(Border.Selected).Size, ChipBackground.WithAlpha(1f));
            ui.MapIcons.DrawWaypoint((byte)i, false, swatch.Center, IconSize);
        }

        ui.DrawButton(WaypointLayout.OkButton(canvas), view.Editing == null ? "CREATE" : "SAVE", view.CanConfirm, ReadyGreen);
        ui.DrawButton(WaypointLayout.CancelButton(canvas), "CANCEL", true, SlotBorderColor);
    }

    private void DrawList(WaypointView view, float time)
    {
        var layout = WaypointLayout.ListLayout(ui.ScreenSize);
        ui.DrawPanelFrame(layout.Panel);
        ui.DrawTextCenteredY(WaypointText.ListTitle, layout.TitleRow.Left, layout.TitleRow.Center.Y, ui.HeadScale, AccentAmber);
        var rows = view.Rows;
        ui.SearchLists.Draw(layout, view.Listing, WaypointText.SearchPlaceholder, WaypointText.None, rows.Count, time,
            (i, row) => DrawRow(row, rows[i], view));
        using var _ = ui.UseFont(UiFont.Body);
        ui.TextBlocks.Draw(WaypointText.ListHint, layout.Footer, ui.CountScale, TextDim, TextAlign.Center, middle: true);
    }

    private void DrawRow(UiRect box, in WaypointRow row, WaypointView view)
    {
        var waypoint = row.Waypoint;
        ui.DrawRect(box.Center, box.Size, ui.IsHovered(box.Center, box.Size) ? HoverBackground : RowFill);
        ui.MapIcons.DrawWaypoint(waypoint.Color, waypoint.IsDeath, new Vector2(box.Left + Margin + IconSize * 0.5f, box.Center.Y),
            IconSize);

        if (!waypoint.IsDeath)
        {
            ui.IconButtons.Draw(WaypointLayout.ShareButton(box), ButtonIcon.Share, Paint, WaypointText.ShareTip);
            ui.IconButtons.Draw(WaypointLayout.EditButton(box), ButtonIcon.Pencil, Paint, WaypointText.RenameTip);
        }
        var armed = view.Armed == waypoint.Id;
        ui.IconButtons.Draw(WaypointLayout.DeleteButton(box), ButtonIcon.Cross, armed ? Rgba.White : DeleteRed,
            armed ? WaypointText.DeleteAgainTip : WaypointText.DeleteTip, armed ? DeleteRed : default);

        var right = WaypointLayout.ShareButton(box).Left - Margin * 2f;
        var distance = WaypointText.Distance(row.Distance);
        var distanceLeft = right - ui.TextWidth(distance, ui.CountScale);
        var tag = WaystoneRealms.Tag(row.Realm);
        var realmLeft = MathF.Min(right - DistanceColumn - RealmColumn, distanceLeft - Margin - ui.TextWidth(tag, ui.CountScale));
        var nameLeft = box.Left + Margin * 2f + IconSize;
        ui.DrawTextCenteredY(ui.FittedText(waypoint.Name, ui.CountScale, realmLeft - nameLeft - Margin), nameLeft, box.Center.Y,
            ui.CountScale, waypoint.IsDeath ? DangerRed : Rgba.White);
        ui.DrawTextCenteredY(tag, realmLeft, box.Center.Y, ui.CountScale, RealmColors.Of(row.Realm));
        ui.DrawTextCenteredY(distance, distanceLeft, box.Center.Y, ui.CountScale, Rgba.White);
    }
}
