using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>What part of the crafting detail card a click landed on.</summary>
public enum CraftHitKind
{
    None,
    BatchMinus,
    BatchPlus,
    BatchMax,
    CraftButton,
    IngMinus,
    IngPlus,
    MemberChip,
}

/// <summary>One hit-test result inside the crafting detail card.</summary>
public readonly record struct CraftHit(CraftHitKind Kind, int IngredientIndex = -1, ushort MemberId = 0);

/// <summary>
/// GL-free geometry of the [E] inventory's crafting detail card, in canvas units (see
/// <see cref="UiCanvas"/>). The static <c>*For</c> methods are the width/no-overlap policy: the
/// card lives in the free band between the inventory panel and the screen's right margin, is
/// right-anchored there and never crosses the panel. <see cref="Build"/> wraps the card's texts
/// (<see cref="TextWrap"/>) and lays every element out top-down, each wrapped element growing by
/// whole lines and pushing the ones below it down; the draw and <see cref="HitAt"/> read that one
/// built instance, so a click always lands on what was drawn. Y values stored on the instance are
/// content-relative (0 = card top, unscrolled); <see cref="ContentY"/> turns them into canvas Y.
/// </summary>
public sealed class CraftCardLayout
{
    public const float WidthMin = 300f;
    public const float WidthMax = 640f;
    public const float Pad = 14f;
    /// <summary>Width reserved left of the header text for the result icon.</summary>
    public const float IconColumn = 76f;
    public const float HeaderTextTop = 4f;
    public const float TitleLineH = 28f;
    public const float BodyLineH = 20f;
    public const float BatchRowH = 28f;
    public const float HeaderGap = 10f;
    public const float StepBox = 24f;
    public const float BatchCountW = 34f;
    public const float BatchGap = 8f;
    /// <summary>Width of the [max] box; narrow enough that the batch row still fits the minimum card width.</summary>
    public const float MaxButtonW = 56f;
    public const float IngPad = 10f;
    public const float IngTitleLineH = 20f;
    public const float IngBarH = 6f;
    public const float IngFedH = 40f;
    public const float IngStepBox = 26f;
    public const float ChipSize = 36f;
    public const float ChipGap = 6f;
    public const float IngGap = 8f;
    public const float StatusLineH = 22f;
    public const float StatusGap = 8f;
    public const float ButtonH = 46f;
    /// <summary>Height of the placeholder card shown while no recipe is open.</summary>
    public const float EmptyHeight = Pad * 2f + 90f;
    public const float ScrollbarWidth = 6f;
    public const float ThumbMinLength = 24f;
    /// <summary>Canvas pixels one mouse-wheel notch scrolls the card by.</summary>
    public const float WheelStep = 60f;
    /// <summary>Canvas Y of the card's top edge: the top of the side panel's card region.</summary>
    public static float TopFor(Vector2 screen) => SidePanelLayout.CardRegion(screen).Top;

    /// <summary>One ingredient card's content-relative geometry; no arrays, so builds compare by value.</summary>
    public readonly record struct IngredientLayout(float Top, float Height, float TitleY, float BarY,
        float FedY, float ChipsY, int MemberCount);

    // ---- width / no-overlap policy ----

    /// <summary>Left edge of the free band: the side panel's card region's.</summary>
    public static float BandLeft(Vector2 screen) => SidePanelLayout.CardRegion(screen).Left;

    /// <summary>Right edge of the free band: the side panel's card region's.</summary>
    public static float BandRight(Vector2 screen) => SidePanelLayout.CardRegion(screen).Right;

    /// <summary>Card width: the free band, clamped to [<see cref="WidthMin"/>, <see cref="WidthMax"/>].</summary>
    public static float WidthFor(Vector2 screen) =>
        Math.Clamp(BandRight(screen) - BandLeft(screen), WidthMin, WidthMax);

    /// <summary>
    /// Card left edge: right-anchored in the free band, never left of it — a band narrower than
    /// <see cref="WidthMin"/> anchors to the panel and spills toward the screen edge instead.
    /// </summary>
    public static float LeftFor(Vector2 screen) =>
        MathF.Max(BandLeft(screen), BandRight(screen) - WidthFor(screen));

