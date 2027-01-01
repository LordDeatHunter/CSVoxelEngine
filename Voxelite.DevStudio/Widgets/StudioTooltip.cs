using System.Collections.Generic;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.DevStudio.Widgets;

/// <summary>
/// The studio's one hover tooltip: whatever draws an icon offers it, the icon under the pointer wins, and
/// <see cref="Draw"/> puts it over the finished frame. An item or a block shows the game's own tooltip
/// (<see cref="ItemTooltip"/>, drawn by the HUD). Render thread only.
/// </summary>
internal sealed class StudioTooltip
{
    private static readonly IReadOnlyDictionary<int, Rgba> Plain = new Dictionary<int, Rgba>();

    private HoverTooltip? _hover;

    /// <summary>Offers the game's tooltip of the item or block <paramref name="id"/>, drawn in <paramref name="icon"/>.</summary>
    internal void Item(UIRenderer ui, UiRect icon, ushort id)
    {
        if (id != 0 && ui.Pointer is { } pointer && icon.Contains(pointer))
            _hover = ItemTooltip.Hover(pointer, id, null, null);
    }

    /// <summary>Offers just a name, for an icon that is no item (an entity's portrait).</summary>
    internal void Name(UIRenderer ui, UiRect icon, string name)
    {
        if (ui.Pointer is { } pointer && icon.Contains(pointer))
            _hover = new HoverTooltip(pointer, [name], Plain, Rarity.Common);
    }

    /// <summary>Drops what was offered this frame: something lies over the icons.</summary>
    internal void Clear() => _hover = null;

    /// <summary>Draws the offered tooltip, if any, and drops it.</summary>
    internal void Draw(UIRenderer ui, float time)
    {
        if (_hover is { } hover)
            ui.Hud.DrawTooltip(hover.Anchor, hover.Lines, hover.Colors, hover.Rarity, time, hover.BarFraction);
        _hover = null;
    }
}
