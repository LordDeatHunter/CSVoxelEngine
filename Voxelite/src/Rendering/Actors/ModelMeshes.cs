using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Models;
using VoxelEngine.Graphics;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The meshes and skins of the Blockbench projects that items name for what they put into the world (a hook, its rope, a
/// glider), each loaded when it is first drawn. Built and owned by <see cref="PlayerPasses"/>; render thread only.
/// </summary>
internal sealed class ModelMeshes(GL gl, RenderManager owner) : IDisposable
{
    private readonly Dictionary<string, Drawn> _loaded = new(StringComparer.Ordinal);

    /// <summary>One project's mesh, in blocks about its own origin, and its skin.</summary>
    internal sealed record Drawn(Mesh Mesh, uint Texture);

    /// <summary>The mesh and skin of the project at <paramref name="path"/>. Called with the world textures bound: a load
    /// binds the new skin over one of them, so it puts them back.</summary>
    internal Drawn Get(string path)
    {
        if (_loaded.TryGetValue(path, out var known)) return known;
        var model = HeldModel.Load(path);
        var drawn = new Drawn(PlayerRig.BuildTransformedMesh(gl, model.Part, Matrix4x4.Identity),
            TextureLoader.Upload(gl, model.TexturePixels, model.TextureWidth, model.TextureHeight, srgb: true));
        owner.Units.InvalidateTextureUnits();
        owner.BindWorldTextures();
        _loaded[path] = drawn;
        return drawn;
    }

    /// <summary>The mesh and skin at <paramref name="path"/> if they are loaded already, for a pass that must not load.</summary>
    internal bool TryGet(string path, [NotNullWhen(true)] out Drawn? drawn) => _loaded.TryGetValue(path, out drawn);

    /// <summary>Frees the meshes and their skins.</summary>
    public void Dispose()
    {
        foreach (var drawn in _loaded.Values)
        {
            drawn.Mesh.Dispose();
            gl.DeleteTexture(drawn.Texture);
        }
        _loaded.Clear();
    }
}