    /// <summary>Tallest viewport: the side panel's card region.</summary>
    public static float MaxHeight(Vector2 screen) => SidePanelLayout.CardRegion(screen).Size.Y;

    public static float InnerWidthFor(Vector2 screen) => WidthFor(screen) - 2f * Pad;

    public static int ChipsPerRowFor(Vector2 screen) =>
        Math.Max(1, (int)((InnerWidthFor(screen) - IngPad * 2f + ChipGap) / (ChipSize + ChipGap)));

    /// <summary>Width the header's title and "makes" lines wrap against (right of the icon).</summary>
    public static float HeadAvail(Vector2 screen) => InnerWidthFor(screen) - IconColumn;

    public static float IngTitleAvail(Vector2 screen) => InnerWidthFor(screen) - IngPad * 2f;

    public static float StatusAvail(Vector2 screen) => InnerWidthFor(screen) - 8f;

    // ---- built instance ----

    public Vector2 Screen { get; }
    public CraftingRecipe Recipe { get; }
    /// <summary>Canvas Y of the card's top edge (<see cref="TopFor"/>).</summary>
    public float Top { get; }
    public float Left { get; }
    public float Width { get; }
    public float InnerWidth { get; }
    public int ChipsPerRow { get; }
    public float BatchLabelWidth { get; }
    public string[] TitleLines { get; }
    public string[] MakesLines { get; }
    public string[] StatusLines { get; }
    public string[][] IngredientTitleLines { get; }
    public float TitleY { get; }
    public float MakesY { get; }
    public float BatchTextY { get; }
    public float BatchCenterY { get; }
    public float HeaderHeight { get; }
    public IngredientLayout[] Ingredients { get; }
    public float StatusY { get; }
    public float ButtonY { get; }
    /// <summary>Full height of the grown card's content.</summary>
    public float ContentHeight { get; }
    /// <summary>Height of the drawn card: the content, capped at <see cref="MaxHeight"/>.</summary>
    public float ViewHeight { get; }
    /// <summary>Whether the content is taller than the viewport, so the card scrolls and clips.</summary>
    public bool Overflows { get; }

    private CraftCardLayout(Vector2 screen, CraftingRecipe recipe, float batchLabelWidth,
        string[] titleLines, string[] makesLines, string[][] ingredientTitleLines, string[] statusLines)
    {
        Screen = screen;
        Recipe = recipe;
        Top = TopFor(screen);
        Left = LeftFor(screen);
        Width = WidthFor(screen);
        InnerWidth = InnerWidthFor(screen);
        ChipsPerRow = ChipsPerRowFor(screen);
        BatchLabelWidth = batchLabelWidth;
        TitleLines = titleLines;
        MakesLines = makesLines;
        IngredientTitleLines = ingredientTitleLines;
        StatusLines = statusLines;

        // Header: title lines, "makes" lines, then the batch row. For one line of each this is
        // 4 + 28 + 20 + 4 + 28 = 84, so a single-line card matches the old fixed header exactly.
        var y = Pad;
        TitleY = y + HeaderTextTop;
        MakesY = TitleY + Math.Max(1, titleLines.Length) * TitleLineH;
        BatchTextY = MakesY + Math.Max(1, makesLines.Length) * BodyLineH + 4f;
        BatchCenterY = BatchTextY + 8f;
        HeaderHeight = BatchTextY + BatchRowH - y;
        y += HeaderHeight + HeaderGap;

        var ingredients = recipe.Ingredients;
        Ingredients = new IngredientLayout[ingredients.Length];
        for (var i = 0; i < ingredients.Length; i++)
        {
            var members = ingredients[i].AcceptedIds;
            var top = y;
            var titleY = top + IngPad;
            var barY = titleY + Math.Max(1, ingredientTitleLines[i].Length) * IngTitleLineH;
            var fedY = barY + IngBarH + 6f;
            var chipsY = fedY + IngFedH + 6f;
            var rows = Math.Max(1, (members.Length + ChipsPerRow - 1) / ChipsPerRow);
            var height = chipsY - top + rows * (ChipSize + ChipGap) - ChipGap + IngPad;
            Ingredients[i] = new IngredientLayout(top, height, titleY, barY, fedY, chipsY, members.Length);
            y += height + IngGap;
        }

        StatusY = y;
        y += Math.Max(1, statusLines.Length) * StatusLineH + StatusGap;
        ButtonY = y;
        ContentHeight = y + ButtonH + Pad;

        ViewHeight = MathF.Min(ContentHeight, MaxHeight(screen));
        Overflows = ScrollList.Overflows(ContentHeight, ViewHeight);
    }

