using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Circle;

/// <summary>
/// Where everything on the circle screen is, GL-free: the table art (<c>arcana/circle/table.png</c>) is drawn at a whole
/// number of canvas units per texel, centered, and every rect is given in its texels, so the screen keeps its
/// proportions at every window size and UI scale. The orb pack is on the left (the base aspects, then the fused ones),
/// the circle in the middle (the heart and four ring places at the quarters, from the top round to the right), the
/// staff's spell slots under it and the note page with BIND and CLEAR on the right.
/// </summary>
internal static class CircleScreenLayout
{
    public const int ArtWidth = 608;
    public const int ArtHeight = 344;

    public const int PackColumns = 4;

    /// <summary>The side of an orb as drawn, in texels: an orb item's own sprite size.</summary>
    public const float Orb = 32f;

    private const float TabHeight = 18f;
    private const float Margin = 8f;
    private const float PackLeft = 14f;
    private const float PackTop = 34f;
    private const float PackCell = 36f;
    private const float FusedGap = 14f;
    private const float CircleX = 304f;
    private const float CircleY = 128f;
    private const float RingRadiusTexels = 78f;
    private const float HeartSize = 48f;
    private const float PlaceSize = 44f;
    private const float SlotTop = 256f;
    private const float SlotHeight = 60f;
    private const float SlotGap = 8f;
    private const float MinSlotGap = 2f;
    // The clear width of the slot rail's shelf
    private const float SlotRow = 256f;
    private const float NoteLeft = 440f;
    private const float NoteTop = 8f;
    private const float NoteWidth = 160f;
    private const float NotePadding = 12f;
    private const float ButtonTop = 302f;
    private const float ButtonHeight = 24f;

    // The slot plaques' widths (slot.png, slot_medium.png, slot_narrow.png), widest first
    private static readonly float[] SlotWidths = [58f, 40f, 30f];

    /// <summary>Canvas units per art texel: the largest whole number at which the table and its tab fit.</summary>
    public static float Scale(Vector2 canvas) => Math.Clamp(MathF.Floor(MathF.Min(
        canvas.X / (ArtWidth + 2f * Margin), canvas.Y / (ArtHeight + TabHeight + 2f * Margin))), 1f, 8f);

    /// <summary>The table, centered under its tab.</summary>
    public static UiRect Table(Vector2 canvas)
    {
        var scale = Scale(canvas);
        return new UiRect(canvas * 0.5f + new Vector2(0f, TabHeight * 0.5f * scale), new Vector2(ArtWidth, ArtHeight) * scale);
    }

    /// <summary>The rect of the art's texels <paramref name="x"/>, <paramref name="y"/> (top left) and size.</summary>
    public static UiRect Texels(Vector2 canvas, float x, float y, float width, float height)
    {
        var scale = Scale(canvas);
        var table = Table(canvas);
        return UiRect.FromTopLeft(new Vector2(table.Left + x * scale, table.Top + y * scale), new Vector2(width, height) * scale);
    }

    /// <summary>The canvas point of an art texel.</summary>
    public static Vector2 Point(Vector2 canvas, float x, float y)
    {
        var table = Table(canvas);
        return new Vector2(table.Left, table.Top) + new Vector2(x, y) * Scale(canvas);
    }

    /// <summary>The cell of the pack's aspect <paramref name="index"/>: the base aspects in rows, then the fused ones
    /// under a gap.</summary>
    public static UiRect PackCellAt(Vector2 canvas, int index, int baseCount)
    {
        var fused = index >= baseCount;
        var local = fused ? index - baseCount : index;
        var top = fused ? FusedTop(baseCount) : PackTop;
        return Texels(canvas, PackLeft + local % PackColumns * PackCell, top + local / PackColumns * PackCell, PackCell, PackCell);
    }

    /// <summary>The texel row the fused aspects start at.</summary>
    public static float FusedTop(int baseCount) =>
        PackTop + (baseCount + PackColumns - 1) / PackColumns * PackCell + FusedGap;

    /// <summary>The middle of the circle.</summary>
    public static Vector2 CircleCenter(Vector2 canvas) => Point(canvas, CircleX, CircleY);

    /// <summary>The radius of the ring the places sit on, in canvas units.</summary>
    public static float RingRadius(Vector2 canvas) => RingRadiusTexels * Scale(canvas);

    /// <summary>The unit direction from the heart to ring place <paramref name="place"/>, or to any angle between two
    /// places for a fractional one (0 is up, 1 right).</summary>
    public static Vector2 PlaceDirection(float place)
    {
        var angle = place * MathF.Tau / ArcanaConfig.RingPlaces;
        return new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
    }

    public static UiRect Heart(Vector2 canvas) =>
        new(CircleCenter(canvas), new Vector2(HeartSize * Scale(canvas)));

