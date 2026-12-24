using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Riding;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Riding;

/// <summary>
/// The mount's card on the HUD while the local player rides (either seat): a bevel card in the hotbar's band left of
/// the offhand slot (<see cref="MountCardLayout"/>), with the mount's own icon, its name, a red health bar and an amber
/// stamina bar that runs red and throbs while it is out of breath, the same liquid bars the player's mana and stamina
/// use. Both bars ease and leave a drain ghost like the player's. Render thread only; owns no GL resources.
/// </summary>
internal sealed class MountCardRenderer(UIRenderer ui)
{
    private static readonly Rgba Track = Rgba.Gray(0.04f, 0.6f);
    private static readonly LiquidBarStyle HealthLiquid = new(new Rgba(118, 18, 24), new Rgba(255, 96, 84), 0.12f, 2.6f);
    // The mount's name in the saddle's tan, so the card never reads as the player's own
    private static readonly Rgba NameColor = new(226, 196, 140);

    private float _shownHealth = -1f;
    private float _shownStamina = -1f;
    private float _ghostHealth;
    private float _ghostStamina;
    private float _lastTime = -1f;

    /// <summary>Draws the card for <paramref name="vitals"/> at <paramref name="time"/> seconds.</summary>
    internal void Draw(in MountVitals vitals, float time)
    {
        var dt = _lastTime < 0f ? 0f : Math.Clamp(time - _lastTime, 0f, 0.25f);
        _lastTime = time;
        var card = MountCardLayout.Card(ui.ScreenSize);
        if (card.Size.X <= card.Size.Y) return;

        ui.Bevel.Draw(card, Bevels.Panel with { Chamfer = 1 });
        var icon = MountCardLayout.Icon(card);
        ui.EntityIcons.Draw(icon.Center, icon.Size.X, vitals.Kind);

        var (left, width) = MountCardLayout.Column(card);
        if (ui.Font != null)
        {
            using var _ = ui.UseFont(UiFont.Body);
            var line = ui.FitLine(vitals.Name, ui.CountScale * 0.8f, width);
            ui.DrawTextCenteredY(line.Text, left, MountCardLayout.NameCenterY(card), line.Scale, NameColor);
        }

        var (healthY, staminaY) = MountCardLayout.BarCenters(card);
        var health = Ease(ref _shownHealth, vitals.HealthShare, dt);
        var stamina = Ease(ref _shownStamina, vitals.StaminaShare, dt);
        DrawBar(left, width, healthY, MountCardLayout.HealthBarHeight, HealthLiquid, health, ref _ghostHealth, dt, time);
        DrawBar(left, width, staminaY, MountCardLayout.StaminaBarHeight,
            vitals.Exhausted ? HudRenderer.StaminaExhaustedLiquid : HudRenderer.StaminaLiquid, stamina, ref _ghostStamina,
            dt, time);
    }

    /// <summary>Forgets the eased values, so the next ride's bars start at their true values.</summary>
    internal void Reset()
    {
        _shownHealth = -1f;
        _shownStamina = -1f;
        _lastTime = -1f;
    }

    private void DrawBar(float left, float width, float centerY, float height, in LiquidBarStyle style, float share,
        ref float ghost, float dt, float time)
    {
        ghost = LiquidBar.StepGhost(ghost, share, dt);
        var size = new Vector2(width, height);
        ui.LiquidBars.Draw(new Vector2(left + width * 0.5f, centerY), LiquidBar.For(style, Track, size, share, ghost, time));
    }

    private static float Ease(ref float shown, float target, float dt)
    {
        shown = shown < 0f ? target : MathUtils.Damp(shown, target, HudConfig.BarDampRate, dt);
        return shown;
    }
}
