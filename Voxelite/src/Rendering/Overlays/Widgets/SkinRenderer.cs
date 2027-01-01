using System;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI;
using VoxelEngine.UI.Look;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws the look's sprite pieces (<see cref="SkinPiece"/>): one quad of the ui program a piece, whatever its size, with
/// <c>uBevel</c> 2, whose fragment picks each art pixel's texel from the piece's corners and repeating runs. A piece can
/// ease into another of its size (a plate lighting up) and wear an accent along its rim. Owns the looks' textures. Built
/// by <see cref="BevelRenderer"/>; render thread only.
/// </summary>
internal sealed class SkinRenderer : IDisposable
{
    // An edge shorter than this carries no fittings: they would crowd its corners
    private const float FittedEdge = 420f;

    // A plate narrower than this has no room between its fastenings
    private const float SmallPlate = 60f;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    // By age; all loaded at once, so an age reached in play costs no hitch
    private readonly uint[] _sheets;
    private readonly int _locBevel;
    private readonly int _locBox;
    private readonly int _locSlice;
    private readonly int _locFrom;
    private readonly int _locAccent;

    internal SkinRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _sheets = [.. UiLooks.All.Select(look => TextureLoader.LoadFromFile(gl, look.Sheet))];
        var shader = ui.UiShader;
        _locBevel = shader.GetUniformLocation("uBevel");
        _locBox = shader.GetUniformLocation("uBevelBox");
        _locSlice = shader.GetUniformLocation("uSkinSlice");
        _locFrom = shader.GetUniformLocation("uSkinFrom");
        _locAccent = shader.GetUniformLocation("uSkinAccent");
    }

    /// <summary><paramref name="piece"/> filling <paramref name="rect"/>.</summary>
    internal void Draw(UiRect rect, SkinPiece piece) => Draw(rect, piece, piece, 0f, Rgba.Transparent);

    /// <summary><paramref name="piece"/> filling <paramref name="rect"/>, <paramref name="blend"/> (0..1) of the way to
    /// <paramref name="other"/> of the same size, its rim in <paramref name="accent"/> and its face tinted by it (none when
    /// transparent).</summary>
    internal void Draw(UiRect rect, SkinPiece piece, SkinPiece other, float blend, Rgba accent)
    {
        if (rect.Size.X <= 0f || rect.Size.Y <= 0f) return;
        if (UiTheme.Look.SmallPlates && rect.Size.X < SmallPlate)
            (piece, other) = (SkinSheet.SmallOf(piece), SkinSheet.SmallOf(other));
        var shader = _ui.UiShader;
        shader.Use();
        shader.SetUniform(_locBevel, 2);
        shader.SetUniform(_locBox, new Vector4(rect.Size, Bevel.PixelSize, 0f));
        shader.SetUniform(_locSlice, new Vector4(piece.Width, piece.Height, piece.Corner, blend));
        shader.SetUniform(_locFrom, new Vector4(piece.X, piece.Y, other.X, other.Y));
        shader.SetUniform(_locAccent, accent.ToVector4());
        _ui.DrawMesh(_ui.UnitSquare, UIRenderer.RectTransform(rect.Center, rect.Size), null,
            _sheets[(int)UiTheme.Look.Age]);
        // Every other ui draw must see the plain path
        shader.SetUniform(_locBevel, 0);
    }

    /// <summary>A big panel's frame around <paramref name="panel"/>, reaching <see cref="SkinSheet.FrameOutset"/> out of it,
    /// with the look's fittings on every edge long enough for them.</summary>
    internal void Frame(UiRect panel)
    {
        const float reach = SkinSheet.FrameOutset + SkinSheet.FrameRoom;
        Draw(panel.Inset(-reach), SkinSheet.Frame);
        foreach (var fitting in UiTheme.Look.Fittings)
            if (fitting.EdgeOf(panel) >= FittedEdge)
                Draw(fitting.On(panel), fitting.Piece);
    }

    /// <summary>The thin frame around <paramref name="box"/>.</summary>
    internal void SlimFrame(UiRect box) => Draw(box.Inset(-SkinSheet.SlimOutset), SkinSheet.SlimFrame);

    public void Dispose()
    {
        foreach (var sheet in _sheets) _gl.DeleteTexture(sheet);
    }
}
