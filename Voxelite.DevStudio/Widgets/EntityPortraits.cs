using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Book;
using VoxelEngine.Rendering.Overlays;

namespace VoxelEngine.DevStudio.Widgets;

/// <summary>
/// The entities' portraits: the quest book's entity icon (<see cref="EntityIconRenderer"/>), rendered once a size through
/// <see cref="IconCapture"/> and drawn as a texture from then on, so a list of them costs a quad each. Each is taken at the
/// screen pixels it covers, so it looks as the live icon does; a window resize takes them again. Render thread only.
/// </summary>
internal sealed class EntityPortraits(GL gl) : IDisposable
{
    private readonly Dictionary<int, IconCapture> _captures = new();
    private readonly Dictionary<(string Entity, int Pixels), uint> _portraits = new();
    private float _pixelsPerUnit;

    /// <summary>Draws the portrait of the registered entity with file name <paramref name="entity"/> in a
    /// <paramref name="size"/> square centered on <paramref name="center"/>, inside a UI pass.</summary>
    internal void Draw(UIRenderer ui, Vector2 center, float size, string entity)
    {
        var scale = ui.Scale * ui.FramebufferSize.X / MathF.Max(1f, ui.WindowSize.X);
        if (scale != _pixelsPerUnit)
        {
            Clear();
            _pixelsPerUnit = scale;
        }
        var pixels = Math.Max(1, (int)MathF.Round(size * scale));
        if (!_portraits.TryGetValue((entity, pixels), out var portrait))
            _portraits[(entity, pixels)] = portrait = Take(ui, entity, pixels);

        // On whole pixels, so its texels land one to one
        var drawn = pixels / scale;
        var corner = (center - new Vector2(drawn * 0.5f)) * scale;
        corner = new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y)) / scale;
        ui.DrawTexture(corner + new Vector2(drawn * 0.5f), new Vector2(drawn), portrait);
    }

    private uint Take(UIRenderer ui, string entity, int pixels)
    {
        if (!_captures.TryGetValue(pixels, out var capture))
            _captures[pixels] = capture = new IconCapture(gl, ui, pixels);
        var picture = capture.Capture(new ScanTarget(ScanTargetKind.Mob, ArcanaThings.Mob(entity)));
        return TextureLoader.Upload(gl, picture, pixels, pixels);
    }

    private void Clear()
    {
        foreach (var capture in _captures.Values) capture.Dispose();
        foreach (var portrait in _portraits.Values) gl.DeleteTexture(portrait);
        _captures.Clear();
        _portraits.Clear();
    }

    public void Dispose() => Clear();
}
