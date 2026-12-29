using System;
using System.Numerics;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Steps;

/// <summary>
/// GL-free geometry of the steps popup in canvas units. It lies over the inventory list, so the crafting list and the [?]
/// that opened it stay in reach: a title, then one box per step, as tall as they need up to the panel's height, where they
/// scroll. The draw and the clicks read this one definition.
/// </summary>
public readonly record struct RecipeStepsLayout(Vector2 Screen, int Rows)
{
    public const float RowPitch = 62f;
    public const float IconSize = 44f;
    public const float PartIcon = 34f;
    private const float RowHeight = RowPitch - 6f;
    private const float TitleHeight = 40f;
    private const float PartPitch = 48f;
    private const float FlipWidth = 88f;
    private const float FlipHeight = 28f;
    private const float TickWidth = 30f;
    private const float ScrollBand = 14f;

    /// <summary>The whole height of the steps, scrolled or not.</summary>
    public float Height => Rows * RowPitch;

    /// <summary>The popup.</summary>
    public UiRect Panel
    {
        get
        {
            var most = InventoryPanelLayout.PanelHeight(Screen);
            var outer = UiRect.FromTopLeft(new Vector2(InventoryPanelLayout.PanelLeft, InventoryPanelLayout.PanelTop),
                new Vector2(InventoryPanelLayout.PanelWidth(Screen), most));
            var around = most - PanelFrameLayout.Standard(outer).Content.Size.Y;
            return UiRect.FromTopLeft(new Vector2(outer.Left, outer.Top),
                new Vector2(outer.Size.X, MathF.Min(most, around + TitleHeight + Height)));
        }
    }

    private UiRect Content => PanelFrameLayout.Standard(Panel).Content;

    public UiRect Title => UiRect.FromTopLeft(new Vector2(Content.Left, Content.Top), new Vector2(Content.Size.X, TitleHeight));

    /// <summary>The visible stretch of the steps.</summary>
    public UiRect List => UiRect.FromTopLeft(new Vector2(Content.Left, Title.Bottom),
        new Vector2(Content.Size.X - (ScrollList.Overflows(Height, ListHeight) ? ScrollBand : 0f), ListHeight));

    private float ListHeight => MathF.Max(0f, Content.Bottom - Title.Bottom);

    /// <summary>The scrollbar's track, in the band right of the steps.</summary>
    public UiRect Track => UiRect.FromTopLeft(new Vector2(Content.Right - UiConfig.ScrollbarWidth, List.Top),
        new Vector2(UiConfig.ScrollbarWidth, ListHeight));

    public float Clamp(float offset) => ScrollList.Clamp(offset, Height, ListHeight);

    /// <summary>Step <paramref name="row"/>'s box with the steps scrolled by <paramref name="offset"/>.</summary>
    public UiRect Row(int row, float offset) => UiRect.FromTopLeft(
        new Vector2(List.Left, List.Top + ScrollList.RowTop(row, Clamp(offset), RowPitch)), new Vector2(List.Size.X, RowHeight));

    /// <summary>The step under <paramref name="point"/>, or null.</summary>
    public int? RowAt(Vector2 point, float offset) => !List.Contains(point) ? null
        : ScrollList.RowAt(point.Y - List.Top, Clamp(offset), RowPitch, Rows, ListHeight);

    public static UiRect Icon(UiRect row) =>
        new(new Vector2(row.Left + UiTheme.Space.Sm + IconSize * 0.5f, row.Center.Y), new Vector2(IconSize));

    /// <summary>The tick of a step that is done, at the row's end.</summary>
    public static UiRect Tick(UiRect row) =>
        new(new Vector2(row.Right - UiTheme.Space.Sm - TickWidth * 0.5f, row.Center.Y), new Vector2(TickWidth, 24f));

    /// <summary>The button that turns the step to another way, left of the tick.</summary>
    public static UiRect Flip(UiRect row) =>
        new(new Vector2(Tick(row).Left - UiTheme.Space.Xs - FlipWidth * 0.5f, row.Center.Y), new Vector2(FlipWidth, FlipHeight));

    /// <summary>Part <paramref name="index"/> of <paramref name="step"/>, right-aligned before the button.</summary>
    public static UiRect Part(UiRect row, StepRow step, int index)
    {
        var right = PartsRight(row, step) - (step.Parts.Count - index - 0.5f) * PartPitch;
        return new UiRect(new Vector2(right, row.Center.Y), new Vector2(PartIcon));
    }

    /// <summary>The part of <paramref name="step"/> under <paramref name="point"/>, or -1.</summary>
    public static int PartAt(UiRect row, StepRow step, Vector2 point)
    {
        for (var i = 0; i < step.Parts.Count; i++)
            if (new UiRect(Part(row, step, i).Center, new Vector2(PartPitch, row.Size.Y)).Contains(point))
                return i;
        return -1;
    }

    /// <summary>The left edge and the width of the step's two lines of text.</summary>
    public static (float Left, float Width) Text(UiRect row, StepRow step)
    {
        var left = Icon(row).Right + UiTheme.Space.Md;
        return (left, PartsRight(row, step) - step.Parts.Count * PartPitch - UiTheme.Space.Sm - left);
    }

    private static float PartsRight(UiRect row, StepRow step) =>
        (step.Ways.Count > 1 ? Flip(row).Left : Tick(row).Left) - UiTheme.Space.Xs;
}
