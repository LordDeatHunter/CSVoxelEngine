using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Bells;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The swinging bells' draws. A struck bell has no geometry in its chunk's mesh (its cell is in
/// <c>ChunkManager.SwingingCells</c>): it is drawn here from the block's own model, leaned by
/// <see cref="BellSwing.Matrix"/>, for the entity pass and the near shadow cascade. One mesh per bell block, built on
/// first use. Render thread only.
/// </summary>
internal sealed class BellPasses(GL gl, RenderManager owner) : IDisposable
{
    private readonly Dictionary<ushort, Mesh> _meshes = [];

    /// <summary>Draws the swinging bells into the entity pass.</summary>
    internal void Render(Camera camera, IReadOnlyList<BellSwing> swings)
    {
        if (camera == null || swings.Count == 0) return;
        var viewProj = camera.GetViewProjection();
        owner.WorldShader.Use();
        owner.BindEntityTextures(mirror: false);
        foreach (var swing in swings)
        {
            var model = swing.Matrix;
            owner.SetDrawUniforms(model, model * viewProj, 1f, owner.LightAt(swing.Cell + new Vector3(0.5f)));
            MeshOf(swing.BlockId).Render();
        }
    }

    /// <summary>Draws the swinging bells inside the near light box as shadow casters; the shadow program is already in
    /// use with the atlas on unit 0.</summary>
    internal void DrawCasters(IReadOnlyList<BellSwing> swings, Frustum lightFrustum, in Matrix4x4 lightViewProj)
    {
        foreach (var swing in swings)
        {
            // A leaning bell's lip leaves its cell by less than half a block
            if (!lightFrustum.IntersectsAABB(swing.Cell - new Vector3(0.5f), swing.Cell + new Vector3(1.5f))) continue;
            var model = swing.Matrix;
            owner.ShadowShader.SetUniform("uModel", model);
            owner.ShadowShader.SetUniform("uLightMVP", model * lightViewProj);
            MeshOf(swing.BlockId).Render();
        }
    }

    private Mesh MeshOf(ushort id)
    {
        if (!_meshes.TryGetValue(id, out var mesh))
            _meshes[id] = mesh = Primitives.CreateBlockModel(gl, BlockType.ById[id]!.BakedModel!.Quads, center: Vector3.Zero);
        return mesh;
    }

    /// <summary>Frees the bell meshes.</summary>
    public void Dispose()
    {
        foreach (var mesh in _meshes.Values)
            mesh.Dispose();
    }
}
