using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Waystone;

/// <summary>
/// GL-free geometry of the waystone screen in canvas units (see <see cref="UiCanvas"/>), every box centered on the
/// canvas: the discovery popup (the name, a line under it, CONFIRM and, for the first discoverer, the rename pencil), the
/// rename dialog (a title, the text field, RENAME and CANCEL) and the teleport list, a <see cref="SearchListLayout"/> with
/// the pencil at the end of its title row for the first discoverer and the mana requirement in its footer. The draw
/// (<c>WaystoneRenderer</c>) and the clicks (<c>WaystoneInput</c>) read this one definition through <see cref="HitAt"/>.
/// </summary>
public static class WaystoneLayout
{
    public const float DialogWidth = 680f;
    public const float PopupHeight = 260f;
    public const float RenameHeight = 290f;
    public const float ButtonWidth = 200f;
    public const float ButtonHeight = 48f;
    public const float ButtonGap = 48f;
    // Between CONFIRM and the pencil beside it
    private const float PencilGap = 16f;
    public const float FieldWidth = 600f;
    public const float FieldHeight = 48f;

    public const float PanelWidth = 820f;
    public const float PanelHeight = 680f;

    private static float Edge => UiTheme.Space.Lg + 8f;

    // ---- Discovery popup ----

    /// <summary>The discovery popup's box.</summary>
    public static UiRect PopupBox(Vector2 canvas) => new(canvas * 0.5f, new Vector2(DialogWidth, PopupHeight));

    /// <summary>Center of the waystone's name in the popup.</summary>
    public static Vector2 PopupNameCenter(Vector2 canvas) => new(canvas.X * 0.5f, PopupBox(canvas).Top + 58f);

    /// <summary>Center of the "has been discovered" line under it.</summary>
    public static Vector2 PopupLineCenter(Vector2 canvas) => new(canvas.X * 0.5f, PopupBox(canvas).Top + 112f);

    private static float PopupButtonY(Vector2 canvas) => PopupBox(canvas).Bottom - Edge - ButtonHeight * 0.5f;

    /// <summary>CONFIRM: alone in the middle, or the pair with the pencil centered when the player may rename.</summary>
    public static UiRect ConfirmButton(Vector2 canvas, bool canRename)
    {
        var x = canRename ? canvas.X * 0.5f - (PencilGap + ButtonHeight) * 0.5f : canvas.X * 0.5f;
        return new UiRect(new Vector2(x, PopupButtonY(canvas)), new Vector2(ButtonWidth, ButtonHeight));
    }

    /// <summary>The rename pencil, right of CONFIRM (shown only to the first discoverer).</summary>
    public static UiRect RenameButton(Vector2 canvas) =>
        new(new Vector2(ConfirmButton(canvas, canRename: true).Right + PencilGap + ButtonHeight * 0.5f, PopupButtonY(canvas)),
            new Vector2(ButtonHeight));

    // ---- Rename dialog ----

    /// <summary>The rename dialog's box.</summary>
    public static UiRect RenameBox(Vector2 canvas) => new(canvas * 0.5f, new Vector2(DialogWidth, RenameHeight));

    /// <summary>Center of the dialog's title.</summary>
    public static Vector2 RenameTitleCenter(Vector2 canvas) => new(canvas.X * 0.5f, RenameBox(canvas).Top + 44f);

    /// <summary>The name field.</summary>
    public static UiRect RenameField(Vector2 canvas) =>
        new(new Vector2(canvas.X * 0.5f, RenameBox(canvas).Top + 108f), new Vector2(FieldWidth, FieldHeight));

    /// <summary>Center of the dim hint under the field.</summary>
    public static Vector2 RenameHintCenter(Vector2 canvas) => new(canvas.X * 0.5f, RenameBox(canvas).Top + 160f);

    private static float RenameButtonY(Vector2 canvas) => RenameBox(canvas).Bottom - Edge - ButtonHeight * 0.5f;

