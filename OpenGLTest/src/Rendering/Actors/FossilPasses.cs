using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Fossils;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation.Museum;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The skeletons on the museum pedestals, as far as their chunks are loaded: each part that is on one where it belongs, a
/// finished one as a single mesh, instanced, and lit by the world where it stands. They never move, so nothing is posed. While
/// the player holds a part, the ones still missing from the pedestals near by that would take it show as a faint pale body
/// (<see cref="RenderMissing"/>). The camera and the shadow pass gather the same pieces. Render thread only.
/// </summary>
internal sealed class FossilPasses : IDisposable
{
    // sRGB-authored, decoded once: the world program blends in linear light
    private static readonly Vector3 GhostColor = ColorSpace.SrgbToLinear(HudConfig.GhostBlockColor);

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly Dictionary<FossilSkeleton, FossilMeshes> _meshes = [];
    private readonly EntityInstanceBatch _batch = new();
    private readonly List<Piece> _pieces = [];
    private readonly List<Piece> _missing = [];

    /// <summary>One mesh to draw, with the point it is lit at.</summary>
    internal readonly record struct Piece(Mesh Mesh, uint Skin, Matrix4x4 Model, Vector3 LitAt);

    internal FossilPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        foreach (var skeleton in FossilRegistry.All) _meshes[skeleton] = new FossilMeshes(gl, skeleton);
    }

    /// <summary>What the frame's passes draw (set by the world renderer before them).</summary>
    internal IReadOnlyList<Pedestal> Scene { get; set; } = [];

    /// <summary>Draws every skeleton the camera sees into the entity pass.</summary>
    internal void Render(Camera camera)
    {
        var viewProj = camera.GetViewProjection();
        var pieces = Gather(new Frustum(viewProj));
        if (pieces.Count == 0) return;
        foreach (var piece in pieces)
        {
            var light = _owner.LightAt(piece.LitAt);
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

    /// <summary>Every mesh of the frame's skeletons inside <paramref name="frustum"/>. The list is the pass's own, good until
    /// the next call.</summary>
    internal IReadOnlyList<Piece> Gather(Frustum frustum)
    {
        _pieces.Clear();
        foreach (var pedestal in Scene)
        {
            if (pedestal.Skeleton is not { } skeleton || !_meshes.TryGetValue(skeleton, out var meshes)) continue;
            var (min, max) = pedestal.Bounds;
            // The feet stand in the plinth's own cells, below the space
            if (!frustum.IntersectsAABB(min - Vector3.UnitY, max)) continue;
            Add(_pieces, pedestal, meshes, pedestal.Bones, (min + max) * 0.5f);
        }
        return _pieces;
    }

    private static void Add(List<Piece> pieces, Pedestal pedestal, FossilMeshes meshes, int bones, Vector3 litAt)
    {
        var model = meshes.Skeleton.PlacedOn(pedestal.Type, pedestal.Anchor, pedestal.Facing);
        if (bones == meshes.Skeleton.Whole)
        {
            pieces.Add(new Piece(meshes.Whole, meshes.Skin, model, litAt));
            return;
        }
        for (var i = 0; i < meshes.Parts.Length; i++)
            if ((bones & (1 << i)) != 0)
                pieces.Add(new Piece(meshes.Parts[i], meshes.Skin, model, litAt));
    }

    /// <summary>Draws the bones still missing from the pedestals near by that <paramref name="held"/>, or
    /// <paramref name="offhand"/>, is a part for. They write their depth, so they go after everything that may show through
    /// them.</summary>
    internal void RenderMissing(Camera camera, ushort held, ushort offhand)
    {
        if (Scene.Count == 0 || (FossilRegistry.OfPart(held) ?? FossilRegistry.OfPart(offhand)) is not { } skeleton
            || !_meshes.TryGetValue(skeleton, out var meshes)) return;
        _missing.Clear();
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        foreach (var pedestal in Scene)
        {
            if (pedestal.Type.Id != skeleton.PedestalId || (pedestal.Skeleton != null && pedestal.Skeleton != skeleton)) continue;
            var (min, max) = pedestal.Bounds;
            if (Vector3.Distance(Vector3.Clamp(camera.RenderEye, min, max), camera.RenderEye) > MuseumConfig.GhostBlocks
                || !frustum.IntersectsAABB(min - Vector3.UnitY, max)) continue;
            Add(_missing, pedestal, meshes, skeleton.Whole & ~pedestal.Bones, (min + max) * 0.5f);
        }
        if (_missing.Count == 0) return;

        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror: false);
        _owner.Units.BindUnit(0, TextureTarget.Texture2DArray, meshes.Skin);
        _owner.SetDrawFilter(new Vector4(GhostColor / _owner.Lighting.EyeExposure, MuseumConfig.GhostOwnLight), 1f);
        _gl.Enable(EnableCap.DepthTest);

        // Depth and then color, so each pixel shows the nearest ghost face alone
        _gl.ColorMask(false, false, false, false);
        _gl.DepthMask(true);
        DrawMissing(viewProj);
        _gl.ColorMask(true, true, true, true);
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        DrawMissing(viewProj);

        _gl.DepthMask(true);
        _gl.BindVertexArray(0);
        _owner.SetDrawFilter(Vector4.Zero, 1f);
        _owner.BindEntityTextures(mirror: false);
    }

    private void DrawMissing(in Matrix4x4 viewProj)
    {
        foreach (var piece in _missing)
        {
            var light = _owner.LightAt(piece.LitAt);
            if (light.Block < HudConfig.GhostBlockLightFloor) light = light with { Block = HudConfig.GhostBlockLightFloor };
            _owner.SetDrawUniforms(piece.Model, piece.Model * viewProj, MuseumConfig.GhostOpacity, light);
            piece.Mesh.Render();
        }
    }

    /// <summary>Frees the skeletons.</summary>
    public void Dispose()
    {
        foreach (var meshes in _meshes.Values) meshes.Dispose();
    }
}
