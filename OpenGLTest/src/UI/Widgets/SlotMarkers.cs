using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>Which corner of an item slot a text marker sits in.</summary>
public enum SlotCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>
/// The one place that says which corner of an item slot each text marker owns, so two markers never land on top of
/// each other: the two-handed mark bottom-left, the stack count bottom-right, a bow's ammo counter top-right, the inventory grid's equipped chip top-left. Adding a
/// marker means giving it a corner here. GL-free; <see cref="Origin"/> turns a corner into the text's top-left.
/// </summary>
public static class SlotMarkers
{
    public const SlotCorner TwoHanded = SlotCorner.BottomLeft;
    public const SlotCorner Count = SlotCorner.BottomRight;
    public const SlotCorner Ammo = SlotCorner.TopRight;
    public const SlotCorner Equipped = SlotCorner.TopLeft;

    /// <summary>The two-handed mark's size as a fraction of the count text, small enough to leave room
    /// beside the stack count on a 56-unit slot.</summary>
    public const float TwoHandedScale = 0.6f;

    /// <summary>The widest a text may run inside a slot of side <paramref name="slotSize"/>.</summary>
    public static float MaxWidth(float slotSize) => slotSize - 2f * PadX;

    private const float PadX = 5f;
    private const float PadTop = 5f;
    private const float PadBottom = 4f;

    /// <summary>The top-left of a text of <paramref name="textSize"/> placed in <paramref name="corner"/> of the slot
    /// of side <paramref name="slotSize"/> centered on <paramref name="slotCenter"/>.</summary>
    public static Vector2 Origin(Vector2 slotCenter, float slotSize, SlotCorner corner, Vector2 textSize)
    {
        var half = slotSize * 0.5f;
        var right = corner is SlotCorner.TopRight or SlotCorner.BottomRight;
        var bottom = corner is SlotCorner.BottomLeft or SlotCorner.BottomRight;
        return new Vector2(
            right ? slotCenter.X + half - PadX - textSize.X : slotCenter.X - half + PadX,
            bottom ? slotCenter.Y + half - PadBottom - textSize.Y : slotCenter.Y - half + PadTop);
    }
}
