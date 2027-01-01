using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Particles.Collapse;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The figures of the Lost Garden's statues, over the plinths their blocks draw: each posed (<see cref="StatuePose"/>), lit
/// by the world where it stands, cracked and shaking in its last tremor, with the item it holds upright in its hands; and
/// the pieces of those that broke (<see cref="BoneFall"/>). One instanced draw a part, so tens of them cost little, and one
/// out of view is never posed. The camera and the shadow pass gather the same figures. Render thread only.
/// </summary>
internal sealed class StatuePasses : IDisposable
{
    // The box a standing figure stays inside, from the middle of its floor
    private static readonly Vector3 FigureMin = new(-0.8f, 0f, -0.8f);
    private static readonly Vector3 FigureMax = new(0.8f, 2.4f, 0.8f);

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly RigSkeleton? _skeleton;
    private readonly Mesh[] _meshes = [];
    private readonly Matrix4x4[] _parts = [];
    private readonly uint _skin;
    private readonly uint _crackedSkin;
    private readonly EntityInstanceBatch _batch = new();
    private readonly List<Piece> _pieces = [];

    /// <summary>One mesh to draw, with the point it is lit at.</summary>
    internal readonly record struct Piece(Mesh Mesh, uint Skin, Matrix4x4 Model, Vector3 LitAt);

    internal StatuePasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        if (!StatueModel.IsLoaded) return;
        var figure = StatueModel.Figure;
        var byName = PlayerRig.BuildMeshes(gl, figure);
        _skeleton = new RigSkeleton(figure);
        _meshes = Array.ConvertAll(_skeleton.Names, name => byName[name]);
        _parts = new Matrix4x4[_meshes.Length];
        _skin = TextureLoader.Upload(gl, figure.TexturePixels, figure.TextureWidth, figure.TextureHeight, srgb: true);
        _crackedSkin = TextureLoader.Upload(gl, StatueModel.CrackedSkin(figure), figure.TextureWidth, figure.TextureHeight, srgb: true);
    }

    /// <summary>What the frame's passes draw (set by the world renderer before them): the statues, and the broken ones where
    /// there is a show.</summary>
    internal (GardenStatues Statues, StatueCrumbleEffects? Crumbles)? Scene { get; set; }

    /// <summary>Draws every figure the camera sees into the entity pass.</summary>
    internal void Render(Camera camera)
    {
        var viewProj = camera.GetViewProjection();
        Draw(Gather(new Frustum(viewProj), camera.Position), viewProj);
    }

    /// <summary>Every mesh of the frame's statues inside <paramref name="frustum"/> and in range of <paramref name="eye"/>.
    /// The list is the pass's own, good until the next call.</summary>
    internal IReadOnlyList<Piece> Gather(Frustum frustum, Vector3 eye)
    {
        _pieces.Clear();
        if (_skeleton == null || Scene is not { } scene) return _pieces;
        const float reach = GardenStatueConfig.DrawDistance * GardenStatueConfig.DrawDistance;
        foreach (var statue in scene.Statues.All)
        {
            if (Vector3.DistanceSquared(statue.Floor, eye) > reach
                || !frustum.IntersectsAABB(statue.Floor + FigureMin, statue.Floor + FigureMax)
                || !scene.Statues.Stands(statue)) continue;
            AddFigure(StatueLook.Of(statue), statue.HeldId, statue.HeldFor);
        }
        if (scene.Crumbles != null && _owner.LightSource is { } chunks)
            foreach (var broken in scene.Crumbles.Breaks) AddBroken(broken, chunks);
        return _pieces;
    }

    private void AddFigure(in StatueLook look, ushort heldId, float heldFor)
    {
        var skin = look.IsCracked ? _crackedSkin : _skin;
        var middle = look.Floor + Vector3.UnitY;
        _skeleton!.Pose(look.Pose, look.Root, _parts);
        for (var i = 0; i < _meshes.Length; i++) _pieces.Add(new Piece(_meshes[i], skin, _parts[i], middle));
        if (heldId != 0 && TryItem(heldId, out var item, out var texture))
            _pieces.Add(new Piece(item, texture, look.HeldMatrix(item.BoundsMin, item.BoundsMax, heldFor), middle));
    }

    private bool TryItem(ushort id, out Mesh mesh, out uint texture)
    {
        if (ItemRegistry.IsItem(id)) return _owner.ItemMeshes.TryGetShape(id, out mesh, out texture);
        texture = _owner.AtlasTexture;
        mesh = _owner.BlockCubes.Get(id)!;
        return mesh != null;
    }

    private void AddBroken(StatueBreak broken, ChunkManager chunks)
    {
        if (broken.Pieces == null)
        {
            _skeleton!.Pose(broken.Look.Pose, broken.Look.Root, _parts);
            broken.Pieces = new BoneFall[_meshes.Length];
            for (var i = 0; i < _meshes.Length; i++)
                broken.Pieces[i] = new BoneFall(_parts[i], _meshes[i].BoundsMin, _meshes[i].BoundsMax, i);
        }
        var progress = MathUtils.Clamp01(broken.Age / GardenStatueConfig.PieceSeconds);
        for (var i = 0; i < _meshes.Length; i++)
            _pieces.Add(new Piece(_meshes[i], _crackedSkin, broken.Pieces[i].Pose(chunks, progress, GardenStatueConfig.PieceSeconds),
                broken.Look.Floor + Vector3.UnitY));
    }

    private void Draw(IReadOnlyList<Piece> pieces, in Matrix4x4 viewProj)
    {
        if (pieces.Count == 0) return;
        // The pieces of one figure follow each other and share their light
        var litAt = pieces[0].LitAt;
        var light = _owner.LightAt(litAt);
        foreach (var piece in pieces)
        {
            if (piece.LitAt != litAt)
            {
                litAt = piece.LitAt;
                light = _owner.LightAt(litAt);
            }
            _batch.Add(piece.Mesh, piece.Skin, glows: false, new EntityInstance
            {
                Model = piece.Model, Mvp = piece.Model * viewProj, LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f),
            });
        }
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror: false);
        _owner.SetInstanced(true);
        _owner.SetDrawEmissive(false);
        for (var i = 0; i < _batch.GroupCount; i++)
        {
            _owner.Units.BindUnit(0, TextureTarget.Texture2DArray, _batch.StateOf(i).Texture);
            _batch.DrawGroup(i, _owner.EntityInstances);
        }
        _owner.SetInstanced(false);
        _batch.Clear();
        _owner.BindEntityTextures(mirror: false);
    }

    /// <summary>Frees the meshes and the skins.</summary>
    public void Dispose()
    {
        foreach (var mesh in _meshes) mesh.Dispose();
        foreach (var skin in (ReadOnlySpan<uint>)[_skin, _crackedSkin])
            if (skin != 0)
                _gl.DeleteTexture(skin);
    }
}
