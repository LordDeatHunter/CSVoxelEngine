using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The moving parts of the power blocks and machines. An element of a model that names a part (a model's
/// <c>parts</c>, <see cref="ModelPart"/>) has no geometry in its chunk's mesh: every cell a mesh recorded
/// (<see cref="Chunk.PartCells"/>) is drawn here, each part's mesh set into the cell as the chunk sets the rest of the
/// model (<see cref="PartPose.Placement"/>) and moved by the cell's turn and its machine's work cycle
/// (<see cref="PartPose.Local"/>), or by the turn, material and progress of a spinning wheel or a loom, for the entity pass and the near shadow cascade. A shaft is one part, a stamp mill
/// its cam shaft, wheel and stamps. One mesh a part and block, built on first sight, and one instanced draw a mesh
/// however many blocks show it. Render thread only.
/// </summary>
internal sealed class PowerPartPasses(GL gl, RenderManager owner) : IDisposable
{
    // One block's moving parts: a mesh each in the authored model's space (null for a part no element names), and the
    // placement and turning senses of each of the block's shapes
    private sealed record PartSet(ModelPart[] Parts, Mesh?[] Meshes, Matrix4x4[] Placements, Vector3[] Senses, Vector3 Middle);

    private readonly Dictionary<ushort, PartSet?> _sets = [];
    private readonly EntityInstanceBatch _batch = new();
    private readonly List<(Mesh Mesh, Matrix4x4 Model, EntityLightSample Light)> _posed = [];

    /// <summary>Draws the moving parts the camera can see into the entity pass.</summary>
    internal void Render(Camera camera, in PowerPartScene scene)
    {
        if (camera == null) return;
        var viewProj = camera.GetViewProjection();
        if (Gather(scene, new Frustum(viewProj), lit: true).Count == 0) return;

        foreach (var (mesh, model, light) in _posed)
            _batch.Add(mesh, owner.AtlasTexture, glows: false, new EntityInstance
            {
                Model = model, Mvp = model * viewProj, LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f),
            });
        owner.WorldShader.Use();
        owner.BindWorldTextures();
        owner.SetInstanced(true);
        owner.SetDrawEmissive(false);
        for (var i = 0; i < _batch.GroupCount; i++)
            _batch.DrawGroup(i, owner.EntityInstances);
        owner.SetInstanced(false);
        _batch.Clear();
    }

    /// <summary>
    /// Every moving part that reaches into <paramref name="frustum"/> with the matrix that poses it in the world, and,
    /// when <paramref name="lit"/>, the light of its block (one sample a block, at its middle). The list is reused by
    /// the next call. A recorded cell that no longer holds a block with parts (broken a moment ago, its chunk not yet
    /// remeshed) is skipped.
    /// </summary>
    internal List<(Mesh Mesh, Matrix4x4 Model, EntityLightSample Light)> Gather(in PowerPartScene scene, Frustum frustum,
        bool lit)
    {
        _posed.Clear();
        var margin = new Vector3(StationDisplayConfig.RotorReach);
        foreach (var chunk in scene.Chunks)
        {
            if (chunk.PartCells is not { } cells) continue;
            var origin = chunk.Position * Chunk.Size;
            if (!frustum.IntersectsAABB(origin - margin, origin + new Vector3(Chunk.Size) + margin)) continue;

            foreach (var index in cells)
            {
                var local = Chunk.LocalOfIdx(index);
                int x = (int)local.X, y = (int)local.Y, z = (int)local.Z;
                if (SetOf(chunk.GetLocalBlock(x, y, z)) is not { } set) continue;

                var corner = origin + local;
                var cell = ((int)corner.X, (int)corner.Y, (int)corner.Z);
                var shape = BlockType.ShapeIndex(chunk.GetLocalState(x, y, z), set.Placements.Length);
                var place = set.Placements[shape] * Matrix4x4.CreateTranslation(corner);
                var turn = scene.Power.NetworkAt(cell) is { } network ? network.Angle * network.RatioOf(cell) : 0f;
                var station = scene.Stations.StateAt(cell.Item1, cell.Item2, cell.Item3);
                var work = station != null ? station.Angle / MathF.Tau : scene.Motion.CycleAt(cell);
                var (load, unit) = (station?.Loaded01 ?? 0f, station?.Worked01 ?? 0f);
                var light = default(EntityLightSample);
                var sampled = !lit;
                for (var i = 0; i < set.Parts.Length; i++)
                {
                    if (set.Meshes[i] is not { } mesh) continue;
                    var part = set.Parts[i];
                    var drive = part.DriveAt(work, load, unit);
                    if (part.Motion == PartMotion.Grow && drive <= 0f) continue;
                    var model = PartPose.Local(part, turn, drive, set.Senses[shape]) * place;
                    if (!frustum.MayDraw(model, mesh.BoundsMin, mesh.BoundsMax)) continue;
                    if (!sampled)
                    {
                        light = owner.LightAt(corner + Vector3.Transform(set.Middle, set.Placements[shape]));
                        sampled = true;
                    }
                    _posed.Add((mesh, model, light));
                }
            }
        }
        return _posed;
    }

    // The block's part meshes and placements, built on first sight; null for a block whose model has no parts
    private PartSet? SetOf(ushort id)
    {
        if (_sets.TryGetValue(id, out var set)) return set;
        if (BlockType.ById[id] is { BakedModel: { Parts.Length: > 0 } model } type)
        {
            var meshes = new Mesh?[model.Parts.Length];
            var quads = new List<BakedQuad>();
            for (var i = 0; i < meshes.Length; i++)
            {
                quads.Clear();
                foreach (var quad in model.Quads)
                    if (quad.Part == i)
                        quads.Add(quad);
                if (quads.Count > 0) meshes[i] = Primitives.CreateBlockModel(gl, quads, center: Vector3.Zero);
            }
            var placements = new Matrix4x4[type.RotatedModels?.Length ?? 1];
            var senses = new Vector3[placements.Length];
            for (var shape = 0; shape < placements.Length; shape++)
            {
                placements[shape] = PartPose.Placement(type, shape);
                senses[shape] = PartPose.Senses(placements[shape]);
            }
            set = new PartSet(model.Parts, meshes, placements, senses, (type.Multiblock?.Size.Extent ?? Vector3.One) * 0.5f);
        }
        _sets[id] = set;
        return set;
    }

    /// <summary>Frees the part meshes.</summary>
    public void Dispose()
    {
        foreach (var set in _sets.Values)
        {
            if (set == null) continue;
            foreach (var mesh in set.Meshes)
                mesh?.Dispose();
        }
        _sets.Clear();
    }
}
