using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// The pieces of one item slot, shared by the hotbar and the inventory's grid view so the two always look alike: the
/// sunken box, the durability bar along its bottom and the texts in the corners <see cref="SlotMarkers"/> gives them. The
/// callers draw every box first, then the icons, then the texts, so nothing covers a neighbor's. Render thread only.
/// </summary>
internal sealed class ItemSlotRenderer(UIRenderer ui)
{
    private const float Size = HotbarLayout.SlotSize;

    /// <summary>The size of a slot's icon, which leaves a margin inside the border.</summary>
    internal const float IconSize = Size * 0.72f;

    internal static readonly Rgba AmmoColor = new(120, 220, 255, 255);
    internal static readonly Rgba AmmoEmptyColor = new(235, 80, 70, 255);

    // A slot: sunken and see-through; the selected one lighter, rimmed in amber
    private static readonly BevelStyle Resting = Bevels.Inset with
    {
        FillTop = new Rgba(14, 13, 18, 150), FillBottom = new Rgba(24, 22, 28, 150),
    };
    private static readonly BevelStyle Selected = Bevels.Inset with
    {
        FillTop = new Rgba(70, 62, 50, 190), FillBottom = new Rgba(48, 42, 36, 190), Outline = AccentAmber,
        Light = new Rgba(30, 24, 18), Dark = new Rgba(246, 208, 118),
    };

    /// <summary>The slot's box, <paramref name="lit"/> of the way (0..1) from resting to the selected look.</summary>
    internal void Box(Vector2 center, float lit) =>
        ui.Bevel.Draw(new UiRect(center, new Vector2(Size)), BevelStyle.Lerp(Resting, Selected, lit));

    /// <summary>The durability bar along the slot's bottom.</summary>
    internal void Durability(Vector2 center, float fraction) =>
        ui.DrawDurabilityBar(center + new Vector2(0f, Size * 0.5f - UIRenderer.DurabilityPadBottom - UIRenderer.DurabilityHeight * 0.5f),
            Size * UIRenderer.DurabilityFill, fraction);

    /// <summary>The stack count, grown by <paramref name="pop"/> out of its corner.</summary>
    internal void Count(Vector2 center, string text, float pop = 1f) =>
        Text(center, SlotMarkers.Count, text, ui.CountScale * pop, Rgba.White);

    /// <summary>A bow's shots left: cyan while it has one, red at 0.</summary>
    internal void Ammo(Vector2 center, string text, int shots) =>
        Text(center, SlotMarkers.Ammo, text, ui.CountScale, shots > 0 ? AmmoColor : AmmoEmptyColor);

    /// <summary>A text in one corner of the slot, shrunk when it is wider than the slot.</summary>
    internal void Text(Vector2 center, SlotCorner corner, string text, float scale, Rgba color)
    {
        if (ui.Font == null) return;
        var size = ui.Font.MeasureSize(text, scale);
        var fit = SlotMarkers.MaxWidth(Size) / size.X;
        if (fit < 1f)
        {
            scale *= fit;
            size *= fit;
        }
        ui.DrawText(text, SlotMarkers.Origin(center, Size, corner, size), scale, color);
    }
}
