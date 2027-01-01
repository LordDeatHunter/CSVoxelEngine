using System;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The gas drawn over a partly filled orb's icon in the hotbar and the inventory rows: the <c>orb_fill</c> frame for its
/// amount (<see cref="OrbFillFrames.FrameOf"/>, the frame the orb table draws too) in its aspect's color over the empty
/// orb's sprite, two texels higher on a greater orb. Owns the five frames' textures; built and disposed by
/// <see cref="UIRenderer"/>.
/// </summary>
internal sealed class OrbFillIconRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint[] _frames = new uint[OrbFillFrames.Frames];

    internal OrbFillIconRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        using var stream = File.OpenRead(OrbFillFrames.SheetPath);
        var sheet = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        var size = sheet.Width / OrbFillFrames.Frames;
        for (var f = 0; f < _frames.Length; f++)
            _frames[f] = TextureLoader.Upload(gl,
                TextureLoader.CropFrame(sheet.Data, sheet.Width, sheet.Height, OrbFillFrames.Frames, 1, f), size, sheet.Height);
    }

    /// <summary>The fill an inventory tool instance carries, or null when it carries none.</summary>
    internal static OrbFillComponent? FillOf(Inventory inventory, int instanceId) =>
        instanceId != 0 && inventory.GetToolStack(instanceId) is { } stack && stack.Has<OrbFillComponent>()
            ? stack.Get<OrbFillComponent>()
            : null;

    /// <summary>Draws the fill of a partly filled orb <paramref name="itemId"/> over its icon at
    /// <paramref name="center"/>; nothing for anything else or an empty fill.</summary>
    internal void Draw(Vector2 center, float size, ushort itemId, OrbFillComponent? fill)
    {
        if (fill is not { Aspect: { } aspect } orb || OrbFillFrames.PartialTierOf(itemId) is not (var tier and > 0)) return;
        var frame = OrbFillFrames.FrameOf(orb.Amount, tier);
        if (frame < 0) return;
        // Screen y grows downward: a greater orb's fill sits higher
        var lift = tier >= 2 ? size * OrbFillFrames.GreaterOffsetTexels / 32f : 0f;
        var color = aspect.ColorSrgb;
        _ui.DrawTexture(center - new Vector2(0f, lift), new Vector2(size), _frames[frame],
            Rgba.FromFloat(color.X, color.Y, color.Z));
    }

    public void Dispose()
    {
        foreach (var texture in _frames) _gl.DeleteTexture(texture);
    }
}
