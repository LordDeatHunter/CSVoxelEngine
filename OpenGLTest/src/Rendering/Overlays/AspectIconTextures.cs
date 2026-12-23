using System;
using System.Collections.Generic;
using System.IO;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>The aspects' icons (<c>assets/textures/arcana/aspects/&lt;id&gt;.png</c>) as UI textures, each loaded on
/// first use and kept until <see cref="Dispose"/>. Render thread only.</summary>
internal sealed class AspectIconTextures(GL gl) : IDisposable
{
    private readonly Dictionary<string, uint> _textures = new(StringComparer.Ordinal);

    /// <summary>The file an aspect's icon is read from.</summary>
    internal static string PathOf(ArcanaAspect aspect) => $"assets/textures/arcana/aspects/{aspect.Id}.png";

    /// <summary>The icon's texture, 0 when the aspect has no icon file.</summary>
    internal uint Of(ArcanaAspect aspect)
    {
        if (_textures.TryGetValue(aspect.Id, out var texture)) return texture;
        var path = PathOf(aspect);
        texture = File.Exists(path) ? TextureLoader.LoadFromFile(gl, path) : 0;
        _textures[aspect.Id] = texture;
        return texture;
    }

    public void Dispose()
    {
        foreach (var texture in _textures.Values)
            if (texture != 0) gl.DeleteTexture(texture);
        _textures.Clear();
    }
}