    /// <summary>
    /// Wraps the card's texts for <paramref name="screen"/> and lays the grown card out.
    /// <paramref name="measureHead"/> measures at the title's draw scale, <paramref name="measureBody"/>
    /// at the body's; <paramref name="ingredientLabels"/> is one title per recipe ingredient.
    /// </summary>
    public static CraftCardLayout Build(Vector2 screen, CraftingRecipe recipe, string title, string makes,
        string[] ingredientLabels, string status, float batchLabelWidth, TextMeasure measureHead,
        TextMeasure measureBody)
    {
        if (ingredientLabels.Length != recipe.Ingredients.Length)
            throw new ArgumentException(
                $"Expected {recipe.Ingredients.Length} ingredient labels, got {ingredientLabels.Length}.",
                nameof(ingredientLabels));

        var scratch = new List<string>();
        var headAvail = HeadAvail(screen);
        var titleLines = WrapToArray(title, headAvail, measureHead, scratch);
        var makesLines = WrapToArray(makes, headAvail, measureBody, scratch);

        var ingAvail = IngTitleAvail(screen);
        var ingLines = new string[ingredientLabels.Length][];
        for (var i = 0; i < ingredientLabels.Length; i++)
            ingLines[i] = WrapToArray(ingredientLabels[i], ingAvail, measureBody, scratch);

        var statusLines = WrapToArray(status, StatusAvail(screen), measureBody, scratch);
        return new CraftCardLayout(screen, recipe, batchLabelWidth, titleLines, makesLines, ingLines, statusLines);
    }

    private static string[] WrapToArray(string text, float maxWidth, TextMeasure measure, List<string> scratch)
    {
        scratch.Clear();
        TextWrap.Wrap(text, maxWidth, measure, scratch);
        return scratch.ToArray();
    }

    // ---- geometry helpers (canvas units) ----

    public float ClampScroll(float offset) => ScrollList.Clamp(offset, ContentHeight, ViewHeight);

    /// <summary>Canvas Y of content-relative <paramref name="y"/> with the card scrolled by <paramref name="scroll"/>.</summary>
    public float ContentY(float y, float scroll) => Top + y - scroll;

    public Vector2 CardCenter => new(Left + Width * 0.5f, Top + ViewHeight * 0.5f);
    public Vector2 CardSize => new(Width, ViewHeight);
    /// <summary>Left edge of the header text, right of the icon column.</summary>
    public float TextX => Left + Pad + IconColumn;

    /// <summary>The result's icon size: an item's flat sprite, or a block's spinning cube, which reads smaller at
    /// the same size and gets a little more.</summary>
    public const float ResultItemIcon = 56f;
    public const float ResultBlockIcon = 60f;

    /// <summary>An ingredient's fed-member icon, and a member chip's icon.</summary>
    public const float FedIcon = 30f;
    public const float ChipIcon = 26f;

    // The fed icon's center from the ingredient's left edge, and the fed text's left from the icon's center
    private const float FedIconInset = 16f;
    private const float FedTextOffset = 24f;
    // A chip's icon rides this far above the chip's middle, clear of the owned count in its bottom-right corner,
    // which sits this far inside the chip's corner
    private const float ChipIconLift = 3f;
    private const float ChipCountInset = 3f;
    // The fed text never shrinks narrower than this, even when the steppers crowd it
    private const float FedTextMinWidth = 20f;

    public Vector2 IconCenter(float scroll) => new(Left + Pad + 32f, ContentY(Pad, scroll) + 38f);

