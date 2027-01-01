using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>
/// Pure geometry of the character page in canvas units (no GL), read by the draw and by <see cref="HitAt"/>: a framed panel
/// with the live preview down its left side, two rows of tabs over the rest, under them the open tab's tiles in a scrolled well,
/// below the rows of choices the tab may have, and at the right the color picker over the four buttons.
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
    public const string DefaultLabel = "DEFAULT COLOR";
    public const string NoColorHeading = "COLOR";
    public const string ClearLabel = "CLEAR SCARS";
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
    private const int TabPadLetters = 2;
    private const float PickerWidth = 364f;
    private const float PickerPad = 16f;
    private const float PickerHeader = 54f;
    private const float PickerHeight = 612f;
    // The card of a tab without a color: the heading and a few lines
    private const float NoColorHeight = 132f;
    private const float PartHeight = 34f;
    private const float PartGap = 8f;
    private const float DefaultHeight = 38f;
    private const float ChoiceHeight = 46f;
    private const float ChoiceGap = 12f;
    // The room of a row's heading: per letter, and between it and the buttons
    private const float ChoiceHeadingLetter = 19f;
    private const float ChoiceHeadingGap = 16f;
    private const float NoteHeight = 24f;
    private const float ButtonHeight = 56f;
    private const float ButtonGap = 12f;
    // The left column holds the longest label
    private const float WideButton = 208f;
    private const float WellPad = 10f;
    // Four whole rows fit the smallest canvas
    private const float RowHeight = 192f;
    private const float TileGap = 10f;
    private const float TileLabelHeight = 30f;
    private const float TileCaptionHeight = 28f;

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

    /// <summary>A category's tab, as wide as its name asks; each row of them spans the page.</summary>
    public static UiRect Tab(CharacterCategory category, Vector2 screen)
    {
        var rowIndex = Array.FindIndex(CharacterCategories.Rows, tabs => Array.IndexOf(tabs, category) >= 0);
        var row = CharacterCategories.Rows[rowIndex];
        var before = 0;
        var letters = 0;
        foreach (var other in row)
        {
            var width = CharacterCategories.Label(other).Length + TabPadLetters;
            if (other < category) before += width;
            letters += width;
        }
        var unit = (TabsWidth(screen) - (row.Length - 1) * TabGap) / letters;
        return UiRect.FromTopLeft(new Vector2(TabsLeft(screen) + before * unit + Array.IndexOf(row, category) * TabGap,
                BodyTop(screen) + rowIndex * (TabHeight + TabGap)),
            new Vector2((CharacterCategories.Label(category).Length + TabPadLetters) * unit, TabHeight));
    }

    private static float ContentTop(Vector2 screen) => BodyTop(screen) + CharacterCategories.Rows.Length * (TabHeight + TabGap) - TabGap + Gap;

    /// <summary>The picker's card, whole.</summary>
    public static UiRect PickerCard(Vector2 screen) => UiRect.FromTopLeft(
        new Vector2(Panel(screen).Right - Pad - PickerWidth, ContentTop(screen)), new Vector2(PickerWidth, PickerHeight));

    /// <summary>The card of a tab with nothing to color.</summary>
    public static UiRect NoColorCard(CharacterCategory category, Vector2 screen)
    {
        var card = PickerCard(screen);
        var height = category == CharacterCategory.Scars ? NoColorHeight + PickerPad + DefaultHeight : NoColorHeight;
        return UiRect.FromTopLeft(new Vector2(card.Left, card.Top), card.Size with { Y = height });
    }

    /// <summary>The button at the foot of the scars' card that takes them all off.</summary>
    public static UiRect ClearButton(Vector2 screen)
    {
        var card = NoColorCard(CharacterCategory.Scars, screen);
        return UiRect.FromTopLeft(new Vector2(card.Left + PickerPad, card.Bottom - PickerPad - DefaultHeight),
            new Vector2(card.Size.X - 2f * PickerPad, DefaultHeight));
    }

    /// <summary>Where <see cref="NoColorNote"/> stands on it.</summary>
    public static UiRect NoColorText(Vector2 screen)
    {
        var card = PickerCard(screen);
        return UiRect.FromTopLeft(new Vector2(card.Left + PickerPad, card.Top + PickerHeader),
            new Vector2(card.Size.X - 2f * PickerPad, NoColorHeight - PickerHeader - PickerPad));
    }

    /// <summary>Why <paramref name="category"/> has nothing to color.</summary>
    public static string NoColorNote(CharacterCategory category) => category switch
    {
        CharacterCategory.Nose or CharacterCategory.Mouth or CharacterCategory.Ears or CharacterCategory.Scars => "In the color of the skin, which is picked under BODY.",
        CharacterCategory.Eyes => "These eyes are shut: there is no iris to color and no lid to close.",
        _ => "Nothing to color here.",
    };

    /// <summary>The heading over the picker for <paramref name="category"/>, unless two parts share it.</summary>
    public static string PickerHeading(CharacterCategory category) => category switch
    {
        CharacterCategory.Body => "SKIN COLOR",
        CharacterCategory.Mouth => "LIP COLOR",
        CharacterCategory.Eyes => "EYE COLOR",
        CharacterCategory.Shoes => "SHOE COLOR",
        _ => $"{CharacterCategories.Label(category)} COLOR",
    };

    /// <summary>The middle of the line between the card and the buttons that says whether the look is saved.</summary>
    public static Vector2 Status(Vector2 screen) =>
        new(PickerCard(screen).Center.X, (PickerCard(screen).Bottom + Button(0, screen).Top) * 0.5f);

    /// <summary>The vertical center of the card's heading.</summary>
    public static float PickerHeadingY(Vector2 screen) => PickerCard(screen).Top + PickerHeader * 0.5f;

    /// <summary>One of the two tabs in place of the heading, when the piece (0) has an accent (1).</summary>
    public static UiRect PartTab(int index, Vector2 screen)
    {
        var card = PickerCard(screen);
        var width = (card.Size.X - 2f * PickerPad - PartGap) * 0.5f;
        return UiRect.FromTopLeft(new Vector2(card.Left + PickerPad + index * (width + PartGap), PickerHeadingY(screen) - PartHeight * 0.5f),
            new Vector2(width, PartHeight));
    }

    /// <summary>The button under the picker that gives a piece its own colors back.</summary>
    public static UiRect DefaultButton(Vector2 screen)
    {
        var card = PickerCard(screen);
        return UiRect.FromTopLeft(new Vector2(card.Left + PickerPad, card.Bottom - PickerPad - DefaultHeight),
            new Vector2(card.Size.X - 2f * PickerPad, DefaultHeight));
    }

    /// <summary>The color picker for what <paramref name="view"/> edits; null while that is nothing.</summary>
    public static ColorPickerLayout? Picker(CharacterView view, Vector2 screen)
    {
        if (view.Part is not { } part) return null;
        var card = PickerCard(screen);
        var bottom = view.OffersDefault ? DefaultButton(screen).Top - ButtonGap : card.Bottom - PickerPad;
        return new ColorPickerLayout(UiRect.FromTopLeft(new Vector2(card.Left + PickerPad, card.Top + PickerHeader),
            new Vector2(card.Size.X - 2f * PickerPad, bottom - card.Top - PickerHeader)), ColorPresets.Of(part).Count);
    }

    private static float WellWidth(Vector2 screen) => PickerCard(screen).Left - Gap - TabsLeft(screen);

    /// <summary>The room before <paramref name="choice"/>'s buttons, for its heading.</summary>
    public static float ChoiceHeadingWidth(in CharacterChoice choice) =>
        choice.Heading is { } heading ? heading.Length * ChoiceHeadingLetter + ChoiceHeadingGap : 0f;

    /// <summary>Button <paramref name="index"/> of <paramref name="choice"/>, the open tab's row number <paramref name="row"/>: the
    /// row spans the tiles under it.</summary>
    public static UiRect Choice(in CharacterChoice choice, int row, int index, Vector2 screen)
    {
        var heading = ChoiceHeadingWidth(choice);
        var width = (WellWidth(screen) - heading - (choice.Labels.Length - 1) * TabGap) / choice.Labels.Length;
        return UiRect.FromTopLeft(new Vector2(TabsLeft(screen) + heading + index * (width + TabGap),
            ContentTop(screen) + row * (ChoiceHeight + ChoiceGap)), new Vector2(width, ChoiceHeight));
    }

    /// <summary>The left end and the middle line of row <paramref name="row"/>'s heading.</summary>
    public static Vector2 ChoiceHeading(int row, Vector2 screen) =>
        new(TabsLeft(screen) + Bevel.PixelSize, ContentTop(screen) + row * (ChoiceHeight + ChoiceGap) + ChoiceHeight * 0.5f);

    /// <summary>The middle of the quiet line over the tiles (<see cref="CharacterView.Note"/>).</summary>
    public static Vector2 Note(CharacterView view, Vector2 screen) => new(Well(view, screen).Center.X,
        Well(view, screen).Top - ChoiceGap - NoteHeight * 0.5f);

    /// <summary>The sunken well the tiles scroll in, under the open tab's choices.</summary>
    public static UiRect Well(CharacterView view, Vector2 screen)
    {
        var top = ContentTop(screen) + view.Choices.Count * (ChoiceHeight + ChoiceGap);
        if (view.Note != null) top += NoteHeight + ChoiceGap;
        return UiRect.FromTopLeft(new Vector2(TabsLeft(screen), top), new Vector2(WellWidth(screen), BodyBottom(screen) - top));
    }

    /// <summary>The scrolled rows of the open tab's tiles.</summary>
    public static ScrollViewLayout List(CharacterView view, Vector2 screen)
    {
        var well = Well(view, screen);
        return new ScrollViewLayout(UiRect.FromTopLeft(new Vector2(well.Left + WellPad, well.Top + WellPad),
                new Vector2(well.Size.X - 3f * WellPad - UiConfig.ScrollbarWidth, well.Size.Y - 2f * WellPad)), RowHeight,
            (view.Options.Count + Columns - 1) / Columns);
    }

    /// <summary>The scrollbar's track, right of the tiles.</summary>
    public static UiRect ScrollTrack(CharacterView view, Vector2 screen)
    {
        var well = Well(view, screen);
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

    /// <summary>The part of a tile its character is drawn in, over its name and, for a scar, under the name of its place.</summary>
    public static UiRect TileFigure(UiRect tile, bool hasCaption)
    {
        const float rim = 2f * Bevel.PixelSize;
        var top = hasCaption ? TileCaptionHeight : rim;
        return UiRect.FromTopLeft(new Vector2(tile.Left + rim, tile.Top + top),
            new Vector2(tile.Size.X - 2f * rim, tile.Size.Y - TileLabelHeight - top));
    }

    /// <summary>The middle of the line at the top of a scar's tile that names its place.</summary>
    public static Vector2 TileCaption(UiRect tile) => new(tile.Center.X, tile.Top + TileCaptionHeight * 0.5f + 1f);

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

        if (PickerCard(screen).Contains(point)) return CardHitAt(point, screen, view);
        var choices = view.Choices;
        for (var row = 0; row < choices.Count; row++)
        for (var i = 0; i < choices[row].Labels.Length; i++)
            if (choices[row].IsOpen && Choice(choices[row], row, i, screen).Contains(point)) return new(choices[row].Kind, i);

        var list = List(view, screen);
        if (list.Overflows && ScrollTrack(view, screen).Contains(point)) return new(CharacterHitKind.Scrollbar);
        if (!list.View.Contains(point)) return new(CharacterHitKind.None);
        var offset = list.Clamp(view.Scroll.Shown);
        for (var i = 0; i < view.Options.Count; i++)
            if (Tile(i, list, offset).Contains(point)) return new(CharacterHitKind.Tile, i);
        return new(CharacterHitKind.None);
    }

    private static CharacterHit CardHitAt(Vector2 point, Vector2 screen, CharacterView view)
    {
        if (view.Category == CharacterCategory.Scars && ClearButton(screen).Contains(point)) return new(CharacterHitKind.ClearScars);
        if (Picker(view, screen) is not { } picker) return new(CharacterHitKind.None);
        for (var i = 0; i < 2 && view.Parts.AreTwo; i++)
            if (PartTab(i, screen).Contains(point)) return new(CharacterHitKind.Part, i);
        if (view.OffersDefault && DefaultButton(screen).Contains(point)) return new(CharacterHitKind.DefaultColor);
        var (part, preset) = picker.PartAt(point);
        return part == ColorPickerPart.None ? new(CharacterHitKind.None) : new(CharacterHitKind.Picker, preset, part);
    }

    /// <summary>The hex field, when <paramref name="point"/> is on it.</summary>
    public static UiRect? HexAt(Vector2 point, Vector2 screen, CharacterView view) =>
        HitAt(point, screen, view).Part == ColorPickerPart.Hex ? Picker(view, screen)?.Hex : null;

    /// <summary>Whether the wheel at <paramref name="point"/> scrolls the tiles.</summary>
    public static bool IsOverList(Vector2 point, CharacterView view, Vector2 screen) => Well(view, screen).Contains(point);
}
