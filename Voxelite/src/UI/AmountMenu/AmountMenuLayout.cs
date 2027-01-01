using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.AmountMenu;

/// <summary>What a point on the amount popup lands on.</summary>
public enum AmountMenuHit : byte
{
    /// <summary>Outside the popup: a click there cancels it.</summary>
    Outside,

    /// <summary>Inside, on nothing that reacts.</summary>
    Inside,
    Slider,
    One,
    Half,
    All,
    Cancel,
    Confirm,
}

/// <summary>
/// GL-free geometry of the amount popup in canvas units, beside its <see cref="AmountMenuView.Anchor"/> and kept on the
/// canvas: the item's icon and name, the slider, the count field with the quick choices 1 / HALF / ALL, the CANCEL and
/// confirm buttons and a key hint. The draw (<c>AmountMenuRenderer</c>) and the clicks (<c>AmountMenuInput</c>) read this
/// one definition.
/// </summary>
public static class AmountMenuLayout
{
    public const float PanelWidth = 420f;
    public const float HeaderHeight = 36f;
    public const float SliderHeight = 26f;
    public const float RowHeight = 34f;
    public const float ButtonHeight = 38f;
    public const float HintHeight = 18f;
    public const float Gap = 8f;
    public const float FieldWidth = 88f;
    public const float IconSize = 30f;

    // How far from the anchor the popup's corner sits, so it never covers the row or the pointer that opened it
    private const float AnchorOffset = 14f;

    private const float ContentHeight = HeaderHeight + SliderHeight + RowHeight + ButtonHeight + HintHeight + 4f * Gap;

    /// <summary>The slider's knob.</summary>
    public static Vector2 KnobSize => new(14f, SliderHeight);

    /// <summary>The popup's outer size: the content plus the shared frame's border, accent bar and padding.</summary>
    public static Vector2 PanelSize
    {
        get
        {
            var probe = PanelFrameLayout.Standard(UiRect.FromTopLeft(Vector2.Zero, new Vector2(PanelWidth, 1000f))).Content;
            return new Vector2(PanelWidth, ContentHeight + (1000f - probe.Size.Y));
        }
    }

    /// <summary>The popup: right of and below the anchor, flipped to the other side where the canvas ends there, and
    /// kept inside the canvas.</summary>
    public static UiRect Panel(Vector2 anchor, Vector2 canvas)
    {
        var size = PanelSize;
        var x = anchor.X + AnchorOffset;
        if (x + size.X > canvas.X) x = anchor.X - AnchorOffset - size.X;
        var y = anchor.Y + AnchorOffset;
        if (y + size.Y > canvas.Y) y = anchor.Y - AnchorOffset - size.Y;
        x = Math.Clamp(x, 0f, MathF.Max(0f, canvas.X - size.X));
        y = Math.Clamp(y, 0f, MathF.Max(0f, canvas.Y - size.Y));
        return UiRect.FromTopLeft(new Vector2(x, y), size);
    }

    private static UiRect Content(Vector2 anchor, Vector2 canvas) => PanelFrameLayout.Standard(Panel(anchor, canvas)).Content;