    /// <summary>The scissor the scrolled content is clipped to: the card inside its rim.</summary>
    public UiRect Viewport => UiRect.FromTopLeft(new Vector2(Left, Top + 2f), new Vector2(Width, ViewHeight - 4f));

    /// <summary>The hairline between the header and the ingredients, across the inner width.</summary>
    public UiRect Separator(float scroll) =>
        new(new Vector2(Left + Width * 0.5f, ContentY(Pad + HeaderHeight + HeaderGap - 5f, scroll)),
            new Vector2(InnerWidth, UiTheme.Border.Thin));

    /// <summary>Left edge of an ingredient's content (its title, bar and chips).</summary>
    public float IngLeft => Left + Pad + IngPad;

    /// <summary>Ingredient <paramref name="i"/>'s sunken card, across the inner width.</summary>
    public UiRect IngredientCard(int i, float scroll) =>
        UiRect.FromTopLeft(new Vector2(Left + Pad, ContentY(Ingredients[i].Top, scroll)),
            new Vector2(InnerWidth, Ingredients[i].Height));

    /// <summary>Ingredient <paramref name="i"/>'s fed bar (the full track; the fill takes a share from its left).</summary>
    public UiRect IngBar(int i, float scroll) =>
        UiRect.FromTopLeft(new Vector2(IngLeft, ContentY(Ingredients[i].BarY, scroll)),
            new Vector2(InnerWidth - IngPad * 2f, IngBarH));

    /// <summary>Center of ingredient <paramref name="i"/>'s fed-member icon (a "?" while nothing is fed).</summary>
    public Vector2 FedIconCenter(int i, float scroll) =>
        new(IngLeft + FedIconInset, ContentY(Ingredients[i].FedY, scroll) + IngFedH * 0.5f);

    /// <summary>Left edge of ingredient <paramref name="i"/>'s "n / m fed" text, right of its icon.</summary>
    public float FedTextLeft(int i, float scroll) => FedIconCenter(i, scroll).X + FedTextOffset;

    /// <summary>The width ingredient <paramref name="i"/>'s fed text may use before it meets the minus stepper.</summary>
    public float FedTextWidth(int i, float scroll) =>
        MathF.Max(FedTextMinWidth,
            IngMinusCenter(i, scroll).X - IngStepBox * 0.5f - FedTextLeft(i, scroll) - UiTheme.Space.Sm);

    /// <summary>Where member chip <paramref name="pos"/>'s icon goes: lifted clear of its owned count.</summary>
    public Vector2 ChipIconCenter(int i, int pos, float scroll) =>
        ChipCenter(i, pos, scroll) - new Vector2(0f, ChipIconLift);

    /// <summary>The bottom-right corner member chip <paramref name="pos"/>'s owned count ends at.</summary>
    public Vector2 ChipCountCorner(int i, int pos, float scroll) =>
        ChipCenter(i, pos, scroll) + new Vector2(ChipSize * 0.5f - ChipCountInset);

    public Vector2 BatchMinusCenter(float scroll) =>
        new(TextX + BatchLabelWidth + BatchGap + StepBox * 0.5f, ContentY(BatchCenterY, scroll));

    public Vector2 BatchCountCenter(float scroll)
    {
        var minus = BatchMinusCenter(scroll);
        return new Vector2(minus.X + StepBox * 0.5f + BatchGap + BatchCountW * 0.5f, minus.Y);
    }

    public Vector2 BatchPlusCenter(float scroll)
    {
        var count = BatchCountCenter(scroll);
        return new Vector2(count.X + BatchCountW * 0.5f + BatchGap + StepBox * 0.5f, count.Y);
    }

    public Vector2 BatchMaxCenter(float scroll)
    {
        var plus = BatchPlusCenter(scroll);
        return new Vector2(plus.X + StepBox * 0.5f + BatchGap + MaxButtonW * 0.5f, plus.Y);
    }

    public Vector2 IngPlusCenter(int i, float scroll) =>
        new(Left + Width - Pad - IngPad - IngStepBox * 0.5f, ContentY(Ingredients[i].FedY, scroll) + IngFedH * 0.5f);

