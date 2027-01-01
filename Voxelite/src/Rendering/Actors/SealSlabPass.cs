using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Effects.Pyramid;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The sliding slab of a burial chamber in the entity pass (<see cref="ChamberSealShow"/>, out of the chunk mesh
/// meanwhile): each cell from its own block's model, lit from before the face the camera sees. One mesh per block, built on first
/// use. Render thread only.
/// </summary>
internal sealed class SealSlabPass(GL gl, RenderManager owner) : IDisposable
{
    private readonly Dictionary<ushort, Mesh?> _meshes = [];

    internal void Render(Camera camera, ChamberSealEffects? effects)
    {
        if (effects == null || effects.Shows.Count == 0) return;
        var viewProj = camera.GetViewProjection();
        owner.WorldShader.Use();
        owner.BindEntityTextures(mirror: false);
        owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
        foreach (var show in effects.Shows)
        {
            var lift = new Vector3(0f, show.Lift, 0f);
            var side = Vector3.Dot(camera.RenderEye - show.Middle, show.Front) < 0f ? -show.Front : show.Front;
            foreach (var tile in show.Tiles)
            {
                if (MeshOf(tile.Block) is not { } mesh) continue;
                var model = Matrix4x4.CreateTranslation(tile.Center + lift);
                owner.SetDrawUniforms(model, model * viewProj, 1f, owner.LightAt(tile.Center + side));
                mesh.Render();
            }
        }
    }

    private Mesh? MeshOf(ushort block)
    {
        if (_meshes.TryGetValue(block, out var mesh)) return mesh;
        return _meshes[block] = BlockType.ById[block]?.BakedModel is { } baked ? Primitives.CreateBlockModel(gl, baked) : null;
    }

    /// <summary>Frees the meshes.</summary>
    public void Dispose()
    {
        foreach (var mesh in _meshes.Values) mesh?.Dispose();
    }
}
