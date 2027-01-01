using System;
using System.Diagnostics;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Look;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws the pixel-bevel boxes every page is framed with (<see cref="Bevel"/>, the look's GL-free twin): one quad of
/// the ui program with <c>uBevel</c> on, which it turns back off so no later rect, icon or text sees it. On top of the
/// plain <see cref="Draw"/> it composes the shared widgets from the look's sprite pieces (<see cref="SkinRenderer"/>):
/// framed panels, buttons and chips that ease their hover and sink while held, slots; and from boxes of its own: sunken
/// fields and wells, and a list's scrollbar and edge fades. Built by <see cref="UIRenderer"/>; render thread only.
/// </summary>
internal sealed class BevelRenderer : IDisposable
{
    private readonly UIRenderer _ui;
    private readonly SkinRenderer _skin;
    private readonly HoverTweens _hover = new();
    private readonly int _locBevel;
    private readonly int _locBox;
    private readonly int _locShape;
    private readonly int _locFillTop;
    private readonly int _locFillBottom;
    private readonly int _locOutline;
    private readonly int _locLight;
    private readonly int _locDark;

    internal BevelRenderer(GL gl, UIRenderer ui)
    {
        _ui = ui;
        _skin = new SkinRenderer(gl, ui);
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

    /// <summary>The look's sprite pieces, for a page that draws parts of its own from them.</summary>
    internal SkinRenderer Skin => _skin;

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

    /// <summary>A page's panel: the look's big frame around <paramref name="rect"/>, over its floor.</summary>
    internal void Panel(UiRect rect) => _skin.Frame(rect);

    /// <summary>A popup, a notice card or a tool panel: the thin frame, which keeps close to <paramref name="rect"/>.</summary>
    internal void SlimPanel(UiRect rect) => _skin.SlimFrame(rect);

    /// <summary>A bare plate for a line of text over the world: the look-at label, a toast, the compass.</summary>
    internal void Plate(UiRect rect) => _skin.Draw(rect, SkinSheet.Plate);

    /// <summary>An item's slot: one thin edge, a stronger one in its place while <paramref name="selected"/>. Goes on the bare
    /// background, never inside a frame of its own.</summary>
    internal void Slot(UiRect rect, bool selected) => _skin.Draw(rect, selected ? SkinSheet.SlotLit : SkinSheet.Slot);

    /// <summary>A raised section inside a panel.</summary>
    internal void Card(UiRect rect) => Draw(rect, Bevels.Card);

    /// <summary>A sunken well: a list's background.</summary>
    internal void Inset(UiRect rect) => Draw(rect, Bevels.Inset);

    /// <summary>A dialog over the screen: a dim over everything drawn so far, then its panel.</summary>
    internal void Dialog(UiRect box)
    {
        var screen = _ui.ScreenSize;
        _ui.DrawRect(screen * 0.5f, screen, DialogDim);
        Panel(box);
    }

    /// <summary>
    /// A sunken tile (a rune, a study item, a recipe card, a row of a picker): lit while <paramref name="hovered"/>, and
    /// outlined in <paramref name="outline"/> when it is picked, met or ready.
    /// </summary>
    internal void Tile(UiRect rect, Rgba? outline = null, bool hovered = false)
    {
        var style = hovered ? Bevels.InsetHover : Bevels.Inset;
        Draw(rect, outline is { } color ? style.Ringed(color) : style);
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
        Draw(rect, BevelStyle.Lerp(rest, on ? rest with { Light = Rgba.White } : Bevels.ChipHover, t));
        Label(rect, label, on ? Paint : TextDim);
    }

    // The dim behind a dialog and the ink a toggle's accent is shaded toward
    private static readonly Rgba DialogDim = Rgba.Gray(0f, 0.6f);
    private static readonly Rgba Ink = new(22, 12, 9);

    /// <summary>A text field's sunken box, ringed in red while its text is <paramref name="invalid"/>, else in amber while it
    /// has the keyboard.</summary>
    internal void Field(UiRect rect, bool focused, bool invalid = false) =>
        Draw(rect, invalid ? Bevels.InsetInvalid : focused ? Bevels.InsetFocused : Bevels.Inset);

    /// <summary>
    /// A labeled button: a plate eased toward its hover look under the pointer, sunk while held, an empty mold with dim
    /// letters when disabled. An <paramref name="accent"/> other than the plain border color (green to confirm, red to
    /// delete, amber to stand out) colors its rim and tints its face. The label is the display font, shrunk to fit; a
    /// dense tool panel letters its buttons in the narrower body <paramref name="font"/> instead, so a row of them reads
    /// in one face.
    /// </summary>
    internal void Button(UiRect rect, string label, bool enabled, Rgba accent, UiFont font = UiFont.Display)
    {
        var (face, lit) = PlateButton(rect, enabled, accent);
        Label(face, label, enabled ? Rgba.Lerp(Paint, Look.PaintLit, lit) : TextDim, font);
    }

    /// <summary>
    /// A small inline button lettered by the caller (a catalog row's +1/+10/+100/X): a plate with
    /// <paramref name="accent"/> along its rim, eased toward the hover look and sunk while held. Returns the face the
    /// label goes on.
    /// </summary>
    internal UiRect InlineButton(UiRect rect, Rgba accent) => PlateButton(rect, enabled: true, accent).Face;

    /// <summary>The eased hover (0..1) of something drawn at <paramref name="rect"/> that is not a bevel, such as a list
    /// row, moved toward <paramref name="hot"/> at a full swing in <paramref name="seconds"/>.</summary>
    internal float HoverEase(UiRect rect, bool hot, float seconds = UiConfig.HoverEaseSeconds) =>
        _hover.Step(rect, hot, Now, seconds);

    /// <summary>The button a page is there for (CREATE, SAVE): polished at rest, brighter under the pointer, sunk while
    /// held.</summary>
    internal void MainButton(UiRect rect, string label)
    {
        var (face, lit) = Press(rect);
        _skin.Draw(face, SkinSheet.PlateLit, SkinSheet.PlateLit, 0f, Rgba.White.WithAlpha(lit));
        Label(face, label, PlateInk);
    }

    /// <summary>A main menu entry's plate, polished under the pointer and sunk while held. Returns the face its lettering
    /// goes on and how far it is lit.</summary>
    internal (UiRect Face, float Lit) EntryPlate(UiRect rect)
    {
        var (face, lit) = Press(rect);
        _skin.Draw(face, SkinSheet.EntryPlate, SkinSheet.EntryPlateLit, lit, Rgba.Transparent);
        return (face, lit);
    }

    // A plate's eased hover, full while held, and where its face is: held down, it sinks
    private (UiRect Face, float Lit) Press(UiRect rect)
    {
        var hot = _ui.IsHovered(rect.Center, rect.Size);
        var lit = _hover.Step(rect, hot, Now);
        return hot && _ui.PointerDown
            ? (rect with { Center = rect.Center + new Vector2(0f, UiConfig.PressDepth * 0.5f) }, 1f)
            : (rect, lit);
    }

    /// <summary>A filter or toggle chip: a polished plate with dark lettering while <paramref name="on"/>, a button
    /// otherwise. Lettered in <paramref name="font"/>, like <see cref="Button"/>.</summary>
    internal void Chip(UiRect rect, string label, bool on, UiFont font = UiFont.Display)
    {
        if (!on)
        {
            Button(rect, label, true, SlotBorderColor, font);
            return;
        }
        _skin.Draw(rect, SkinSheet.PlateLit);
        Label(rect, label, PlateInk, font);
    }

    /// <summary>One tab of a strip: a polished plate while <paramref name="on"/>, only its letters otherwise, with a plate
    /// fading in under them beneath the pointer. An empty label is lettered by the caller.</summary>
    internal void Tab(UiRect rect, string label, bool on)
    {
        var lit = _hover.Step(rect, _ui.IsHovered(rect.Center, rect.Size), Now);
        if (on) _skin.Draw(rect, SkinSheet.PlateLit);
        else if (lit > 0f) Draw(rect, BevelStyle.Lerp(TabRest, Bevels.InsetHover, lit));
        Label(rect, label, on ? PlateInk : Paint);
    }

    // A resting tab's plate: the hover's shape with nothing in it
    private static readonly BevelStyle TabRest = BevelStyle.Gradient(Rgba.Transparent, Rgba.Transparent) with
    {
        Chamfer = 1, OutlinePixels = 1, BevelPixels = 1,
    };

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
        Draw(track, Bevels.Inset);
        Draw(thumb, Bevels.Chip);
        return true;
    }

    /// <summary>A slider: the sunken <paramref name="track"/>, its polished fill up to <paramref name="fraction"/> and a
    /// knob of <paramref name="knob"/> size there, lit while <paramref name="active"/> (dragged).</summary>
    internal void Slider(UiRect track, float fraction, Vector2 knob, bool active)
    {
        Draw(track, Bevels.Inset with { Chamfer = 0 });
        if (fraction > 0f)
        {
            var fill = UiRect.FromTopLeft(new Vector2(track.Left + 2f, track.Top + 2f),
                new Vector2((track.Size.X - 4f) * fraction, track.Size.Y - 4f));
            Draw(fill, Bevels.Fill);
        }
        Draw(new UiRect(new Vector2(track.Left + track.Size.X * fraction, track.Center.Y), knob),
            active ? Bevels.ChipHover : Bevels.Chip);
    }

    // A button's plate and how far it is lit (the hover's ease, full while held); a held one's face sinks
    private (UiRect Face, float Lit) PlateButton(UiRect rect, bool enabled, Rgba accent)
    {
        if (!enabled)
        {
            _skin.Draw(rect, SkinSheet.Mold);
            return (rect, 0f);
        }
        var hot = _ui.IsHovered(rect.Center, rect.Size);
        var t = _hover.Step(rect, hot, Now);
        var rim = accent == SlotBorderColor ? Rgba.Transparent : accent;
        if (hot && _ui.PointerDown)
        {
            var face = new UiRect(rect.Center + new Vector2(0f, UiConfig.PressDepth * 0.5f), rect.Size);
            _skin.Draw(face, SkinSheet.PlatePressed, SkinSheet.PlatePressed, 0f, rim);
            return (face, 1f);
        }
        _skin.Draw(rect, SkinSheet.Plate, SkinSheet.PlateHover, t, rim);
        return (rect, t);
    }

    /// <summary>A page or dialog title: <paramref name="text"/> in the display font at the head size, centered on
    /// <paramref name="centerX"/> from <paramref name="top"/> together with its <see cref="HeaderIcons"/> icon
    /// (<paramref name="icon"/>, a content name; null for none) over a short scribed groove.</summary>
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
        _ui.DrawRect(new Vector2(centerX, groove), new Vector2(width, Bevel.PixelSize), Bevels.Inset.Outline);
        _ui.DrawRect(new Vector2(centerX, groove + Bevel.PixelSize), new Vector2(width, Bevel.PixelSize),
            Look.Edge);
    }

    /// <summary>A page title left-aligned from <paramref name="topLeft"/>: its <see cref="HeaderIcons"/> icon (a content
    /// name), then <paramref name="text"/> in the display font at the head size.</summary>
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
    /// its <see cref="HeaderIcons"/> icon (a content name; null for none), then <paramref name="text"/> in the look's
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

    public void Dispose() => _skin.Dispose();
}
