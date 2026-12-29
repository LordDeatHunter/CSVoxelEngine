using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Steps;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.App;

/// <summary>
/// The input of the steps popup (<see cref="RecipeStepsView"/>), which a [?] on a crafting row opens: its flip buttons, its
/// wheel and its tooltips. A click beside it closes it and does nothing else, except on a [?], which is the crafting list's
/// (<see cref="CraftingPanelInput"/>). Built by <see cref="InventoryPanelInput"/>; main thread only.
/// </summary>
internal sealed class RecipeStepsInput(RenderManager renderManager, InventoryView inventoryView)
{
    private const float WheelStep = 2f * RecipeStepsLayout.RowPitch;

    private static readonly Dictionary<int, Rgba> NoColors = new();

    private RecipeStepsView View => inventoryView.Steps;

    private RecipeStepsLayout Layout => new(renderManager.Ui.ScreenSize, View.Plan?.Rows.Count ?? 0);

    private Vector2 Canvas(Vector2 window) => renderManager.Ui.ToCanvas(window);

    /// <summary>Whether the open popup lies under a window-pixel point.</summary>
    internal bool Covers(Vector2 window) => View.IsOpen && Layout.Panel.Contains(Canvas(window));

    // The step under a point and its box
    private (int Index, StepRow Step, UiRect Box)? StepAt(Vector2 point) =>
        View.Plan is { } plan && Layout.RowAt(point, View.Scroll.Shown) is { } row
            ? (row, plan.Rows[row], Layout.Row(row, View.Scroll.Shown))
            : null;

    private int? FlipAt(Vector2 point) =>
        StepAt(point) is { Step.Ways.Count: > 1 } at && RecipeStepsLayout.Flip(at.Box).Contains(point) ? at.Index : null;

    /// <summary>Whether a click at the point would press one of its buttons.</summary>
    internal bool OverButton(Vector2 window) => FlipAt(Canvas(window)) != null;

    /// <summary>A left click on the popup: a flip button turns its step to the next way.</summary>
    internal void HandleClick(Vector2 window)
    {
        if (FlipAt(Canvas(window)) is { } row) View.Flip(row);
    }

    /// <summary>The wheel over the popup scrolls it. False when it is not under the pointer.</summary>
    internal bool HandleScroll(Vector2 window, float wheelY)
    {
        if (!Covers(window)) return false;
        View.Scroll.EaseTo(Layout.Clamp(View.Scroll.Target - wheelY * WheelStep));
        return true;
    }

    /// <summary>What the popup says about the point: a part's or a step's item, or what the button is for.</summary>
    internal HoverTooltip? TooltipAt(Vector2 window, Inventory inventory)
    {
        var point = Canvas(window);
        if (StepAt(point) is not { } at) return null;
        var beside = new TooltipBeside(at.Box, Layout.Panel, SidePanelLayout.Panel(renderManager.Ui.ScreenSize));
        if (FlipAt(point) != null)
            return new HoverTooltip(window, ["Show another way"], NoColors, Rarity.Common) { Beside = beside };
        var part = RecipeStepsLayout.PartAt(at.Box, at.Step, point);
        var node = part >= 0 ? at.Step.Parts[part].Node
            : RecipeStepsLayout.Icon(at.Box).Contains(point) && at.Step.IconId != 0 ? at.Step.IconId
            : at.Step.Node;
        var tip = StepWay.IsMolten(node)
            ? new HoverTooltip(window, [StepWay.NameOf(node)], NoColors, Rarity.Common)
            : ItemTooltip.Hover(window, (ushort)node, null, inventory.Equipment);
        return tip with { Beside = beside };
    }
}