    /// <summary>RENAME (save), on the left.</summary>
    public static UiRect RenameOk(Vector2 canvas) =>
        new(new Vector2(canvas.X * 0.5f - (ButtonGap + ButtonWidth) * 0.5f, RenameButtonY(canvas)),
            new Vector2(ButtonWidth, ButtonHeight));

    /// <summary>CANCEL, on the right.</summary>
    public static UiRect RenameCancel(Vector2 canvas) =>
        new(new Vector2(canvas.X * 0.5f + (ButtonGap + ButtonWidth) * 0.5f, RenameButtonY(canvas)),
            new Vector2(ButtonWidth, ButtonHeight));

    // ---- Teleport list ----

    /// <summary>The list panel: its rows, search field and footer.</summary>
    public static SearchListLayout ListLayout(Vector2 canvas) =>
        new(new UiRect(canvas * 0.5f, new Vector2(PanelWidth, PanelHeight)));

    /// <summary>The title: the current waystone's name, ending short of the pencil when the player may rename.</summary>
    public static UiRect Title(Vector2 canvas, bool canRename)
    {
        var row = ListLayout(canvas).TitleRow;
        if (!canRename) return row;
        return UiRect.FromTopLeft(new Vector2(row.Left, row.Top),
            new Vector2(ListRenameButton(canvas).Left - SearchListLayout.Gap - row.Left, row.Size.Y));
    }

    /// <summary>The rename pencil at the right end of the title row (shown only to the first discoverer).</summary>
    public static UiRect ListRenameButton(Vector2 canvas)
    {
        var row = ListLayout(canvas).TitleRow;
        return UiRect.FromTopLeft(new Vector2(row.Right - row.Size.Y, row.Top), new Vector2(row.Size.Y));
    }

    /// <summary>
    /// What <paramref name="point"/> lands on while <paramref name="page"/> is up: the popup's buttons (the pencil only
    /// when <paramref name="canRename"/>), the rename dialog's field and buttons, or the list's pencil, search field and rows
    /// (<paramref name="rowCount"/> rows scrolled by <paramref name="offset"/>, which is clamped here).
    /// </summary>
    public static WaystoneHit HitAt(WaystonePage page, Vector2 point, Vector2 canvas, bool canRename, int rowCount,
        float offset)
    {
        switch (page)
        {
            case WaystonePage.Discovered:
                if (ConfirmButton(canvas, canRename).Contains(point)) return new WaystoneHit(WaystoneHitKind.Confirm);
                if (canRename && RenameButton(canvas).Contains(point)) return new WaystoneHit(WaystoneHitKind.Rename);
                return new WaystoneHit(PopupBox(canvas).Contains(point) ? WaystoneHitKind.Panel : WaystoneHitKind.None);

            case WaystonePage.Rename:
                if (RenameField(canvas).Contains(point)) return new WaystoneHit(WaystoneHitKind.RenameField);
                if (RenameOk(canvas).Contains(point)) return new WaystoneHit(WaystoneHitKind.RenameOk);
                if (RenameCancel(canvas).Contains(point)) return new WaystoneHit(WaystoneHitKind.RenameCancel);
                return new WaystoneHit(RenameBox(canvas).Contains(point) ? WaystoneHitKind.Panel : WaystoneHitKind.None);

            case WaystonePage.List:
            {
                var layout = ListLayout(canvas);
                if (!layout.Panel.Contains(point)) return new WaystoneHit(WaystoneHitKind.None);
                if (canRename && ListRenameButton(canvas).Contains(point)) return new WaystoneHit(WaystoneHitKind.Rename);
                if (layout.SearchBox.Contains(point)) return new WaystoneHit(WaystoneHitKind.Search);
                return layout.RowAt(point, rowCount, offset) is { } r ? new WaystoneHit(WaystoneHitKind.Row, r) : new WaystoneHit(WaystoneHitKind.Panel);
            }

            default:
                return new WaystoneHit(WaystoneHitKind.None);
        }
    }
}