    public Vector2 IngMinusCenter(int i, float scroll)
    {
        var plus = IngPlusCenter(i, scroll);
        return new Vector2(plus.X - IngStepBox - 8f, plus.Y);
    }

    public Vector2 ChipCenter(int i, int pos, float scroll)
    {
        var col = pos % ChipsPerRow;
        var row = pos / ChipsPerRow;
        return new Vector2(
            Left + Pad + IngPad + ChipSize * 0.5f + col * (ChipSize + ChipGap),
            ContentY(Ingredients[i].ChipsY, scroll) + ChipSize * 0.5f + row * (ChipSize + ChipGap));
    }

    public Vector2 ButtonCenter(float scroll) => new(Left + Width * 0.5f, ContentY(ButtonY, scroll) + ButtonH * 0.5f);
    public Vector2 ButtonSize => new(InnerWidth, ButtonH);

    /// <summary>The scrollbar track down the card's right padding, inset by <see cref="Pad"/> top and bottom.</summary>
    public (Vector2 Center, Vector2 Size) TrackRect()
    {
        var length = TrackLength;
        return (new Vector2(TrackX, Top + Pad + length * 0.5f), new Vector2(ScrollbarWidth, length));
    }

    public (Vector2 Center, Vector2 Size) ThumbRect(float scroll)
    {
        var (start, length) = ScrollList.Thumb(TrackLength, ContentHeight, ViewHeight, scroll, ThumbMinLength);
        return (new Vector2(TrackX, Top + Pad + start + length * 0.5f), new Vector2(ScrollbarWidth, length));
    }

    private float TrackX => Left + Width - Pad * 0.5f;
    private float TrackLength => MathF.Max(0f, ViewHeight - Pad * 2f);

    /// <summary>Whether a canvas point lies on the drawn card (its viewport, not the scrolled content).</summary>
    public bool Contains(Vector2 point) =>
        point.X >= Left && point.X <= Left + Width && point.Y >= Top && point.Y <= Top + ViewHeight;

    /// <summary>
    /// The control under a canvas point with the card scrolled by <paramref name="scroll"/>; None
    /// outside the viewport, so content scrolled out of view never responds.
    /// </summary>
    public CraftHit HitAt(Vector2 point, float scroll)
    {
        if (!Contains(point)) return new CraftHit(CraftHitKind.None);
        if (InBox(point, ButtonCenter(scroll), ButtonSize))
            return new CraftHit(CraftHitKind.CraftButton);
        if (InBox(point, BatchMinusCenter(scroll), new Vector2(StepBox)))
            return new CraftHit(CraftHitKind.BatchMinus);
        if (InBox(point, BatchPlusCenter(scroll), new Vector2(StepBox)))
            return new CraftHit(CraftHitKind.BatchPlus);
        if (InBox(point, BatchMaxCenter(scroll), new Vector2(MaxButtonW, StepBox)))
            return new CraftHit(CraftHitKind.BatchMax);

        for (var i = 0; i < Ingredients.Length; i++)
        {
            // An ingredient with nothing to pick is fed by itself and has no controls
            if (!Recipe.Ingredients[i].HasAlternatives) continue;
            if (InBox(point, IngMinusCenter(i, scroll), new Vector2(IngStepBox)))
                return new CraftHit(CraftHitKind.IngMinus, i);
            if (InBox(point, IngPlusCenter(i, scroll), new Vector2(IngStepBox)))
                return new CraftHit(CraftHitKind.IngPlus, i);
            for (var c = 0; c < Ingredients[i].MemberCount; c++)
                if (InBox(point, ChipCenter(i, c, scroll), new Vector2(ChipSize)))
                    return new CraftHit(CraftHitKind.MemberChip, i, Recipe.Ingredients[i].AcceptedIds[c]);
        }
        return new CraftHit(CraftHitKind.None);
    }

    internal static bool InBox(Vector2 point, Vector2 center, Vector2 size) =>
        MathF.Abs(point.X - center.X) <= size.X * 0.5f
        && MathF.Abs(point.Y - center.Y) <= size.Y * 0.5f;
}
