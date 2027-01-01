using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Map;

/// <summary>
/// Where the maps put everything, shared by their renderers and the [M] screen's input. Both maps are north-up: world
/// x runs right and world z runs down (north at the top), so a world point lands at the view's center plus its offset
/// from the view's world center times the zoom (canvas units per block). Also the minimap's box in the top-right
/// corner, the rim a far pin is held to, and the map screen's buttons. GL-free.
/// </summary>
internal static class MapLayout
{
    private const float Margin = 24f;
    private const float ButtonHeight = 40f;
    private const float ButtonGap = 12f;
    private static readonly Vector2 CenterButtonSize = new(130f, ButtonHeight);
    private static readonly Vector2 ShapeButtonSize = new(300f, ButtonHeight);
    private static readonly Vector2 WaypointsButtonSize = new(220f, ButtonHeight);

    /// <summary>The canvas point world XZ <paramref name="world"/> is drawn at.</summary>
    public static Vector2 ToCanvas(Vector2 world, Vector2 center, float zoom, Vector2 viewCenter) =>
        viewCenter + (world - center) * zoom;

    /// <summary>The world XZ under canvas point <paramref name="point"/> of a full-canvas view.</summary>
    public static Vector2 ToWorld(Vector2 point, Vector2 center, float zoom, Vector2 canvas) =>
        center + (point - canvas * 0.5f) / zoom;

    /// <summary>The block column under canvas point <paramref name="point"/> of a full-canvas view.</summary>
    public static (int X, int Z) BlockAt(Vector2 point, Vector2 center, float zoom, Vector2 canvas)
    {
        var world = ToWorld(point, center, zoom, canvas);
        return ((int)MathF.Floor(world.X), (int)MathF.Floor(world.Y));
    }

    /// <summary>The view center that moves the map by a pointer's travel from <paramref name="center"/> (the map
    /// follows the pointer).</summary>
    public static Vector2 PannedBy(Vector2 center, Vector2 travel, float zoom) => center - travel / zoom;

    /// <summary>The minimap's box under the top-right corner of the canvas.</summary>
    public static UiRect Minimap(Vector2 canvas)
    {
        const float size = MapConfig.MinimapSize;
        return new UiRect(new Vector2(canvas.X - MapConfig.MinimapMargin - size * 0.5f,
            MapConfig.MinimapMargin + size * 0.5f), new Vector2(size));
    }

    /// <summary>The radius of a layer's growing circle on the minimap's map (<paramref name="inner"/>) at
    /// <paramref name="share"/> of its way: from nothing to past the round map's rim or the square one's corners, by its
    /// own bright rim's width, so the end shows no trace of it.</summary>
    public static float RevealRadius(UiRect inner, bool round, float share) =>
        share * ((round ? inner.Size.X * 0.5f : inner.Size.Length() * 0.5f) + MapConfig.RevealRim);

    /// <summary>
    /// <paramref name="point"/> held inside the minimap's <paramref name="box"/> shrunk by <paramref name="inset"/>: a
    /// round map pulls it back along its ray from the center to the circle, a square one clamps each axis. Returns
    /// whether it had to move (the pin lies beyond the map's edge).
    /// </summary>
    public static bool ClampToRim(ref Vector2 point, UiRect box, bool round, float inset)
    {
        var half = box.Size.X * 0.5f - inset;
        var offset = point - box.Center;
        if (round)
        {
            var length = offset.Length();
            if (length <= half) return false;
            point = box.Center + offset * (half / length);
            return true;
        }
        var clamped = Vector2.Clamp(offset, new Vector2(-half), new Vector2(half));
        if (clamped == offset) return false;
        point = box.Center + clamped;
        return true;
    }

    /// <summary>The rim an off-screen pin is held to on the map screen of <paramref name="canvas"/>: clear of the title and
    /// button row at the top and the hint line at the bottom.</summary>
    public static UiRect ScreenRim(Vector2 canvas)
    {
        const float top = Margin + ButtonHeight + MapConfig.RimInset;
        const float bottom = Margin * 2f + MapConfig.RimInset;
        return UiRect.FromTopLeft(new Vector2(MapConfig.RimInset, top),
            new Vector2(canvas.X - MapConfig.RimInset * 2f, canvas.Y - top - bottom));
    }

