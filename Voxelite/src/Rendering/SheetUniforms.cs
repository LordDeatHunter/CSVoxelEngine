using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering;

/// <summary>
/// Owns the spritesheet textures for the game or DevStudio and sets up each world program's playback table.
/// The first frame of each sheet also lives in the block atlas, in the same order that SheetOf searches.
/// </summary>
public sealed class SheetUniforms : IDisposable
{
    private const int MaxSheets = 64; // == test-fragment.glsl
    private const int AtlasUnit = 14;
    private const int OverflowUnit = 17; // 15 and 16 hold the shore maps
    private readonly GL _gl;
    private readonly uint _first;
    private readonly uint _overflow;

    /// <summary>Binds both pages once after the block atlas has been built.</summary>
    public SheetUniforms(GL gl, bool srgb)
    {
        _gl = gl;
        (_first, _overflow) = TextureAtlas.BuildSheets(gl, srgb);
        gl.BindTextureUnit(AtlasUnit, _first);
        if (_overflow != 0) gl.BindTextureUnit(OverflowUnit, _overflow);
    }

    /// <summary>Uploads the registered sheets to the currently bound world program.</summary>
    public void Init(Shader program)
    {
        var all = TextureSheetRegistry.All;
        if (all.Count > MaxSheets)
            throw new InvalidOperationException($"{all.Count} spritesheets, but the world shader takes at most {MaxSheets}.");
        var places = new Vector4[all.Count];
        var plays = new Vector4[all.Count];
        var first = 0;
        for (var i = 0; i < all.Count; i++)
        {
            var sheet = all[i];
            places[i] = new Vector4(TextureAtlas.TileOf(sheet.Texture), first, sheet.Span, 0f);
            plays[i] = new Vector4(sheet.Frames, sheet.Fps, 0f, 0f);
            first += sheet.LayerCount;
        }
        program.SetUniform("uSheetAtlas", AtlasUnit);
        program.SetUniform("uSheetOverflow", _overflow == 0 ? AtlasUnit : OverflowUnit);
        program.SetUniform("uSheetCount", all.Count);
        if (all.Count == 0) return;
        program.SetUniformArray4("uSheets", MaxSheets, places);
        program.SetUniformArray4("uSheetPlay", MaxSheets, plays);
    }

    public void Dispose()
    {
        if (_overflow != 0) _gl.DeleteTexture(_overflow);
        _gl.DeleteTexture(_first);
    }
}
