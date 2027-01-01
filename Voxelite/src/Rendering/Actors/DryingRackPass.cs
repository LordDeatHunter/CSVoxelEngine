using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Stations;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// What hangs on a drying rack, an entity draw of the station pass: each peg's sprite by its stem, or a block (a cheese)
/// standing in the rope sling between the poles, the fresh thing until it is dry and then what it became. The catalyst
/// rubbed into a piece shows as crumbs on it. Owns the sling's mesh; render thread only.
/// </summary>
internal sealed class DryingRackPass(GL gl, RenderManager owner, StationPasses stations) : IDisposable
{
    // The turn from one crumb to the next that never lines them up (the golden angle), in radians
    private const float CrumbTurn = 2.39996f;

    private Mesh? _sling;

    /// <summary>Draws the load of the rack in the cell, turned to its facing.</summary>
    internal void Draw(Vector3 cell, RackState rack, int facing, Matrix4x4 viewProj, ref bool atlasBound)
    {
        var hang = rack.Hang;
        var yaw = KilnRenderer.OpeningYaw(facing);
        var light = owner.LightAt(cell + new Vector3(0.5f, 1.2f, 0.5f));
        for (var i = 0; i < hang.Count; i++)
        {
            var id = rack.ItemOn(i);
            if (id == 0 || stations.BindStationMesh(id, ref atlasBound) is not { } mesh) continue;
            var isBlock = !ItemRegistry.IsItem(id);
            var turn = yaw + hang.Turns[i];
            var middle = cell + hang.Pegs[facing][i] + new Vector3(0f, isBlock ? hang.Size * 0.5f : -hang.Size * 0.5f, 0f);
            var pose = isBlock ? Matrix4x4.CreateRotationY(turn) : SpritePose.HungByTheStem(turn);
            Put(mesh, Matrix4x4.CreateScale(hang.Size) * pose * Matrix4x4.CreateTranslation(middle), light, viewProj);
            if (isBlock) DrawSling(cell, yaw, light, viewProj, ref atlasBound);
            if (!rack.IsDry(i)) DrawCrumbs(rack, i, hang.Size, turn, middle, light, viewProj, ref atlasBound);
        }
    }

    private void DrawSling(Vector3 cell, float yaw, EntityLightSample light, Matrix4x4 viewProj, ref bool atlasBound)
    {
        stations.BindAtlas(ref atlasBound);
        _sling ??= Primitives.CreateBlockModel(gl, ModelBaker.Bake(ContentRegistry.ModelFiles!.Resolve("block/drying_rack_sling")));
        Put(_sling, Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(cell + new Vector3(0.5f)), light, viewProj);
    }

    // The crumbs of the catalyst rubbed in: on top of a block, right through a sprite so both its faces wear them
    private void DrawCrumbs(RackState rack, int peg, float size, float turn, Vector3 middle,
        EntityLightSample light, Matrix4x4 viewProj, ref bool atlasBound)
    {
        var count = rack.Pegs[peg].Catalyst * Config.DryingConfig.CrumbsPerUnit;
        if (count == 0 || rack.Profile.CrustId == 0) return;
        stations.BindAtlas(ref atlasBound);
        if (owner.BlockCubes.Get(rack.Profile.CrustId) is not { } crumb) return;
        var full = rack.RecipeOn(peg)!.CatalystCount * Config.DryingConfig.CrumbsPerUnit;
        var type = BlockType.ById[rack.Pegs[peg].InputId];
        var top = type?.BakedModel != null ? BlockCubeCache.MeshBounds(type).Max.Y * size : 0f;
        var across = Config.DryingConfig.CrumbSize * size;
        for (var i = 0; i < count; i++)
        {
            // A sunflower's spiral, filled from the middle out: even over the piece once it has all it takes
            var (sin, cos) = MathF.SinCos(i * CrumbTurn);
            var reach = Config.DryingConfig.CrumbReach * size * MathF.Sqrt((i + 0.5f) / full);
            var spot = new Vector2(cos, sin) * reach;
            var wide = across * (0.7f + 0.3f * (i % 3));
            var placed = type != null
                ? Matrix4x4.CreateScale(wide, across * 0.5f, across) * Matrix4x4.CreateRotationY(i)
                  * Matrix4x4.CreateTranslation(spot.X, top, spot.Y)
                : Matrix4x4.CreateScale(wide, across, SpritePose.HalfThickness(size, SpritePose.ItemSpriteFrame) * 2f + across * 0.5f)
                  * Matrix4x4.CreateRotationZ(i) * Matrix4x4.CreateTranslation(spot.X, spot.Y, 0f);
            Put(crumb, placed * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(middle), light, viewProj);
        }
    }

    private void Put(Mesh mesh, Matrix4x4 placed, EntityLightSample light, Matrix4x4 viewProj)
    {
        owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
        mesh.Render();
    }

    public void Dispose() => _sling?.Dispose();
}
