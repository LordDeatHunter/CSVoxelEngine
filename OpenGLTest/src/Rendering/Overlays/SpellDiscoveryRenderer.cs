using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.UI;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The flourish of a spell cast for the first time (<see cref="SpellDiscoveries"/>): a card over the HUD with the
/// heart's orb inside a ring of light that opens out from it, the spell's name, what it does and the line that the
/// Codex Arcana now holds it. It slides in, stays and fades; the texts are built once per spell.
/// </summary>
internal sealed class SpellDiscoveryRenderer(UIRenderer ui)
{
    private const float Width = 520f;
    private const float Height = 112f;
    private const float Share = 0.2f;
    private const float Icon = 64f;
    private const float TextLeft = 108f;
    private const int RingDots = 16;
    private const string Title = "SPELL DISCOVERED";
    private const string Footer = "The Codex Arcana has written it down.";

    private static readonly Rgba Dimmed = new(0xC2, 0xBC, 0xAB);

    private SpellReading? _shown;
    private string _name = "";
    private string _description = "";

    internal void Draw(SpellDiscoveries discoveries, ArcanaStudy study, float time)
    {
        if (ui.Font == null || discoveries.Current is not { } reading || discoveries.Alpha <= 0.004f) return;
        if (!ReferenceEquals(_shown, reading))
        {
            _shown = reading;
            _name = study.NameOf(reading.Key) is { Length: > 0 } own ? own : SpellText.Name(reading);
            _description = reading.Traits.Count > 0
                ? SpellText.Description(reading)
                : char.ToUpperInvariant(reading.Form.Text[0]) + reading.Form.Text[1..] + ".";
        }
        var aspect = reading.Heart.Aspect;
        var color = Rgba.FromFloat(aspect.ColorSrgb.X, aspect.ColorSrgb.Y, aspect.ColorSrgb.Z);
        var card = new UiRect(new Vector2(ui.ScreenCenter.X, ui.ScreenSize.Y * Share), new Vector2(Width, Height));
        ui.SetOverlay(new Vector2(0f, (1f - discoveries.Alpha) * -14f), discoveries.Alpha);
        ui.Bevel.Raised(card, Bevels.PanelOpaque);
        ui.DrawRect(new Vector2(card.Left + 8f, card.Center.Y), new Vector2(4f, card.Size.Y - 16f), color);

        // The ring of light: it opens out of the orb as the card arrives, then turns slowly, a mark at a time lit
        var center = new Vector2(card.Left + 16f + 42f, card.Center.Y);
        var open = MathUtils.Clamp01(discoveries.Age / 0.5f);
        var radius = MathF.Round(Icon * 0.5f * (0.4f + 0.75f * open));
        var lit = (int)(time * 10f) % RingDots;
        for (var i = 0; i < RingDots; i++)
        {
            var angle = i * MathF.Tau / RingDots;
            var at = center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * radius;
            var near = Math.Min((i - lit + RingDots) % RingDots, (lit - i + RingDots) % RingDots) <= 1;
            ui.DrawRect(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), new Vector2(near ? 6f : 4f),
                near ? Rgba.Lerp(color, Rgba.White, 0.5f) : color.WithAlpha(0.7f));
        }
        if (InventoryOrbLedger.IdOf(OrbItem.Filled(reading.Heart)) is { } orb)
            ui.DrawIdIcon(center, Icon, orb, 0f, time);
        else if (ui.AspectIcons.Of(aspect) is var glyph and not 0)
            ui.DrawTexture(center, new Vector2(Icon * 0.5f), glyph);

        var left = card.Left + TextLeft;
        var room = card.Right - left - 16f;
        ui.DrawTextCenteredY(Title, left, card.Top + 22f, ui.CountScale, color);
        using (ui.UseFont(UiFont.Display))
        {
            var name = ui.FitLine(_name, ui.HeadScale, room);
            ui.DrawTextCenteredY(name.Text, left, card.Top + 50f, name.Scale, Rgba.White);
        }
        using (ui.UseFont(UiFont.Body))
        {
            var description = ui.FitLine(_description, ui.CountScale, room);
            ui.DrawTextCenteredY(description.Text, left, card.Top + 76f, description.Scale, Rgba.White);
            ui.DrawTextCenteredY(Footer, left, card.Top + 96f, ui.CountScale * 0.85f, Dimmed);
        }
        ui.ClearOverlay();
    }
}
