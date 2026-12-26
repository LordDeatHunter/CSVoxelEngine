using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.OrbTable;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.Rendering.Overlays.ArcaneScreenKit;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The orb table's screen (<see cref="OrbTableView"/>, laid out by <see cref="OrbTableLayout"/>): the table seen from above
/// (<c>arcana/orb_table/table.png</c>) with the gas tray, the cradle whose gauge shows the orb's fill live, INFUSE with its
/// line of text and the orb shelf. While it infuses, light runs round the gauge, bubbles rise in the cradle and in the
/// button, which fills with the gas's color. Drawn in whole art texels with the arcane screens' kit. Render thread only.
/// </summary>
internal sealed class OrbTableScreenRenderer : IDisposable
{
    private const string Folder = "assets/textures/arcana/orb_table/";
    private const int GaugeDots = 60;
    private const float GaugeRadius = 34f;
    // A delivered gas's disc in its well, inside the ring that breathes
    private const int GasRadius = 12;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly ArcaneScreenKit _kit;
    private readonly uint _table;
    private readonly uint _gasWell;
    private readonly uint _orbWell;

    internal OrbTableScreenRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _kit = new ArcaneScreenKit(ui);
        _table = TextureLoader.LoadFromFile(gl, Folder + "table.png");
        _gasWell = TextureLoader.LoadFromFile(gl, Folder + "gas.png");
        _orbWell = TextureLoader.LoadFromFile(gl, Folder + "orb.png");
    }

    private Vector2 Canvas => _ui.ScreenSize;

    private float Scale => _kit.Scale;

    internal void Draw(OrbTableView view, float time)
    {
        if (_ui.Font == null) return;
        _kit.Begin(OrbTableLayout.Scale(Canvas), OrbTableLayout.Table(Canvas), _table, OrbTableLayout.Close(Canvas));
        DrawTray(view, time);
        DrawCradle(view, time);
        DrawPlate(view);
        DrawInfuse(view, time);
        var status = OrbTableLayout.Status(Canvas);
        _kit.Wrapped(view.Status, status.Left, status.Top, status.Size.X, BodyPx, view.InfuseReady ? TealLight : Paper);
        DrawShelf(view, time);
        if (_ui.Pointer is { } pointer && view.TipOf(OrbTableLayout.HitAt(pointer, Canvas, view.Picks.Count, view.Piped,
                view.Filled.Count, view.Carried.Count)) is { } tip)
            _kit.DrawTip(tip, pointer);
    }

    // ---- the gases

    private void DrawTray(OrbTableView view, float time)
    {
        Header("IN THE PIPES", OrbTableLayout.PipedHeader(Canvas));
        Header("OTHER GASES", OrbTableLayout.RestHeader(Canvas, view.Piped));
        if (view.Piped == 0)
        {
            var row = OrbTableLayout.NothingPiped(Canvas);
            _kit.Wrapped("No gas reaches this table through its pipes.", row.Left, row.Top + 6f * Scale, row.Size.X, BodyPx, PaperShade);
        }
        for (var i = 0; i < view.Picks.Count; i++)
        {
            var aspect = view.Picks[i];
            var well = OrbTableLayout.Pick(Canvas, i, view.Piped);
            _ui.DrawTexture(well.Center, well.Size, _gasWell);
            var color = ColorOf(aspect);
            // A delivered gas stands in its well, and its rim breathes
            if (i < view.Piped)
            {
                _kit.Circle(well.Center, GasRadius, GasRadius, color.WithAlpha(0.35f));
                _kit.Ring(well.Center, 13f, 24, color.WithAlpha(0.65f + 0.25f * MathF.Sin(time * 2f + i)), 2f);
            }
            if (view.StageOf(aspect) != AspectStage.Learned)
            {
                using var _ = _ui.UseFont(UiFont.Display);
                _ui.DrawTextMiddle("?", well.Center - new Vector2(0f, Scale), _kit.Px(TitlePx), i < view.Piped ? Paper : SlateLight.WithAlpha(0.7f));
            }
            else if (_ui.AspectIcons.Of(aspect) is var glyph and not 0)
            {
                _ui.DrawTexture(_kit.Snap(well.Center), new Vector2(16f * Scale), glyph, i < view.Piped ? Rgba.White : Rgba.White.WithAlpha(0.6f));
            }
            // Marked round its rim, as round as the well
            if (ReferenceEquals(aspect, view.Aspect))
                _kit.Circle(well.Center, OrbTableLayout.PickRadius, 2, TealLight);
            else if (_ui.Pointer is { } pointer && OrbTableLayout.IsOnPick(pointer, Canvas, i, view.Piped))
                _kit.Circle(well.Center, OrbTableLayout.PickRadius, 1, BrassLight);
        }
    }

    private void Header(string text, Vector2 at)
    {
        using var _ = _ui.UseFont(UiFont.Display);
        _ui.DrawText(text, at, _kit.Px(BodyPx), BrassLight);
    }

    // ---- the orb being filled

    private void DrawCradle(OrbTableView view, float time)
    {
        var well = OrbTableLayout.Cradle(Canvas);
        if (view.Filling is { Aspect: { } aspect, Amount: > 0 } fill && view.FillingTier > 0)
        {
            var color = ColorOf(aspect);
            var lit = (int)MathF.Ceiling(fill.Amount * GaugeDots / (float)OrbItem.Capacity(view.FillingTier));
            for (var i = 0; i < lit && i < GaugeDots; i++) _kit.RingDot(well.Center, GaugeRadius, GaugeDots, i, color, 3f);
        }
        if (view is { Infusing: true, Aspect: { } gas })
        {
            var light = Pale(ColorOf(gas));
            var turn = (int)(time * 24f);
            for (var i = 0; i < 3; i++) _kit.RingDot(well.Center, GaugeRadius, GaugeDots, (turn + i) % GaugeDots, light, 3f);
        }
        // The orb in it, or the next empty one, faint
        if (view.FillingTier > 0 && ContentRegistry.TryResolveItem(OrbItem.PartialItemName(view.FillingTier), out var partial))
            DrawItem(new OrbTableStack(partial, 1, 0, view.Filling), well.Center, Rgba.White, time);
        else if (view.Empties.Count > 0)
            DrawItem(view.Empties, well.Center, Rgba.White.WithAlpha(view.Infusing ? 1f : 0.45f), time);
        if (view is { Infusing: true, Aspect: { } rising })
            DrawBubbles(new UiRect(well.Center, new Vector2(20f, 26f) * Scale), 5, Pale(ColorOf(rising)), time);
        if (view.FillingTier > 0 && _ui.IsHovered(well.Center, well.Size)) _kit.Ring(well.Center, 23f, 28, BrassLight, 2f);
    }

    // Bubbles rising through a rect, each on its own column and beat, fading out at the top
    private void DrawBubbles(UiRect rect, int count, Rgba color, float time)
    {
        for (var i = 0; i < count; i++)
        {
            var rise = (time * (0.7f + 0.13f * (i % 4)) + i * 0.37f) % 1f;
            var x = rect.Left + (i + 0.5f) / count * rect.Size.X + MathF.Sin(time * 3f + i * 2f) * Scale;
            _kit.Dot(new Vector2(x, rect.Bottom - rise * rect.Size.Y), i % 3 == 0 ? 3f : 2f, color.WithAlpha(0.8f * (1f - rise)));
        }
    }

    private void DrawPlate(OrbTableView view)
    {
        var plate = OrbTableLayout.Plate(Canvas);
        Header("GAS", new Vector2(plate.Left, plate.Top));
        var top = plate.Top + 13f * Scale;
        if (view.Aspect is { } aspect)
        {
            var known = view.StageOf(aspect) != AspectStage.Unknown;
            if (known && _ui.AspectIcons.Of(aspect) is var glyph and not 0)
                _ui.DrawTexture(new Vector2(plate.Left + 8f * Scale, top + 8f * Scale), new Vector2(16f * Scale), glyph);
            using (_ui.UseFont(UiFont.Body))
            {
                var name = _ui.FitLine(known ? aspect.Name : "unknown", _kit.Px(BodyPx), plate.Size.X - 20f * Scale);
                _ui.DrawTextMiddle(name.Text, new Vector2(plate.Left + 20f * Scale + (plate.Size.X - 20f * Scale) * 0.5f, top + 8f * Scale),
                    name.Scale, Paper);
            }
        }
        else
        {
            _kit.Wrapped("none picked", plate.Left, top + 4f * Scale, plate.Size.X, BodyPx, PaperShade);
        }
        var orb = view.FillingTier > 0
            ? $"Orb: {view.Filling.Amount} of {OrbItem.Capacity(view.FillingTier)}"
            : view.NextTier > 0 ? $"Orb: 0 of {OrbItem.Capacity(view.NextTier)}" : "No orb";
        _kit.Wrapped(orb, plate.Left, top + 24f * Scale, plate.Size.X, BodyPx, Paper);
        _kit.DrawButton(OrbTableLayout.Clear(Canvas), "CLEAR", view.Aspect != null, false);
    }

    // ---- INFUSE

    private void DrawInfuse(OrbTableView view, float time)
    {
        var rect = OrbTableLayout.Infuse(Canvas);
        if (!view.Infusing || view.Aspect is not { } aspect)
        {
            _kit.DrawButton(rect, "INFUSE", view.InfuseReady, false);
            return;
        }
        // Busy: the button fills with the gas as the orb does
        var color = ColorOf(aspect);
        var share = view.FillingTier > 0 ? view.Filling.Amount / (float)OrbItem.Capacity(view.FillingTier) : 0f;
        _ui.DrawRect(rect.Center, rect.Size, _ui.IsHovered(rect.Center, rect.Size) ? BrassLight : Brass);
        var inner = new UiRect(rect.Center, rect.Size - new Vector2(4f * Scale));
        _ui.DrawRect(inner.Center, inner.Size, SlateDark);
        var filled = MathF.Round(inner.Size.X * Math.Clamp(share, 0f, 1f) / Scale) * Scale;
        if (filled > 0f)
            _ui.DrawRect(new Vector2(inner.Left + filled * 0.5f, inner.Center.Y), new Vector2(filled, inner.Size.Y), color.WithAlpha(0.6f));
        DrawBubbles(inner, 14, Pale(color), time);
        using var _ = _ui.UseFont(UiFont.Display);
        _ui.DrawTextMiddle("INFUSING", rect.Center - new Vector2(0f, Scale * 0.5f), _kit.Px(BodyPx), Paper);
    }

    // ---- the orbs

    private void DrawShelf(OrbTableView view, float time)
    {
        Header("ON THE TABLE", OrbTableLayout.TableOrbsHeader(Canvas));
        Header("YOU CARRY", OrbTableLayout.CarriedHeader(Canvas));
        DrawWell(OrbTableLayout.Empties(Canvas), view.Empties, time);
        for (var i = 0; i < view.Filled.Count; i++) DrawWell(OrbTableLayout.Filled(Canvas, i), view.Filled[i], time);
        for (var i = 0; i < view.Carried.Count; i++) DrawWell(OrbTableLayout.Carried(Canvas, i), view.Carried[i], time);
        var hint = OrbTableLayout.Hint(Canvas);
        var text = view.Carried.Count == 0 ? "No orbs in your inventory." : "Click moves one, Shift all, Ctrl asks.";
        using var _ = _ui.UseFont(UiFont.Body);
        var line = _ui.FitLine(text, _kit.Px(SmallPx), hint.Size.X);
        _ui.DrawTextMiddle(line.Text, hint.Center, line.Scale, PaperShade);
    }

    private void DrawWell(UiRect well, OrbTableStack stack, float time)
    {
        _ui.DrawTexture(well.Center, well.Size, _orbWell);
        if (stack.Count <= 0) return;
        DrawItem(stack, well.Center, Rgba.White, time);
        if (stack.InstanceId == 0)
            using (_ui.UseFont(UiFont.Body))
                _ui.DrawTextMiddle(_kit.Number(stack.Count), new Vector2(well.Right - 7f * Scale, well.Bottom - 6f * Scale), _kit.Px(BodyPx), Paper);
        if (_ui.IsHovered(well.Center, well.Size)) _ui.DrawBorder(well.Center, well.Size, Scale, BrassLight);
    }

    // An orb item at one texel to an art texel, a partly filled one with its gas over it
    private void DrawItem(OrbTableStack stack, Vector2 center, Rgba tint, float time)
    {
        var at = _kit.Snap(center);
        _ui.DrawIdIcon(at, OrbTexels * Scale, stack.Id, 0f, time, tint);
        _ui.OrbFills.Draw(at, OrbTexels * Scale, stack.Id, stack.Fill);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_table);
        _gl.DeleteTexture(_gasWell);
        _gl.DeleteTexture(_orbWell);
    }
}
