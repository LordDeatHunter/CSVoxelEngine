using System;
using System.Diagnostics;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws the pixel-bevel boxes every page is framed with (<see cref="Bevel"/>, the look's GL-free twin): one quad of
/// the ui program with <c>uBevel</c> on, which it turns back off so no later rect, icon or text sees it. On top of the
/// plain <see cref="Draw"/> it composes the shared widgets: shadowed panels, buttons and chips that ease their hover
/// and sink while held, sunken fields and wells, and a list's scrollbar and edge fades. Built by
/// <see cref="UIRenderer"/>; render thread only.
/// </summary>
internal sealed class BevelRenderer
{
    private readonly UIRenderer _ui;
    private readonly HoverTweens _hover = new();
    private readonly int _locBevel;
    private readonly int _locBox;
    private readonly int _locShape;
    private readonly int _locFillTop;
    private readonly int _locFillBottom;
    private readonly int _locOutline;
    private readonly int _locLight;
    private readonly int _locDark;

    internal BevelRenderer(UIRenderer ui)
    {
        _ui = ui;
        var shader = ui.UiShader;
        _locBevel = shader.GetUniformLocation("uBevel");
        _locBox = shader.GetUniformLocation("uBevelBox");
        _locShape = shader.GetUniformLocation("uBevelShape");
        _locFillTop = shader.GetUniformLocation("uBevelFillTop");
        _locFillBottom = shader.GetUniformLocation("uBevelFillBottom");
        _locOutline = shader.GetUniformLocation("uBevelOutline");
        _locLight = shader.GetUniformLocation("uBevelLight");
        _locDark = shader.GetUniformLocation("uBevelDark");
    }

    // The clock the hover easing steps by: wall time, since the UI passes carry no frame time
    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>One box of <paramref name="style"/> filling <paramref name="rect"/>.</summary>
    internal void Draw(UiRect rect, in BevelStyle style)
    {
        if (rect.Size.X <= 0f || rect.Size.Y <= 0f) return;
        var inputs = Bevel.For(style, rect.Size);
        var shader = _ui.UiShader;
        shader.Use();
        shader.SetUniform(_locBevel, 1);
        shader.SetUniform(_locBox, inputs.Box);
        shader.SetUniform(_locShape, inputs.Shape);
        shader.SetUniform(_locFillTop, inputs.FillTop);
        shader.SetUniform(_locFillBottom, inputs.FillBottom);
        shader.SetUniform(_locOutline, inputs.Outline);
        shader.SetUniform(_locLight, inputs.Light);
        shader.SetUniform(_locDark, inputs.Dark);
        _ui.DrawMesh(_ui.UnitSquare, UIRenderer.RectTransform(rect.Center, rect.Size));
        // Every other ui draw (rects, icons, text, the chrome, the DevStudio) must see the plain path.
        shader.SetUniform(_locBevel, 0);
    }

    /// <summary>A raised box with its drop shadow under it.</summary>
    internal void Raised(UiRect rect, in BevelStyle style)
    {
        Draw(new UiRect(rect.Center + new Vector2(UiConfig.ShadowOffset), rect.Size), Bevels.Shadow with
        {
            Chamfer = style.Chamfer,
        });
        Draw(rect, style);
    }

    /// <summary>A page's panel: raised, translucent unless <paramref name="opaque"/>.</summary>
    internal void Panel(UiRect rect, bool opaque = false) => Raised(rect, opaque ? Bevels.PanelOpaque : Bevels.Panel);

    /// <summary>A raised section inside a panel.</summary>
    internal void Card(UiRect rect) => Draw(rect, Bevels.Card);

    /// <summary>An item's slot: one thin edge, a stronger one in its place while <paramref name="selected"/>. Goes on the bare
    /// background, never inside a frame of its own.</summary>
    internal void Slot(UiRect rect, bool selected) => Draw(rect, selected ? Bevels.SlotSelected : Bevels.Slot);

    /// <summary>A sunken well: a list's background.</summary>
    internal void Inset(UiRect rect) => Draw(rect, Bevels.Inset);

    /// <summary>A dialog over the screen: a dim over everything drawn so far, then an opaque raised panel.</summary>
    internal void Dialog(UiRect box)
    {
        var screen = _ui.ScreenSize;
        _ui.DrawRect(screen * 0.5f, screen, DialogDim);
        Panel(box, opaque: true);
    }

    /// <summary>
    /// A sunken tile (a rune, a study item, a recipe card, a row of a picker): lit while <paramref name="hovered"/>, and
    /// outlined in <paramref name="outline"/> when it is picked, met or ready.
    /// </summary>
    internal void Tile(UiRect rect, Rgba? outline = null, bool hovered = false)
    {
        var style = hovered ? Bevels.Inset with { FillTop = TileHover, FillBottom = TileHover } : Bevels.Inset;
        Draw(rect, outline is { } color ? style with { Outline = color } : style);
    }

    /// <summary>
    /// A toggle in <paramref name="accent"/>'s color: while <paramref name="on"/> its face fills with a dark shade of
    /// the accent and its rim takes the accent, otherwise it is a plain chip with the accent along its rim; either eases
    /// toward the hover look under the pointer. The label is painted while on, dim while off.
    /// </summary>
    internal void Toggle(UiRect rect, string label, bool on, Rgba accent)
    {
        var rest = on
            ? new BevelStyle(Rgba.Lerp(Ink, accent, 0.55f), Rgba.Lerp(Ink, accent, 0.35f), Ink, accent,
                Rgba.Lerp(Ink, accent, 0.2f), Chamfer: 1)
            : Bevels.Chip with { Light = Rgba.Lerp(Bevels.Chip.Light, accent, 0.5f) };
        var t = _hover.Step(rect, _ui.IsHovered(rect.Center, rect.Size), Now);
        Draw(rect, BevelStyle.Lerp(rest, on ? rest with { Light = Rgba.White } : Bevels.ButtonHover with { Chamfer = 1 }, t));
        Label(rect, label, on ? Paint : TextDim);
    }

    // The dim behind a dialog, a hovered tile's fill and the ink a toggle's accent is shaded toward
    private static readonly Rgba DialogDim = Rgba.Gray(0f, 0.6f);
    private static readonly Rgba TileHover = new(36, 33, 42, 235);
    private static readonly Rgba Ink = new(10, 8, 12);

    /// <summary>A text field's sunken box, ringed in red while its text is <paramref name="invalid"/>, else in amber while it
    /// has the keyboard.</summary>
    internal void Field(UiRect rect, bool focused, bool invalid = false) =>
        Draw(rect, invalid ? Bevels.InsetInvalid : focused ? Bevels.InsetFocused : Bevels.Inset);

    /// <summary>
    /// A labeled button: eased toward its hover look under the pointer, sunk while held, chalky and dim when
    /// disabled. An <paramref name="accent"/> other than the plain border color (amber for the picked one, green to
    /// confirm, red to delete) colors its top-left rim and tints its face. The label is the display font, shrunk to
    /// fit, in stencil paint that lights amber under the pointer like a lamp behind it; a dense tool panel letters its
    /// buttons in the narrower body <paramref name="font"/> instead, so a row of them reads in one face.
    /// </summary>
    internal void Button(UiRect rect, string label, bool enabled, Rgba accent, UiFont font = UiFont.Display)
    {
        var (style, pressed, lit) = ButtonStyle(rect, enabled, Bevels.Button, accent);
        var face = pressed ? new UiRect(rect.Center + new Vector2(0f, UiConfig.PressDepth * 0.5f), rect.Size) : rect;
        if (!pressed && enabled)
            Draw(new UiRect(rect.Center + new Vector2(0f, UiConfig.PressDepth), rect.Size), Bevels.Shadow with
            {
                Chamfer = style.Chamfer,
            });
        Draw(face, style);
        Label(face, label, enabled ? Rgba.Lerp(Paint, AccentAmber, lit) : TextDim, font);
    }

    /// <summary>
    /// A small inline button lettered by the caller (a catalog row's +1/+10/+100/X): a chip with
    /// <paramref name="accent"/> along its rim, eased toward the hover look and sunk while held. Returns the face the
    /// label goes on.
    /// </summary>
    internal UiRect InlineButton(UiRect rect, Rgba accent)
    {
        var (style, pressed, _) = ButtonStyle(rect, enabled: true, Bevels.Chip, accent);
        var face = pressed ? new UiRect(rect.Center + new Vector2(0f, UiConfig.PressDepth * 0.5f), rect.Size) : rect;
        Draw(face, style);
        return face;
    }

    /// <summary>The eased hover (0..1) of something drawn at <paramref name="rect"/> that is not a bevel, such as a list
    /// row, moved toward <paramref name="hot"/>.</summary>
    internal float HoverEase(UiRect rect, bool hot) => _hover.Step(rect, hot, Now);

    /// <summary>A filter or toggle chip: amber lamp glass with dark lettering while <paramref name="on"/>, eased like a
    /// button otherwise. Lettered in <paramref name="font"/>, like <see cref="Button"/>.</summary>
    internal void Chip(UiRect rect, string label, bool on, UiFont font = UiFont.Display)
    {
        var (style, _, lit) = ButtonStyle(rect, enabled: true, on ? Bevels.ChipOn : Bevels.Chip, SlotBorderColor);
        Draw(rect, style);
        Label(rect, label, on ? LampInk : Rgba.Lerp(Paint, AccentAmber, lit), font);
    }

    /// <summary>
    /// A list's scrollbar along <paramref name="track"/> and the fades over the list's edges where more lies past
    /// them; nothing when the content fits. <paramref name="list"/> is the list's visible box and
    /// <paramref name="background"/> the color behind it, which the fades blend toward.
    /// </summary>
    internal void Scroll(UiRect list, UiRect track, float content, float view, float offset, Rgba background)
    {
        if (!Scrollbar(track, content, view, offset)) return;
        var (above, below) = ScrollbarLayout.Overflow(content, view, offset);
        var fade = new Vector2(list.Size.X, UiConfig.ScrollFadeHeight);
        var clear = background with { A = 0 };
        if (above)
            Draw(UiRect.FromTopLeft(new Vector2(list.Left, list.Top), fade), BevelStyle.Gradient(background, clear));
        if (below)
            Draw(UiRect.FromTopLeft(new Vector2(list.Left, list.Bottom - fade.Y), fade),
                BevelStyle.Gradient(clear, background));
    }

    /// <summary>A scrollbar alone, for a list that scrolls by whole rows and so needs no edge fades: the sunken
    /// <paramref name="track"/> and its thumb. False (and nothing drawn) when the content fits.</summary>
    internal bool Scrollbar(UiRect track, float content, float view, float offset)
    {
        if (ScrollbarLayout.Thumb(track, content, view, offset) is not { } thumb) return false;
        Draw(track, Bevels.Inset with { Chamfer = 1 });
        Draw(thumb, Bevels.ScrollThumb);
        return true;
    }

    /// <summary>A slider: the sunken <paramref name="track"/>, its amber fill up to <paramref name="fraction"/> and a
    /// knob of <paramref name="knob"/> size there, lit while <paramref name="active"/> (dragged).</summary>
    internal void Slider(UiRect track, float fraction, Vector2 knob, bool active)
    {
        Draw(track, Bevels.Inset with { Chamfer = 0 });
        if (fraction > 0f)
        {
            var fill = UiRect.FromTopLeft(new Vector2(track.Left + 2f, track.Top + 2f),
                new Vector2((track.Size.X - 4f) * fraction, track.Size.Y - 4f));
            _ui.DrawRect(fill.Center, fill.Size, SliderFill);
        }
        Draw(new UiRect(new Vector2(track.Left + track.Size.X * fraction, track.Center.Y), knob),
            active ? Bevels.ButtonHover with { Chamfer = 1 } : Bevels.ScrollThumb);
    }

    private static readonly Rgba SliderFill = new(196, 150, 58);

    // The resting look eased toward the hover one (or the pressed one while held), an accent folded in, and how far
    // the label's lamp is lit (the hover's ease, full while held)
    private (BevelStyle Style, bool Pressed, float Lit) ButtonStyle(UiRect rect, bool enabled, in BevelStyle rest,
        Rgba accent)
    {
        if (!enabled) return (Bevels.ButtonDisabled with { Chamfer = rest.Chamfer }, false, 0f);
        var hot = _ui.IsHovered(rect.Center, rect.Size);
        var t = _hover.Step(rect, hot, Now);
        var resting = accent == SlotBorderColor || accent == default
            ? rest
            : rest with { Light = accent, FillTop = Rgba.Lerp(rest.FillTop, accent, 0.18f) };
        if (hot && _ui.PointerDown)
            return (Bevels.ButtonPressed with { Chamfer = rest.Chamfer }, true, 1f);
        return (BevelStyle.Lerp(resting, Bevels.ButtonHover with { Chamfer = rest.Chamfer }, t), false, t);
    }

    /// <summary>A page or dialog title: <paramref name="text"/> in the display font at the head size, centered on
    /// <paramref name="centerX"/> from <paramref name="top"/> together with its <see cref="HeaderIcons"/> icon
    /// (<paramref name="icon"/>, a content name; null for none), in stencil paint over a short scribed groove.</summary>
    internal void Heading(string text, float centerX, float top, string? icon = null)
    {
        using var _ = _ui.UseFont(UiFont.Display);
        var textWidth = _ui.TextWidth(text, _ui.HeadScale);
        var id = icon != null ? HeaderIcons.IdOf(icon) : (ushort)0;
        var iconRoom = id != 0 ? HeadingIcon + Space.Sm : 0f;
        var left = centerX - (textWidth + iconRoom) * 0.5f;
        if (id != 0)
            _ui.DrawIdIcon(new Vector2(left + HeadingIcon * 0.5f, top + TextSize.Head * 0.5f), HeadingIcon, id, 0f, 0f);
        _ui.DrawText(text, new Vector2(left + iconRoom, top), _ui.HeadScale, Paint);
        var width = textWidth + iconRoom + 2f * Space.Lg;
        var groove = top + TextSize.Head + Space.Md;
        _ui.DrawRect(new Vector2(centerX, groove), new Vector2(width, Bevel.PixelSize), Bevels.Panel.Dark);
        _ui.DrawRect(new Vector2(centerX, groove + Bevel.PixelSize), new Vector2(width, Bevel.PixelSize),
            Bevels.Panel.Light);
    }

    /// <summary>A page title left-aligned from <paramref name="topLeft"/>: its <see cref="HeaderIcons"/> icon (a content
    /// name), then <paramref name="text"/> in the display font at the head size, in stencil paint.</summary>
    internal void Title(string text, Vector2 topLeft, string icon)
    {
        using var _ = _ui.UseFont(UiFont.Display);
        var id = HeaderIcons.IdOf(icon);
        if (id != 0)
        {
            _ui.DrawIdIcon(topLeft + new Vector2(HeadingIcon * 0.5f, TextSize.Head * 0.5f), HeadingIcon, id, 0f, 0f);
            topLeft.X += HeadingIcon + Space.Sm;
        }
        _ui.DrawText(text, topLeft, _ui.HeadScale, Paint);
    }

    /// <summary>A section header left-aligned at <paramref name="left"/> on the line through <paramref name="centerY"/>:
    /// its <see cref="HeaderIcons"/> icon (a content name; null for none), then <paramref name="text"/> in stencil
    /// paint.</summary>
    internal void SectionHeader(string text, float left, float centerY, string? icon)
    {
        using var _ = _ui.UseFont(UiFont.Display);
        var id = icon != null ? HeaderIcons.IdOf(icon) : (ushort)0;
        if (id != 0)
        {
            _ui.DrawIdIcon(new Vector2(left + SectionIcon * 0.5f, centerY), SectionIcon, id, 0f, 0f);
            left += SectionIcon + Space.Sm;
        }
        _ui.DrawTextCenteredY(text, left, centerY, _ui.CountScale, Paint);
    }

    // The icon sizes beside a page title and beside a section header
    private const float HeadingIcon = 34f;
    private const float SectionIcon = 24f;

    // A one-line label centered in the box: the asked font shrunk to the inner width, the narrow body font when the
    // display one would cut it, and cut only when neither fits
    private void Label(UiRect rect, string label, Rgba color, UiFont font = UiFont.Display)
    {
        if (string.IsNullOrEmpty(label)) return;
        using var _ = _ui.UseFont(font);
        // A tiny chip (an arrow) keeps a fifth of its width per side rather than the full pad
        var width = rect.Size.X - 2f * MathF.Min(ButtonLabelPad, rect.Size.X * 0.2f);
        var fitted = _ui.FitLine(label, _ui.CountScale, width);
        if (fitted.Truncated && font != UiFont.Body)
        {
            _ui.TextFont = UiFont.Body;
            fitted = _ui.FitLine(label, _ui.CountScale, width);
        }
        _ui.DrawTextMiddle(fitted.Text, rect.Center, fitted.Scale, color);
    }
}