    /// <summary>The header row: the icon, then the name.</summary>
    public static UiRect Header(Vector2 anchor, Vector2 canvas)
    {
        var content = Content(anchor, canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top), new Vector2(content.Size.X, HeaderHeight));
    }

    /// <summary>The item's icon at the header's left.</summary>
    public static UiRect Icon(Vector2 anchor, Vector2 canvas)
    {
        var header = Header(anchor, canvas);
        return new UiRect(new Vector2(header.Left + IconSize * 0.5f, header.Center.Y), new Vector2(IconSize));
    }

    /// <summary>The slider's track, inset by half a knob at each end so the knob stays on it at 0 and 1.</summary>
    public static UiRect SliderTrack(Vector2 anchor, Vector2 canvas)
    {
        var header = Header(anchor, canvas);
        var inset = KnobSize.X * 0.5f;
        return UiRect.FromTopLeft(new Vector2(header.Left + inset, header.Bottom + Gap),
            new Vector2(header.Size.X - inset * 2f, SliderHeight));
    }

    /// <summary>The slider's fraction under a canvas x, clamped to the track.</summary>
    public static float SliderFraction(float x, Vector2 anchor, Vector2 canvas)
    {
        var track = SliderTrack(anchor, canvas);
        return track.Size.X <= 0f ? 0f : Math.Clamp((x - track.Left) / track.Size.X, 0f, 1f);
    }

    // The count row: the field at the left, the three quick choices sharing the rest
    private static UiRect CountRow(Vector2 anchor, Vector2 canvas)
    {
        var track = SliderTrack(anchor, canvas);
        var header = Header(anchor, canvas);
        return UiRect.FromTopLeft(new Vector2(header.Left, track.Bottom + Gap), new Vector2(header.Size.X, RowHeight));
    }

    /// <summary>The count field.</summary>
    public static UiRect Field(Vector2 anchor, Vector2 canvas)
    {
        var row = CountRow(anchor, canvas);
        return UiRect.FromTopLeft(new Vector2(row.Left, row.Top), new Vector2(FieldWidth, RowHeight));
    }

    /// <summary>A quick-choice button: 0 is 1, 1 is HALF, 2 is ALL.</summary>
    public static UiRect QuickButton(int index, Vector2 anchor, Vector2 canvas)
    {
        var row = CountRow(anchor, canvas);
        var left = row.Left + FieldWidth + Gap;
        var width = (row.Right - left - 2f * Gap) / 3f;
        return UiRect.FromTopLeft(new Vector2(left + index * (width + Gap), row.Top), new Vector2(width, RowHeight));
    }

    /// <summary>CANCEL: the button row's left half.</summary>
    public static UiRect CancelButton(Vector2 anchor, Vector2 canvas)
    {
        var row = CountRow(anchor, canvas);
        return UiRect.FromTopLeft(new Vector2(row.Left, row.Bottom + Gap), new Vector2((row.Size.X - Gap) * 0.5f, ButtonHeight));
    }

    /// <summary>The confirm button (TAKE, DEPOSIT or THROW): the button row's right half.</summary>
    public static UiRect ConfirmButton(Vector2 anchor, Vector2 canvas)
    {
        var cancel = CancelButton(anchor, canvas);
        return UiRect.FromTopLeft(new Vector2(cancel.Right + Gap, cancel.Top), cancel.Size);
    }

    /// <summary>The key hint under the buttons.</summary>
    public static UiRect Hint(Vector2 anchor, Vector2 canvas)
    {
        var cancel = CancelButton(anchor, canvas);
        var header = Header(anchor, canvas);
        return UiRect.FromTopLeft(new Vector2(header.Left, cancel.Bottom + Gap), new Vector2(header.Size.X, HintHeight));
    }

    /// <summary>What <paramref name="point"/> lands on. The slider answers for its whole row, knob overhang included.</summary>
    public static AmountMenuHit HitAt(Vector2 point, Vector2 anchor, Vector2 canvas)
    {
        if (!Panel(anchor, canvas).Contains(point)) return AmountMenuHit.Outside;
        var track = SliderTrack(anchor, canvas);
        if (new UiRect(track.Center, track.Size + new Vector2(KnobSize.X, 0f)).Contains(point)) return AmountMenuHit.Slider;
        if (QuickButton(0, anchor, canvas).Contains(point)) return AmountMenuHit.One;
        if (QuickButton(1, anchor, canvas).Contains(point)) return AmountMenuHit.Half;
        if (QuickButton(2, anchor, canvas).Contains(point)) return AmountMenuHit.All;
        if (CancelButton(anchor, canvas).Contains(point)) return AmountMenuHit.Cancel;
        if (ConfirmButton(anchor, canvas).Contains(point)) return AmountMenuHit.Confirm;
        return AmountMenuHit.Inside;
    }
}
