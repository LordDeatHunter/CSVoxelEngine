using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Stumps;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The logs standing on tree stumps, an entity draw of the station pass: a whole log is its block's cube, a log being
/// split is its two <see cref="SplitLogHalf"/> halves, whose meshes this pass builds on first sight and owns. Render
/// thread only.
/// </summary>
internal sealed class StumpLogPass(GL gl, RenderManager owner, StationPasses stations) : IDisposable
{
    // Each split log's two halves, keyed by the log's block id and the half (-1 or +1, see SplitLogHalf.Build)
    private readonly Dictionary<(ushort, int), Mesh> _halves = new();

    /// <summary>
    /// Draws every log standing on a stump at <see cref="StumpConfig.LogWidth"/> by <see cref="StumpConfig.LogHeight"/>,
    /// standing where it was put on the stump's top, turned as placed and, while it wobbles, tilting about its foot in a
    /// ring-down (<see cref="MathUtils.DampedWobble"/>). A log being split shows as its two halves, each half the log's
    /// own model cut in two (the bark and rings at their pixel scale, the cut face its inner wood), opening a little
    /// more with every blow. Skips the shadow pass, like the quern tops.
    /// </summary>
    internal void Render(Camera camera, StumpManager stumps)
    {
        if (camera == null || stumps == null || !stumps.HasAny) return;

        owner.WorldShader.Use();
        owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        var atlasBound = true;

        var frustum = new Frustum(viewProj);
        foreach (var (cell, log) in stumps.View())
        {
            if (!StationPasses.InView(frustum, cell)) continue;
            var block = BlockType.ById[log.LogId];
            if (block == null) continue;

            var foot = cell + new Vector3(0.5f + log.OffsetX, StumpConfig.StumpTop, 0.5f + log.OffsetZ);
            var progress = 1f - log.WobbleLeft / StumpConfig.WobbleSeconds;
            var tilt = log.WobbleLeft > 0f
                ? StumpConfig.WobbleTilt * MathUtils.DampedWobble(progress, StumpConfig.WobbleCycles)
                : 0f;
            var splitting = log.SplitHits > 0 && block.SplitLoot != null && block.BakedModel != null;
            var gap = log.SplitHits * StumpConfig.SplitGapPerHit;
            var lean = log.SplitHits * StumpConfig.SplitLeanPerHit;
            // A hollow log's tube runs along the model's Z: turned upright it stands on its end
            var upright = block.StandsOnStump;
            var size = upright
                ? new Vector3(StumpConfig.LogWidth, StumpConfig.LogWidth, StumpConfig.LogHeight)
                : new Vector3(StumpConfig.LogWidth, StumpConfig.LogHeight, StumpConfig.LogWidth);
            var stand = upright ? Matrix4x4.CreateRotationX(-MathF.PI / 2f) : Matrix4x4.Identity;
            var place = Matrix4x4.CreateRotationX(tilt) * Matrix4x4.CreateRotationY(log.Yaw) * Matrix4x4.CreateTranslation(foot);
            var light = owner.LightAt(foot + new Vector3(0f, 0.4f, 0f));
            // The mesh is centered on its origin: scale it to the log's size and lift it onto its foot
            var body = Matrix4x4.CreateScale(size) * stand * Matrix4x4.CreateTranslation(0f, StumpConfig.LogHeight / 2f, 0f);

            if (!splitting)
            {
                var mesh = stations.BindStationMesh(log.LogId, ref atlasBound);
                if (mesh == null) continue;
                var model = body * place;
                owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                mesh.Render();
                continue;
            }

            stations.BindAtlas(ref atlasBound);
            for (var side = -1; side <= 1; side += 2)
            {
                // Each half already sits on its own side of the log's middle: lean it about its own middle, away from
                // the other half, and push it out by half the gap
                var middle = side * StumpConfig.LogWidth / 4f;
                var model = body
                            * Matrix4x4.CreateTranslation(-middle, 0f, 0f)
                            * Matrix4x4.CreateRotationZ(-side * lean)
                            * Matrix4x4.CreateTranslation(middle + side * gap / 2f, 0f, 0f)
                            * place;
                owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                Half(block, side).Render();
            }
        }
    }

    private Mesh Half(BlockType block, int side)
    {
        if (_halves.TryGetValue((block.Id, side), out var mesh))
            return mesh;

        var quads = SplitLogHalf.Build(block.BakedModel!.Quads, block.Hitboxes, block.SplitFaceTile, side);
        mesh = Primitives.CreateBlockModel(gl, quads);
        _halves[(block.Id, side)] = mesh;
        return mesh;
    }

    public void Dispose()
    {
        foreach (var mesh in _halves.Values)
            mesh.Dispose();
        _halves.Clear();
    }
}
