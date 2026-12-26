using System;
using System.Numerics;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>
/// Pure geometry of the character page in canvas units (no GL), read by the draw and by <see cref="HitAt"/>: a framed panel
/// with the live preview down its left side, the tabs over the rest, the open tab's tiles in a scrolled well under them, and
/// at the right the color picker over the four buttons.
/// </summary>
public static class CharacterLayout
{
    /// <summary>The fixed button labels, in <see cref="Buttons"/>' order.</summary>
    public static readonly string[] ButtonLabels = ["RANDOMIZE", "RESET", "SAVE", "BACK"];

    /// <summary>The unsaved-changes popup's question and its two buttons.</summary>
    public const string ConfirmQuestion = "Discard your changes?";
    public const string ConfirmDetail = "The character is not saved yet.";
    public static readonly string[] ConfirmLabels = ["DISCARD", "CANCEL"];

    public const string Title = "CHARACTER";
    public const string PreviewHint = "Drag to turn, scroll to zoom";

    /// <summary>The tiles in a row.</summary>
    public const int Columns = 4;

    /// <summary>Tile rows one notch of the wheel scrolls.</summary>
    public const float WheelStepRows = 0.5f;

    private const float PanelWidth = 1640f;
    private const float PanelMargin = 32f;
    // A tall canvas (a small GUI scale) centers the page instead of stretching it
    private const float PanelMaxHeight = 1240f;
    private const float Pad = 28f;
    private const float TitleHeight = 80f;
    private const float Gap = 22f;
    private const float PreviewWidth = 500f;
    private const float TabHeight = 44f;
    private const float TabGap = 8f;
    // A tab is as wide as its letters plus this many more
    private const int TabPadLetters = 3;
    private const float PickerWidth = 364f;
    private const float PickerPad = 16f;
    private const float PickerHeader = 44f;
    private const float PickerHeight = 612f;
    private const float ButtonHeight = 56f;
    private const float ButtonGap = 12f;
    // The left column holds the longest label
    private const float WideButton = 208f;
    private const float WellPad = 10f;
    // Four whole rows fit the smallest canvas
    private const float RowHeight = 204f;
    private const float TileGap = 10f;
    private const float TileLabelHeight = 30f;

    private static readonly CharacterHitKind[] Buttons =
        [CharacterHitKind.Randomize, CharacterHitKind.Reset, CharacterHitKind.Save, CharacterHitKind.Back];

    public static UiRect Panel(Vector2 screen) =>
        new(screen * 0.5f, new Vector2(PanelWidth, MathF.Min(screen.Y - 2f * PanelMargin, PanelMaxHeight)));

    public static float TitleTop(Vector2 screen) => Panel(screen).Top + Pad;

    private static float BodyTop(Vector2 screen) => Panel(screen).Top + TitleHeight;

    private static float BodyBottom(Vector2 screen) => Panel(screen).Bottom - Pad;

    /// <summary>The well the character stands in.</summary>
    public static UiRect Preview(Vector2 screen) => UiRect.FromTopLeft(new Vector2(Panel(screen).Left + Pad, BodyTop(screen)),
        new Vector2(PreviewWidth, BodyBottom(screen) - BodyTop(screen)));

    private static float TabsLeft(Vector2 screen) => Preview(screen).Right + Gap;

    private static float TabsWidth(Vector2 screen) => Panel(screen).Right - Pad - TabsLeft(screen);

    /// <summary>A category's tab, as wide as its name asks; together they span the page.</summary>
    public static UiRect Tab(CharacterCategory category, Vector2 screen)
    {
        var before = 0;
        var letters = 0;
        foreach (var other in CharacterCategories.All)
        {
            var width = CharacterCategories.Label(other).Length + TabPadLetters;
            if (other < category) before += width;
            letters += width;
        }
        var unit = (TabsWidth(screen) - (CharacterCategories.All.Length - 1) * TabGap) / letters;
        return UiRect.FromTopLeft(new Vector2(TabsLeft(screen) + before * unit + (int)category * TabGap, BodyTop(screen)),
            new Vector2((CharacterCategories.Label(category).Length + TabPadLetters) * unit, TabHeight));
    }

    private static float ContentTop(Vector2 screen) => BodyTop(screen) + TabHeight + Gap;

    /// <summary>The picker's card.</summary>
    public static UiRect PickerCard(Vector2 screen) => UiRect.FromTopLeft(
        new Vector2(Panel(screen).Right - Pad - PickerWidth, ContentTop(screen)), new Vector2(PickerWidth, PickerHeight));

    /// <summary>The heading over the picker for <paramref name="category"/>.</summary>
    public static string PickerHeading(CharacterCategory category) => category switch
    {
        CharacterCategory.Eyes => "EYE COLOR",
        CharacterCategory.Shoes => "SHOE COLOR",
        _ => $"{CharacterCategories.Label(category)} COLOR",
    };

    /// <summary>The middle of the line between the card and the buttons that says whether the look is saved.</summary>
    public static Vector2 Status(Vector2 screen) =>
        new(PickerCard(screen).Center.X, (PickerCard(screen).Bottom + Button(0, screen).Top) * 0.5f);

    /// <summary>The vertical center of the card's heading.</summary>
    public static float PickerHeadingY(Vector2 screen) => PickerCard(screen).Top + PickerHeader * 0.5f;