    /// <summary>
    /// Where the map screen draws a pin that lies at <paramref name="point"/>: there while the canvas shows it, else pulled
    /// back along its line from the canvas center to <see cref="ScreenRim"/>, so it stands the way the place lies.
    /// </summary>
    public static Vector2 HeldOnScreen(Vector2 point, Vector2 canvas)
    {
        if (new UiRect(canvas * 0.5f, canvas).Contains(point)) return point;
        var rim = ScreenRim(canvas);
        var center = canvas * 0.5f;
        var way = point - center;
        var share = MathF.Min(ShareToEdge(way.X, rim.Left - center.X, rim.Right - center.X),
            ShareToEdge(way.Y, rim.Top - center.Y, rim.Bottom - center.Y));
        return center + way * share;
    }

    // The share of a travel along one axis that reaches the edge it heads for
    private static float ShareToEdge(float travel, float low, float high) =>
        travel == 0f ? float.PositiveInfinity : (travel < 0f ? low : high) / travel;

    /// <summary>The center x of a text <paramref name="width"/> wide wanted at <paramref name="x"/>, slid sideways to stay
    /// inside <paramref name="box"/>.</summary>
    public static float SlidInside(float x, float width, UiRect box)
    {
        var half = MathF.Max(0f, (box.Size.X - width) * 0.5f);
        return Math.Clamp(x, box.Center.X - half, box.Center.X + half);
    }

    /// <summary>What a pin under the pointer says: its <paramref name="name"/>, when it has one, and how many blocks
    /// <paramref name="place"/> lies from the player at <paramref name="self"/>, over the ground.</summary>
    public static string HoverText(string? name, Vector2 self, Vector2 place)
    {
        var blocks = (int)MathF.Round(Vector2.Distance(self, place));
        var distance = blocks == 1 ? "1 block" : $"{blocks} blocks";
        return name == null ? distance : $"{name}, {distance}";
    }

    /// <summary>The middle of a pin's name of <paramref name="text"/> size: under the pin at <paramref name="pin"/>, slid
    /// sideways to stay inside <paramref name="box"/>, and over the pin instead where the box ends too soon below it.</summary>
    public static Vector2 PinName(Vector2 pin, float pinSize, Vector2 text, UiRect box)
    {
        var x = SlidInside(pin.X, text.X, box);
        var away = (pinSize + text.Y) * 0.5f + MapConfig.PinNameGap;
        var fits = pin.Y + away + text.Y * 0.5f <= box.Center.Y + box.Size.Y * 0.5f;
        return new Vector2(x, fits ? pin.Y + away : pin.Y - away);
    }

    /// <summary>The CENTER button, top-right of the map screen.</summary>
    public static UiRect CenterButton(Vector2 canvas) =>
        new(new Vector2(canvas.X - Margin - CenterButtonSize.X * 0.5f, Margin + ButtonHeight * 0.5f), CenterButtonSize);

    /// <summary>The minimap shape toggle, left of CENTER.</summary>
    public static UiRect ShapeButton(Vector2 canvas)
    {
        var center = CenterButton(canvas);
        return new UiRect(new Vector2(center.Left - ButtonGap - ShapeButtonSize.X * 0.5f, center.Center.Y),
            ShapeButtonSize);
    }

    /// <summary>The WAYPOINTS button, left of the shape toggle: it opens the waypoint list.</summary>
    public static UiRect WaypointsButton(Vector2 canvas)
    {
        var shape = ShapeButton(canvas);
        return new UiRect(new Vector2(shape.Left - ButtonGap - WaypointsButtonSize.X * 0.5f, shape.Center.Y),
            WaypointsButtonSize);
    }

    /// <summary>The title line's left edge and center height, top-left of the canvas.</summary>
    public static Vector2 Header => new(Margin, Margin + ButtonHeight * 0.5f);

    /// <summary>The controls hint line's left edge and center height, bottom-left of the canvas.</summary>
    public static Vector2 Hint(Vector2 canvas) => new(Margin, canvas.Y - Margin - 8f);

    /// <summary>The pointer readout's right edge and center height, bottom-right of the canvas.</summary>
    public static Vector2 Readout(Vector2 canvas) => new(canvas.X - Margin, canvas.Y - Margin - 8f);

    /// <summary>Whether a press at <paramref name="point"/> lands on a button rather than the map.</summary>
    public static bool OnButton(Vector2 point, Vector2 canvas) =>
        CenterButton(canvas).Contains(point) || ShapeButton(canvas).Contains(point) || WaypointsButton(canvas).Contains(point);
}
