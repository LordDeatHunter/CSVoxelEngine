using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.StationTools;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Stations;

/// <summary>
/// A crafting station's window of tools (<see cref="StationToolsView"/>, laid out by <see cref="StationToolsLayout"/>): the
/// station's name, a hint, one sunken slot per upgrade and CLOSE. A tool on the station shows its icon over its durability
/// bar and lights up under the pointer, with its item tooltip; an empty slot shows a faint icon of what goes there and says
/// so. Render thread only.
/// </summary>
internal sealed class StationToolsRenderer(UIRenderer ui)
{
    private const float IconSize = 56f;
    private static readonly Rgba GhostTint = Rgba.Gray(1f, 0.18f);

    internal void Draw(StationToolsView view, float timeSeconds)
    {
        var canvas = ui.ScreenSize;
        var count = view.Slots.Count;
        var hovered = view.Hover is { } pointer ? StationToolsLayout.SlotAt(pointer, count, canvas) : -1;
        ui.DrawPanelFrame(StationToolsLayout.Panel(count, canvas));
        var title = StationToolsLayout.Title(count, canvas);
        ui.DrawTextCenteredY(view.Title, title.Left, title.Center.Y, ui.HeadScale, AccentAmber);
        var full = hovered >= 0 && view.Slots[hovered] is { Tool: not null, Fits: false };
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw(full ? "No room for it in your inventory" : "Click a tool to take it back",
                StationToolsLayout.Hint(count, canvas), ui.CountScale, full ? DangerRed : TextDim, middle: true);

        ui.EnsureDepthCleared();
        for (var index = 0; index < count; index++)
            DrawSlot(view.Slots[index], index, count, canvas, index == hovered, timeSeconds);
        ui.Bevel.Button(StationToolsLayout.CloseButton(count, canvas), "CLOSE", true, SlotBorderColor);

        if (hovered >= 0) DrawTooltip(view.Slots[hovered], view.Title, view.Hover!.Value, timeSeconds);
    }

    private void DrawSlot(StationToolSlot slot, int index, int count, Vector2 canvas, bool hovered, float timeSeconds)
    {
        var rect = StationToolsLayout.Slot(index, count, canvas);
        ui.Bevel.Draw(rect, hovered && slot.Tool != null
            ? Bevels.Inset with { FillTop = HoverBackground, FillBottom = HoverBackground }
            : Bevels.Inset);
        if (slot.Tool is not { } tool)
        {
            ui.DrawIdIcon(rect.Center, IconSize, slot.ItemId, 0f, timeSeconds, GhostTint);
            return;
        }
        ui.DrawIdIcon(rect.Center, IconSize, tool.DefinitionId, 0f, timeSeconds);
        if (tool.UsesDurability)
            ui.DrawDurabilityBar(new Vector2(rect.Center.X, rect.Bottom - UIRenderer.DurabilityPadBottom - UIRenderer.DurabilityHeight * 0.5f),
                rect.Size.X * UIRenderer.DurabilityFill, tool.DurabilityFraction);
    }

    // The tool's own tooltip, or what an empty slot is for
    private void DrawTooltip(StationToolSlot slot, string station, Vector2 anchor, float timeSeconds)
    {
        if (slot.Tool is { } tool)
        {
            var lines = ItemTooltip.Lines(tool.DefinitionId, tool, null, out var colors);
            ui.Hud.DrawTooltip(anchor, lines, colors, Rarities.Of(tool.DefinitionId, tool), timeSeconds);
            return;
        }
        ui.Hud.DrawTooltip(anchor, [$"Empty: takes {slot.Label}", $"Right-click the {station} with it to set it"],
            new Dictionary<int, Rgba>(), Rarity.Common, timeSeconds);
    }
}