    /// <summary>The color picker for <paramref name="part"/>'s presets.</summary>
    public static ColorPickerLayout Picker(LookColor part, Vector2 screen)
    {
        var card = PickerCard(screen);
        return new ColorPickerLayout(UiRect.FromTopLeft(new Vector2(card.Left + PickerPad, card.Top + PickerHeader),
                new Vector2(card.Size.X - 2f * PickerPad, card.Size.Y - PickerHeader - PickerPad)),
            ColorPresets.Of(part).Count);
    }

    /// <summary>The sunken well the tiles scroll in.</summary>
    public static UiRect Well(Vector2 screen) => UiRect.FromTopLeft(new Vector2(TabsLeft(screen), ContentTop(screen)),
        new Vector2(PickerCard(screen).Left - Gap - TabsLeft(screen), BodyBottom(screen) - ContentTop(screen)));

    /// <summary>The scrolled rows of <paramref name="count"/> tiles.</summary>
    public static ScrollViewLayout List(int count, Vector2 screen)
    {
        var well = Well(screen);
        return new ScrollViewLayout(UiRect.FromTopLeft(new Vector2(well.Left + WellPad, well.Top + WellPad),
                new Vector2(well.Size.X - 3f * WellPad - UiConfig.ScrollbarWidth, well.Size.Y - 2f * WellPad)), RowHeight,
            (count + Columns - 1) / Columns);
    }

    /// <summary>The scrollbar's track, right of the tiles.</summary>
    public static UiRect ScrollTrack(Vector2 screen)
    {
        var well = Well(screen);
        return UiRect.FromTopLeft(new Vector2(well.Right - WellPad - UiConfig.ScrollbarWidth, well.Top + WellPad),
            new Vector2(UiConfig.ScrollbarWidth, well.Size.Y - 2f * WellPad));
    }

    /// <summary>Tile <paramref name="index"/> of a list scrolled by <paramref name="offset"/>; it may lie outside the
    /// view.</summary>
    public static UiRect Tile(int index, in ScrollViewLayout list, float offset)
    {
        var row = list.RowRect(index / Columns, offset);
        var pitch = (row.Size.X + TileGap) / Columns;
        return UiRect.FromTopLeft(new Vector2(row.Left + index % Columns * pitch, row.Top),
            new Vector2(pitch - TileGap, RowHeight - TileGap));
    }

    /// <summary>The part of a tile its character is drawn in, over its name.</summary>
    public static UiRect TileFigure(UiRect tile)
    {
        const float rim = 2f * Bevel.PixelSize;
        return UiRect.FromTopLeft(new Vector2(tile.Left + rim, tile.Top + rim),
            new Vector2(tile.Size.X - 2f * rim, tile.Size.Y - TileLabelHeight - rim));
    }

    /// <summary>The center of a tile's name.</summary>
    public static Vector2 TileLabel(UiRect tile) => new(tile.Center.X, tile.Bottom - TileLabelHeight * 0.5f - 1f);

    /// <summary>Button <paramref name="index"/> of <see cref="ButtonLabels"/>: two rows of two at the bottom right.</summary>
    public static UiRect Button(int index, Vector2 screen)
    {
        var top = BodyBottom(screen) - 2f * ButtonHeight - ButtonGap + index / 2 * (ButtonHeight + ButtonGap);
        var left = PickerCard(screen).Left;
        const float second = WideButton + ButtonGap;
        return index % 2 == 0
            ? UiRect.FromTopLeft(new Vector2(left, top), new Vector2(WideButton, ButtonHeight))
            : UiRect.FromTopLeft(new Vector2(left + second, top), new Vector2(PickerWidth - second, ButtonHeight));
    }

    public static CharacterHit HitAt(Vector2 point, Vector2 screen, CharacterView view)
    {
        // The popup swallows every click beneath it
        if (view.IsConfirming)
            return new(MainMenuLayout.ConfirmYes(screen).Contains(point) ? CharacterHitKind.Discard
                : MainMenuLayout.ConfirmNo(screen).Contains(point) ? CharacterHitKind.KeepEditing
                : CharacterHitKind.None);

        if (Preview(screen).Contains(point)) return new(CharacterHitKind.Preview);
        for (var i = 0; i < Buttons.Length; i++)
            if (Button(i, screen).Contains(point)) return new(Buttons[i]);
        foreach (var category in CharacterCategories.All)
            if (Tab(category, screen).Contains(point)) return new(CharacterHitKind.Category, (int)category);

        var (part, preset) = Picker(CharacterCategories.ColorOf(view.Category), screen).PartAt(point);
        if (part != ColorPickerPart.None) return new(CharacterHitKind.Picker, preset, part);

        var list = List(view.Options.Count, screen);
        if (list.Overflows && ScrollTrack(screen).Contains(point)) return new(CharacterHitKind.Scrollbar);
        if (!list.View.Contains(point)) return new(CharacterHitKind.None);
        var offset = list.Clamp(view.Scroll.Shown);
        for (var i = 0; i < view.Options.Count; i++)
            if (Tile(i, list, offset).Contains(point)) return new(CharacterHitKind.Tile, i);
        return new(CharacterHitKind.None);
    }

    /// <summary>The hex field, when <paramref name="point"/> is on it.</summary>
    public static UiRect? HexAt(Vector2 point, Vector2 screen, CharacterView view) =>
        HitAt(point, screen, view).Part == ColorPickerPart.Hex
            ? Picker(CharacterCategories.ColorOf(view.Category), screen).Hex
            : null;

    /// <summary>Whether the wheel at <paramref name="point"/> scrolls the tiles.</summary>
    public static bool IsOverList(Vector2 point, Vector2 screen) => Well(screen).Contains(point);
}
