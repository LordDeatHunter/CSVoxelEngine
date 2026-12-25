using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI.Garden;
using VoxelEngine.UI.Hud;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Garden;

/// <summary>
/// Draws the <see cref="GardenStrip"/> in the top-left corner, under the FPS line: the floor, the shared ring's keys on it
/// and a leaf a room, green once the room is finished. A key just taken flies to it from where it floated. Owns its three
/// icon textures; draws through the <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class GardenStripRenderer : IDisposable
{
    private const float Left = 10f;
    private const float Top = 36f;
    private const float Height = 40f;
    private const float KeySize = 32f;
    // 16-pixel leaves at a whole multiple of their texels
    private const float PipSize = 16f;
    private const float PipStride = 19f;
    // Off the left edge while it is out of sight
    private const float SlideDistance = 60f;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint _key;
    private readonly uint _pip;
    private readonly uint _pipEmpty;

    internal GardenStripRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _key = TextureLoader.LoadFromFile(gl, "assets/textures/ui/garden_key.png");
        _pip = TextureLoader.LoadFromFile(gl, "assets/textures/ui/garden_pip.png");
        _pipEmpty = TextureLoader.LoadFromFile(gl, "assets/textures/ui/garden_pip_empty.png");
    }

    /// <summary>Draws the strip and the keys flying to it, which <paramref name="viewProjection"/> places on the screen;
    /// nothing while it is out of sight.</summary>
    internal void Draw(GardenStrip strip, in Matrix4x4 viewProjection)
    {
        if (strip.Visibility <= 0f) return;
        var shown = strip.Shown;
        var floor = $"Floor {shown.Floor}";
        var keys = shown.Keys.ToString();
        var scale = _ui.CountScale;
        var centerY = Top + Height * 0.5f;
        var floorWidth = _ui.MeasureTextWidth(floor, scale);
        var hasRooms = shown.Total > 0;
        var keyX = Left + Space.Md + floorWidth + Space.Md + KeySize * 0.5f;
        var pipsLeft = keyX + KeySize * 0.5f + Space.Xs + _ui.MeasureTextWidth(keys, scale) + Space.Md;
        var right = hasRooms ? pipsLeft + shown.Total * PipStride + Space.Sm : Left + Space.Md * 2f + floorWidth;

        _ui.SetOverlay(new Vector2(-SlideDistance * (1f - strip.Visibility), 0f), strip.Visibility);
        _ui.DrawRect(new Vector2((Left + right) * 0.5f, centerY), new Vector2(right - Left, Height), SlotBackground);
        _ui.DrawTextCenteredY(floor, Left + Space.Md, centerY, scale, Paint);
        if (hasRooms)
        {
            _ui.DrawTexture(new Vector2(keyX, centerY), new Vector2(KeySize * strip.KeyScale), _key,
                shown.Keys > 0 ? Rgba.White : Rgba.Gray(0.45f, 0.8f));
            _ui.DrawTextCenteredY(keys, keyX + KeySize * 0.5f + Space.Xs, centerY, scale, shown.Keys > 0 ? Rgba.White : TextDim);
            for (var i = 0; i < shown.Total; i++) DrawPip(new Vector2(pipsLeft + (i + 0.5f) * PipStride, centerY), strip.FillAt(i));
        }
        _ui.ClearOverlay();

        foreach (var (from, progress) in strip.Flights)
        {
            var clip = Vector4.Transform(new Vector4(from, 1f), viewProjection);
            var screen = _ui.ScreenSize;
            var start = clip.W > 0.001f
                ? new Vector2((clip.X / clip.W * 0.5f + 0.5f) * screen.X, (0.5f - clip.Y / clip.W * 0.5f) * screen.Y)
                : screen * 0.5f;
            _ui.DrawTexture(PickupFlyIcons.Arc(start, new Vector2(keyX, centerY), progress),
                new Vector2(KeySize * MathUtils.Lerp(1.6f, 1f, progress)), _key);
        }
    }

    // A dry leaf the green one grows over, a little larger while it does
    private void DrawPip(Vector2 center, float fill)
    {
        _ui.DrawTexture(center, new Vector2(PipSize), _pipEmpty);
        if (fill > 0f) _ui.DrawTexture(center, new Vector2(PipSize * MathUtils.EaseOutBack(fill)), _pip);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_key);
        _gl.DeleteTexture(_pip);
        _gl.DeleteTexture(_pipEmpty);
    }
}
