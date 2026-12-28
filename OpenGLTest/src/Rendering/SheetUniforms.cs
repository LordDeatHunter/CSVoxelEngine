using System;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering;

/// <summary>
/// Tells a world program where every spritesheet lies (<c>uSheets</c> in test-fragment.glsl), once: its first layer in the
/// block atlas, which is what a mesh carries, its first in the sheet array, and how it plays. The program must be bound.
/// </summary>
public static class SheetUniforms
{
    private const int MaxSheets = 16; // == test-fragment.glsl

    /// <summary>Uploads the registered sheets and points the program at the unit their array is bound to.</summary>
    public static void Init(Shader program, int unit)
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
        program.SetUniform("uSheetAtlas", unit);
        program.SetUniform("uSheetCount", all.Count);
        if (all.Count == 0) return;
        program.SetUniformArray4("uSheets", MaxSheets, places);
        program.SetUniformArray4("uSheetPlay", MaxSheets, plays);
    }
}
