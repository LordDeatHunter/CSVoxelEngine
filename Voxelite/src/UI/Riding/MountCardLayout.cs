using System;
using System.Numerics;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Riding;

/// <summary>
/// GL-free geometry of the mount's card on the HUD (<c>MountCardRenderer</c>), in canvas units: a card a little taller
/// than the hotbar's slots (its frame's rim takes the difference), in the hotbar's own band just left of the offhand slot, so it moves nothing the player's own vitals, the
/// effect icons, the climate gauge, the item name, the toasts or the chat (all above the hotbar) use. Inside it the
/// mount's icon sits at the left, its name on top and its health and stamina bars under the name.
/// </summary>
public static class MountCardLayout
{
    /// <summary>The card's widest width.</summary>
    public const float Width = 300f;

    /// <summary>The space between the card and the offhand slot.</summary>
    public const float Gap = 24f;

    /// <summary>The space kept clear of the screen's left edge.</summary>
    public const float EdgeMargin = 16f;

    /// <summary>The inner padding of the card: clear of its frame's rim.</summary>
    public const float Padding = 10f;

    /// <summary>The card's height.</summary>
    public const float Height = HotbarLayout.SlotSize + 8f;

    /// <summary>The health bar's height.</summary>
    public const float HealthBarHeight = 10f;

    /// <summary>The stamina bar's height (the player's own stamina bar is as thin).</summary>
    public const float StaminaBarHeight = 8f;

    /// <summary>The gap between the two bars.</summary>
    public const float BarGap = 3f;

    /// <summary>The whole card on a canvas of <paramref name="screen"/>: right-aligned to the offhand slot, never past
    /// the left margin, vertically the hotbar's band.</summary>
    public static UiRect Card(Vector2 screen)
    {
        var offhand = HotbarLayout.SlotCenter(Inventory.OffhandIndex, screen);
        var right = offhand.X - HotbarLayout.SlotSize * 0.5f - Gap;
        var width = Math.Clamp(right - EdgeMargin, 0f, Width);
        return new UiRect(new Vector2(right - width * 0.5f, HotbarLayout.CenterY(screen)),
            new Vector2(width, Height));
    }

    /// <summary>The mount's icon square, at the card's left.</summary>
    public static UiRect Icon(UiRect card)
    {
        var size = card.Size.Y - Padding * 2f;
        return new UiRect(new Vector2(card.Center.X - card.Size.X * 0.5f + Padding + size * 0.5f, card.Center.Y),
            new Vector2(size));
    }

    /// <summary>The left edge and width of the name and the bars, right of the icon.</summary>
    public static (float Left, float Width) Column(UiRect card)
    {
        var icon = Icon(card);
        var left = icon.Center.X + icon.Size.X * 0.5f + Padding;
        return (left, MathF.Max(0f, card.Center.X + card.Size.X * 0.5f - Padding - left));
    }

    /// <summary>The vertical centers of the health and the stamina bar: both in the card's lower half, the stamina
    /// bar along its bottom.</summary>
    public static (float Health, float Stamina) BarCenters(UiRect card)
    {
        var bottom = card.Center.Y + card.Size.Y * 0.5f - Padding;
        var stamina = bottom - StaminaBarHeight * 0.5f;
        return (stamina - StaminaBarHeight * 0.5f - BarGap - HealthBarHeight * 0.5f, stamina);
    }

    /// <summary>The vertical center of the name line, over the bars.</summary>
    public static float NameCenterY(UiRect card)
    {
        var top = card.Center.Y - card.Size.Y * 0.5f + Padding;
        var barsTop = BarCenters(card).Health - HealthBarHeight * 0.5f;
        return (top + barsTop) * 0.5f;
    }
}
