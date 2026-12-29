using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The inventory list's grid view: a hotbar slot per entry (<see cref="Widgets.ItemSlotRenderer"/>) with its icon and count
/// and nothing else but the marks its row would wear, small: the rarity chrome, a chip with the hotbar key or a W for a worn
/// piece, a bow's shots and an instance's durability. The name is the hover tooltip's. Drawn by
/// <see cref="InventoryPanelRenderer"/> inside the list's scissor. Render thread only.
/// </summary>
internal sealed class InventoryGridRenderer(UIRenderer ui)
{
    // The equipped chip's side, and how far a hovered cell goes toward the picked look
    private const float ChipSize = 17f;
    private const float HoverLit = 0.45f;

    // The hovered cell's light, cross-fading from one cell to the next
    private readonly SelectionFade _hover = new();

    /// <summary>One entry in view: where, what, how many (0 shows no count), which instance (else 0) and how strongly it
    /// shows the pick highlight.</summary>
    internal readonly record struct Cell(int Index, Vector2 Center, ushort Id, int Count, int Instance, EquippedMark Mark, float Pick);

    /// <summary>Draws the cells in view; <paramref name="hovered"/> is the index of the one under the pointer, or null.</summary>
    internal void Draw(IReadOnlyList<Cell> cells, int? hovered, Inventory inventory, float headingDegrees, float timeSeconds)
    {
        _hover.Step(hovered + 1 ?? 0, timeSeconds);
        foreach (var cell in cells)
        {
            ui.Slots.Box(cell.Center, float.Max(cell.Pick, HoverLit * _hover.Amount(cell.Index + 1, timeSeconds)));
            // The chrome's rim gives way to the picked cell's amber one
            var rarity = InventoryPanelRenderer.RowRarity(inventory, cell.Id, cell.Instance);
            ui.Chrome.DrawRow(cell.Center, new Vector2(HotbarLayout.SlotSize), RarityStyle.Of(rarity), timeSeconds, 0, 1f - cell.Pick);
        }

        foreach (var cell in cells)
        {
            ui.DrawIdIcon(cell.Center, Widgets.ItemSlotRenderer.IconSize, cell.Id, headingDegrees, timeSeconds,
                look: FluidLayer.FrameOf(inventory.GetToolStack(cell.Instance)));
            ui.OrbFills.Draw(cell.Center, Widgets.ItemSlotRenderer.IconSize, cell.Id, OrbFillIconRenderer.FillOf(inventory, cell.Instance));
        }

        foreach (var cell in cells)
            DrawMarks(cell, inventory);
    }

    private void DrawMarks(in Cell cell, Inventory inventory)
    {
        if (cell.Instance != 0 && inventory.ToolDurabilityFraction(cell.Instance) is { } durability)
            ui.Slots.Durability(cell.Center, durability);
        if (cell.Count > 0)
            ui.Slots.Count(cell.Center, cell.Count.ToString());
        if (InventoryPanelRenderer.AmmoOf(inventory, cell.Id) is { } shots)
            ui.Slots.Ammo(cell.Center, shots.ToString(), shots);
        if (!cell.Mark.IsEquipped) return;
        var chip = new Vector2(ChipSize);
        ui.Panel.DrawEquippedChip(UiRect.FromTopLeft(
            SlotMarkers.Origin(cell.Center, HotbarLayout.SlotSize, SlotMarkers.Equipped, chip), chip), cell.Mark.ShortLabel);
    }
}
