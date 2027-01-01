using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Waypoints;

/// <summary>
/// GL-free geometry of the waypoint UI in canvas units: the popup (a title, the coordinates, the name field, the colors and
/// two buttons) and the list, a <see cref="SearchListLayout"/> whose rows end in the share button, the pencil and the X. The
/// draw and the clicks (<see cref="HitAt"/>) read this one definition.
/// </summary>
public static class WaypointLayout
{
    private const float PopupWidth = 640f;
    private const float PopupHeight = 370f;
    private const float FieldWidth = 560f;
    private const float ControlHeight = 48f;
    private const float ButtonWidth = 200f;
    private const float ButtonGap = 48f;
    private const float SwatchSize = 40f;
    private const float SwatchGap = 14f;
    private const float PanelWidth = 860f;
    private const float PanelHeight = 680f;
    private const float RowButtonSize = 32f;
    private const float RowButtonGap = 6f;

    /// <summary>The popup, in the middle of the canvas.</summary>
    public static UiRect Popup(Vector2 canvas) => new(canvas * 0.5f, new Vector2(PopupWidth, PopupHeight));

    public static Vector2 PopupTitleCenter(Vector2 canvas) => InPopup(canvas, 42f);

    public static Vector2 PopupBlockCenter(Vector2 canvas) => InPopup(canvas, 80f);

    public static UiRect NameField(Vector2 canvas) => new(InPopup(canvas, 134f), new Vector2(FieldWidth, ControlHeight));

    /// <summary>Color <paramref name="index"/> of the palette, in one centered row.</summary>
    public static UiRect Swatch(Vector2 canvas, int index)
    {
        const float step = SwatchSize + SwatchGap;
        var row = InPopup(canvas, 212f);
        return new UiRect(row with { X = row.X + (index - (WaypointPalette.Count - 1) * 0.5f) * step }, new Vector2(SwatchSize));
    }

    /// <summary>CREATE, or SAVE for a waypoint that exists.</summary>
    public static UiRect OkButton(Vector2 canvas) => Button(canvas, -1f);

    public static UiRect CancelButton(Vector2 canvas) => Button(canvas, 1f);

    private static UiRect Button(Vector2 canvas, float side)
    {
        var row = InPopup(canvas, PopupHeight - 56f);
        return new UiRect(row with { X = row.X + side * (ButtonGap + ButtonWidth) * 0.5f }, new Vector2(ButtonWidth, ControlHeight));
    }

    private static Vector2 InPopup(Vector2 canvas, float down) => new(canvas.X * 0.5f, Popup(canvas).Top + down);

    /// <summary>The list panel.</summary>
    public static SearchListLayout ListLayout(Vector2 canvas) => new(new UiRect(canvas * 0.5f, new Vector2(PanelWidth, PanelHeight)));

    /// <summary>A row's X, at its right end.</summary>
    public static UiRect DeleteButton(UiRect row) => RowButton(row, 0);

    /// <summary>A row's pencil, left of the X.</summary>
    public static UiRect EditButton(UiRect row) => RowButton(row, 1);

    /// <summary>A row's share button, left of the pencil.</summary>
    public static UiRect ShareButton(UiRect row) => RowButton(row, 2);

    private static UiRect RowButton(UiRect row, int fromRight) =>
        new(new Vector2(row.Right - RowButtonGap - RowButtonSize * 0.5f - fromRight * (RowButtonSize + RowButtonGap), row.Center.Y),
            new Vector2(RowButtonSize));

    /// <summary>What <paramref name="point"/> lands on. The death waypoint's row has the X alone.</summary>
    public static WaypointHit HitAt(WaypointPage page, Vector2 point, Vector2 canvas, IReadOnlyList<WaypointRow> rows, float offset) =>
        page switch
        {
            WaypointPage.Edit => HitPopup(point, canvas),
            WaypointPage.List => HitList(point, canvas, rows, offset),
            _ => new WaypointHit(WaypointHitKind.Outside),
        };

    private static WaypointHit HitPopup(Vector2 point, Vector2 canvas)
    {
        if (!Popup(canvas).Contains(point)) return new WaypointHit(WaypointHitKind.Outside);
        if (OkButton(canvas).Contains(point)) return new WaypointHit(WaypointHitKind.Ok);
        if (CancelButton(canvas).Contains(point)) return new WaypointHit(WaypointHitKind.Cancel);
        for (var i = 0; i < WaypointPalette.Count; i++)
            if (Swatch(canvas, i).Contains(point)) return new WaypointHit(WaypointHitKind.Color, i);
        return new WaypointHit(WaypointHitKind.Panel);
    }

    private static WaypointHit HitList(Vector2 point, Vector2 canvas, IReadOnlyList<WaypointRow> rows, float offset)
    {
        var layout = ListLayout(canvas);
        if (!layout.Panel.Contains(point)) return new WaypointHit(WaypointHitKind.Outside);
        if (layout.SearchBox.Contains(point)) return new WaypointHit(WaypointHitKind.Search);
        if (layout.RowAt(point, rows.Count, offset) is not { } i) return new WaypointHit(WaypointHitKind.Panel);
        var row = layout.RowRect(i, layout.ClampedOffset(offset, rows.Count));
        if (DeleteButton(row).Contains(point)) return new WaypointHit(WaypointHitKind.Delete, i);
        if (!rows[i].Waypoint.IsDeath)
        {
            if (EditButton(row).Contains(point)) return new WaypointHit(WaypointHitKind.Edit, i);
            if (ShareButton(row).Contains(point)) return new WaypointHit(WaypointHitKind.Share, i);
        }
        return new WaypointHit(WaypointHitKind.Row, i);
    }
}
