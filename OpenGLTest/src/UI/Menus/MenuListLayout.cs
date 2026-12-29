using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The geometry the main menu's list pages (worlds, multiplayer, host) share, in canvas units and GL-free: one centered
/// panel with the title, on the multiplayer page a row for the player's name, the list, a line for a notice and a row of
/// buttons. The panel is as tall as its rows, up to the screen; from there the list scrolls. The draw, the hit-test and
/// the wheel all build it from the same view (<see cref="Of"/>).
/// </summary>
/// <param name="Screen">The canvas size.</param>
/// <param name="Rows">How many rows the list holds.</param>
/// <param name="HasNameRow">Whether the player-name row is there.</param>
public readonly record struct MenuListLayout(Vector2 Screen, int Rows, bool HasNameRow)
{
    /// <summary>A row with the gap to the next one.</summary>
    public const float RowHeight = 88f;

    /// <summary>The room between the panel's edge and what is in it.</summary>
    public const float Pad = 32f;

    public const float ButtonHeight = 64f;

    private const float PanelWidth = 1240f;
    private const float ScreenMargin = 48f;
    private const float HeaderHeight = 84f;
    private const float NameRowHeight = 60f;
    private const float NoticeHeight = 52f;
    private const float ButtonGap = 12f;
    // An empty list keeps the height of this many rows for the line that says so
    private const int MinRows = 2;

    private const float RowGap = 4f;
    private const float RowPad = 12f;
    private const float RowButtonGap = 8f;
    private static readonly Vector2 RowButtonSize = new(142f, 52f);
    private static readonly Vector2 PictureSize = new(112f, 64f);

    private const float NameLabelWidth = 150f;
    private static readonly Vector2 NameFieldSize = new(440f, 44f);
    private static readonly Vector2 NameSaveSize = new(120f, 44f);
    private const float PortFieldWidth = 160f;

    /// <summary>The layout of the list page <paramref name="view"/> shows (or shows a popup over).</summary>
    public static MenuListLayout Of(MainMenuView view, Vector2 screen) =>
        view.Page is MainMenuPage.Multiplayer or MainMenuPage.ConfirmDeleteServer
            ? new MenuListLayout(screen, view.Servers.Count, HasNameRow: true)
            : new MenuListLayout(screen, view.Worlds.Count, HasNameRow: false);

    private float Header => HeaderHeight + (HasNameRow ? NameRowHeight : 0f);

    private const float Footer = NoticeHeight + ButtonHeight + Pad;

    private float ListHeight =>
        MathF.Min(Math.Max(Rows, MinRows) * RowHeight, Screen.Y - 2f * ScreenMargin - Header - Footer);

    public UiRect Panel
    {
        get
        {
            var size = new Vector2(PanelWidth, Header + ListHeight + Footer);
            var topLeft = (Screen - size) * 0.5f;
            return UiRect.FromTopLeft(new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y)), size);
        }
    }

    /// <summary>Top left of the title.</summary>
    public Vector2 TitleAt => new(Panel.Left + Pad, Panel.Top + Pad);

    /// <summary>The list's well, where the rows scroll.</summary>
    public UiRect List => UiRect.FromTopLeft(new Vector2(Panel.Left + Pad, Panel.Top + Header),
        new Vector2(PanelWidth - 2f * Pad, ListHeight));

    /// <summary>The rows in the well.</summary>
    public ScrollViewLayout Scroll => new(List, RowHeight, Rows);

    /// <summary>The scrollbar's track, between the well and the frame.</summary>
    public UiRect Track => UiRect.FromTopLeft(
        new Vector2(List.Right + (Pad - UiConfig.ScrollbarWidth) * 0.5f - RowGap, List.Top),
        new Vector2(UiConfig.ScrollbarWidth, List.Size.Y));

    /// <summary>A row's face: its share of the list less the gap to its neighbors.</summary>
    public UiRect Row(int row, float offset)
    {
        var rect = Scroll.RowRect(row, offset);
        return rect with { Size = rect.Size - new Vector2(2f * RowGap) };
    }

    /// <summary>A row's picture, at its left.</summary>
    public UiRect Picture(int row, float offset)
    {
        var rect = Row(row, offset);
        return new UiRect(new Vector2(rect.Left + RowPad + PictureSize.X * 0.5f, rect.Center.Y), PictureSize);
    }

    /// <summary>A row's button <paramref name="which"/> of <paramref name="count"/>, right-aligned in it.</summary>
    public UiRect RowButton(int row, float offset, int which, int count)
    {
        var rect = Row(row, offset);
        var right = rect.Right - RowPad - (count - 1 - which) * (RowButtonSize.X + RowButtonGap);
        return new UiRect(new Vector2(right - RowButtonSize.X * 0.5f, rect.Center.Y), RowButtonSize);
    }

    /// <summary>The room for a row's name and detail line: from its picture to the first of its <paramref name="buttons"/>.</summary>
    public UiRect RowText(int row, float offset, int buttons)
    {
        var rect = Row(row, offset);
        var left = Picture(row, offset).Right + RowPad;
        var right = RowButton(row, offset, 0, buttons).Left - RowPad;
        return UiRect.FromTopLeft(new Vector2(left, rect.Top), new Vector2(right - left, rect.Size.Y));
    }

    /// <summary>Which of its row's <paramref name="buttons"/> <paramref name="point"/> is on, and the row; null off them all.</summary>
    public (int Row, int Button)? RowButtonAt(Vector2 point, float offset, int buttons)
    {
        if (Scroll.RowAt(point, offset) is not { } row) return null;
        for (var which = 0; which < buttons; which++)
            if (RowButton(row, offset, which, buttons).Contains(point))
                return (row, which);
        return null;
    }

    /// <summary>The notice's box, between the list and the buttons.</summary>
    public UiRect Notice => UiRect.FromTopLeft(new Vector2(List.Left, List.Bottom), new Vector2(List.Size.X, NoticeHeight));

    // The bottom row the buttons share
    private UiRect Bar => UiRect.FromTopLeft(new Vector2(List.Left, List.Bottom + NoticeHeight),
        new Vector2(List.Size.X, ButtonHeight));

    /// <summary>The worlds page's CREATE and BACK.</summary>
    public (UiRect Confirm, UiRect Back) Pair => SplitPair(Bar);

    /// <summary>One of the four equal slots of the multiplayer and host pages' bottom row, left to right.</summary>
    public UiRect Slot(int index)
    {
        var width = (Bar.Size.X - 3f * ButtonGap) * 0.25f;
        return UiRect.FromTopLeft(new Vector2(Bar.Left + index * (width + ButtonGap), Bar.Top), new Vector2(width, ButtonHeight));
    }

    /// <summary>The host page's port field: the right part of the first slot, its label on the left.</summary>
    public UiRect PortField
    {
        get
        {
            var slot = Slot(0);
            return UiRect.FromTopLeft(new Vector2(slot.Right - PortFieldWidth, slot.Top), new Vector2(PortFieldWidth, ButtonHeight));
        }
    }

    // The player-name row's middle line, between the title and the list
    private float NameRowY => List.Top - Pad * 0.5f - NameFieldSize.Y * 0.5f;

    /// <summary>The multiplayer page's player-name field; its label starts at the list's left edge.</summary>
    public UiRect NameField => new(new Vector2(List.Left + NameLabelWidth + NameFieldSize.X * 0.5f, NameRowY), NameFieldSize);

    /// <summary>The SAVE beside the player's name.</summary>
    public UiRect NameSave => new(new Vector2(NameField.Right + RowPad + NameSaveSize.X * 0.5f, NameRowY), NameSaveSize);

    /// <summary>Splits a page's bottom row into the wide button that goes on and the narrower BACK.</summary>
    internal static (UiRect Confirm, UiRect Back) SplitPair(UiRect bar)
    {
        var confirm = MathF.Round((bar.Size.X - ButtonGap) * 0.65f);
        var backLeft = bar.Left + confirm + ButtonGap;
        return (UiRect.FromTopLeft(new Vector2(bar.Left, bar.Top), new Vector2(confirm, bar.Size.Y)),
            UiRect.FromTopLeft(new Vector2(backLeft, bar.Top), new Vector2(bar.Right - backLeft, bar.Size.Y)));
    }
}