    public static UiRect Place(Vector2 canvas, int place) =>
        new(CircleCenter(canvas) + PlaceDirection(place) * RingRadius(canvas), new Vector2(PlaceSize * Scale(canvas)));

    /// <summary>The rect of a circle place (<see cref="CirclePlaces"/>: the heart or a ring place).</summary>
    public static UiRect PlaceRect(Vector2 canvas, int place) =>
        place == CirclePlaces.Heart ? Heart(canvas) : Place(canvas, place);

    /// <summary>Which plaque (0 the widest) a staff of <paramref name="slots"/> slots stands on the rail with: the widest
    /// whose whole row fits it. The narrowest holds <see cref="SpellConfig.StaffMaxSlots"/>.</summary>
    public static int SlotPlaque(int slots)
    {
        for (var i = 0; i < SlotWidths.Length - 1; i++)
            if (slots * SlotWidths[i] + (slots - 1) * MinSlotGap <= SlotRow) return i;
        return SlotWidths.Length - 1;
    }

    /// <summary>The slot rail's shelf, which every slot plaque stands within.</summary>
    public static UiRect SlotShelf(Vector2 canvas) => Texels(canvas, CircleX - SlotRow * 0.5f, SlotTop, SlotRow, SlotHeight);

    /// <summary>Staff slot <paramref name="slot"/> of <paramref name="slots"/>, the row centered under the circle: the more
    /// slots, the narrower the plaques and the gaps, so every staff's row fits the rail.</summary>
    public static UiRect Slot(Vector2 canvas, int slot, int slots)
    {
        var width = SlotWidths[SlotPlaque(slots)];
        var gap = slots > 1 ? MathF.Min(SlotGap, MathF.Floor((SlotRow - slots * width) / (slots - 1))) : 0f;
        var left = CircleX - MathF.Ceiling((slots * width + (slots - 1) * gap) * 0.5f);
        return Texels(canvas, left + slot * (width + gap), SlotTop, width, SlotHeight);
    }

    /// <summary>The line under the slots that says what the chosen one holds.</summary>
    public static UiRect SlotLabel(Vector2 canvas) => Texels(canvas, 172f, SlotTop + SlotHeight + 2f, 264f, 22f);

    /// <summary>The note page's writing area.</summary>
    public static UiRect Note(Vector2 canvas) => Texels(canvas, NoteLeft + NotePadding, NoteTop + NotePadding,
        NoteWidth - 2f * NotePadding, ButtonTop - NoteTop - NotePadding - 6f);

    public static UiRect Bind(Vector2 canvas) => Texels(canvas, NoteLeft + NotePadding, ButtonTop, 74f, ButtonHeight);

    public static UiRect Clear(Vector2 canvas) =>
        Texels(canvas, NoteLeft + NoteWidth - NotePadding - 56f, ButtonTop, 56f, ButtonHeight);

    /// <summary>The CLOSE tab on the table's top edge.</summary>
    public static UiRect Close(Vector2 canvas) => Texels(canvas, ArtWidth - 16f - 64f, -TabHeight + 3f, 64f, TabHeight);

    /// <summary>The header line over the pack.</summary>
    public static Vector2 PackHeader(Vector2 canvas) => Point(canvas, PackLeft + 2f, 12f);

    /// <summary>What <paramref name="point"/> is over, for a pack of <paramref name="aspects"/> aspects
    /// (<paramref name="baseCount"/> of them base) and a staff of <paramref name="slots"/> slots.</summary>
    public static CircleScreenHit HitAt(Vector2 point, Vector2 canvas, int aspects, int baseCount, int slots)
    {
        if (Close(canvas).Contains(point)) return new CircleScreenHit(CircleScreenHitKind.Close);
        if (!Table(canvas).Contains(point)) return default;
        if (Heart(canvas).Contains(point)) return new CircleScreenHit(CircleScreenHitKind.Heart);
        for (var place = 0; place < ArcanaConfig.RingPlaces; place++)
            if (Place(canvas, place).Contains(point)) return new CircleScreenHit(CircleScreenHitKind.Place, place);
        for (var i = 0; i < aspects; i++)
            if (PackCellAt(canvas, i, baseCount).Contains(point)) return new CircleScreenHit(CircleScreenHitKind.Orb, i);
        for (var slot = 0; slot < slots; slot++)
            if (Slot(canvas, slot, slots).Contains(point)) return new CircleScreenHit(CircleScreenHitKind.Slot, slot);
        if (Bind(canvas).Contains(point)) return new CircleScreenHit(CircleScreenHitKind.Bind);
        if (Clear(canvas).Contains(point)) return new CircleScreenHit(CircleScreenHitKind.Clear);
        return new CircleScreenHit(CircleScreenHitKind.Table);
    }
}
