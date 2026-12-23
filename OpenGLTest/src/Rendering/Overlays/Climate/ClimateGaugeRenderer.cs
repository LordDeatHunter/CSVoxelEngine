using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player.Climate;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Rendering.Overlays.Climate;

/// <summary>
/// The climate gauge on the HUD: while the heat or cold gauge (<see cref="ClimateExposure"/>, stepped in singleplayer,
/// mirrored on a client) is above zero, a thermometer icon sits just right of the hearts, the cold one blue and the
/// heat one red, with a small liquid bar under it filling with the gauge and a notch where it starts to hurt
/// (<see cref="ClimateConfig.HurtThreshold"/>); past the notch the icon throbs. Both show side by side in the rare place that is both. Owns the two icon textures; draws through the
/// <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class ClimateGaugeRenderer : IDisposable
{
    private const float IconSize = 28f;
    private const float Gap = 8f;
    private const float Stride = IconSize + 10f;
    private const float BarHeight = 6f;
    private const float BarGap = 3f;
    // The icon rides a little over the hearts' center so the bar under it lines up with their bottom
    private const float IconLift = 5f;

    private static readonly Rgba Track = Rgba.Gray(0.04f, 0.6f);
    private static readonly Rgba Notch = Rgba.Gray(0.95f, 0.85f);
    private static readonly LiquidBarStyle ColdLiquid = new(new Rgba(40, 96, 170), new Rgba(176, 232, 255), 0.12f, 2.4f);
    private static readonly LiquidBarStyle HeatLiquid = new(new Rgba(150, 40, 14), new Rgba(255, 178, 64), 0.18f, 1.6f);

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint _coldIcon;
    private readonly uint _heatIcon;
    private float _ghostCold;
    private float _ghostHeat;
    private float _lastTime = -1f;

    internal ClimateGaugeRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _coldIcon = TextureLoader.LoadFromFile(gl, "assets/textures/ui/climate_cold.png");
        _heatIcon = TextureLoader.LoadFromFile(gl, "assets/textures/ui/climate_heat.png");
    }

    /// <summary>Draws the gauges of <paramref name="exposure"/> right of the hearts at <paramref name="time"/> seconds;
    /// nothing while both are empty or the player is dead.</summary>
    internal void Draw(ClimateExposure exposure, int health, float time)
    {
        var dt = _lastTime < 0f ? 0f : Math.Clamp(time - _lastTime, 0f, 0.1f);
        _lastTime = time;
        if (health <= 0)
            return;
        var (right, centerY) = _ui.Hud.HeartsRowEdge();
        var x = right + Gap + IconSize * 0.5f;
        if (exposure.Heat > 0f)
        {
            DrawOne(_heatIcon, HeatLiquid, exposure.Heat, exposure.HeatHurts, ref _ghostHeat, new Vector2(x, centerY), dt, time);
            x += Stride;
        }
        if (exposure.Cold > 0f)
            DrawOne(_coldIcon, ColdLiquid, exposure.Cold, exposure.ColdHurts, ref _ghostCold, new Vector2(x, centerY), dt, time);
    }

    // One gauge: its icon (throbbing while it hurts) over its liquid bar
    private void DrawOne(uint icon, in LiquidBarStyle style, float share, bool hurts, ref float ghost, Vector2 rowCenter,
        float dt, float time)
    {
        var throb = hurts ? 1f + 0.12f * MathF.Abs(MathF.Sin(time * MathF.PI * 1.6f)) : 1f;
        var iconCenter = rowCenter - new Vector2(0f, IconLift);
        _ui.DrawTexture(iconCenter, new Vector2(IconSize * throb), icon);
        ghost = LiquidBar.StepGhost(ghost, share, dt);
        var barCenter = new Vector2(rowCenter.X, iconCenter.Y + IconSize * 0.5f + BarGap + BarHeight * 0.5f);
        var barSize = new Vector2(IconSize + 4f, BarHeight);
        _ui.LiquidBars.Draw(barCenter, LiquidBar.For(style, Track, barSize, share, ghost, time));
        var notchX = barCenter.X - barSize.X * 0.5f + barSize.X * ClimateConfig.HurtThreshold;
        _ui.DrawRect(new Vector2(notchX, barCenter.Y), new Vector2(2f, BarHeight + 4f), Notch);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_coldIcon);
        _gl.DeleteTexture(_heatIcon);
    }
}
