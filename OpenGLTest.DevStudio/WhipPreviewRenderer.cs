using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Models;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Whips;

namespace VoxelEngine.DevStudio;

/// <summary>Draws the previewed whip's lash as the game's <c>WhipPass</c> does: the models its item names, laid along the
/// chain by <see cref="WhipShape"/>. Built and owned by <see cref="DebugSceneRenderer"/>.</summary>
internal sealed class WhipPreviewRenderer(GL gl, DebugSceneRenderer scene) : IDisposable
{
    private readonly Dictionary<string, (Mesh Mesh, uint Texture)> _models = new(StringComparer.Ordinal);
    private readonly List<WhipPiece> _pieces = [];

    /// <summary>Draws the lash of <paramref name="whip"/> along <paramref name="points"/>, the world program bound.</summary>
    public void Draw(ReadOnlySpan<Vector3> points, WhipProfile whip, Vector3 viewer, in Matrix4x4 viewProj)
    {
        WhipShape.Lay(points, whip, viewer, _pieces);
        foreach (var (path, frame) in _pieces)
        {
            var (mesh, texture) = Model(path);
            scene.BindArray(0, texture);
            scene.Draw(mesh, frame, viewProj);
        }
    }

    public void Dispose()
    {
        foreach (var (mesh, texture) in _models.Values)
        {
            mesh.Dispose();
            gl.DeleteTexture(texture);
        }
    }

    private (Mesh Mesh, uint Texture) Model(string path)
    {
        if (_models.TryGetValue(path, out var known)) return known;
        var model = HeldModel.Load(path);
        // Plain (not sRGB) upload: this renderer is not linear-lit, like its atlas.
        return _models[path] = (PlayerRig.BuildTransformedMesh(gl, model.Part, Matrix4x4.Identity),
            TextureLoader.Upload(gl, model.TexturePixels, model.TextureWidth, model.TextureHeight));
    }
}
