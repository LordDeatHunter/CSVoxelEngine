using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.Effects.Garden;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.UI;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The Lost Gardens' draws in the entity pass: the cells of a gate or of thorn vines that move
/// (<see cref="GardenGateShow"/>, out of the chunk mesh meanwhile), each from its own block's model, the heart of an opening
/// gate as the pieces its tile is cut into (<see cref="GardenHeartShapes"/>), and the small keys floating in their rooms.
/// One mesh per block and per heart, built on first use. Render thread only.
/// </summary>
internal sealed class GardenPass(GL gl, RenderManager owner) : IDisposable
{
    // A warm amber (linear) mixed into a piece that gives off light, and the most of it
    private static readonly Vector3 WarmGlow = new(2.6f, 1.25f, 0.34f);
    private const float GlowShare = 0.62f;
    // The leaves standing behind an opening heart keep clear of the pieces cut from its front
    private const float BehindHeart = 0.95f;

    private readonly Dictionary<ushort, Mesh?> _cells = [];
    private readonly Dictionary<GardenGateKind, Mesh[]> _hearts = [];
    private ushort _keyBlock;

    internal void Render(Camera camera, GardenEffects? garden)
    {
        if (garden == null || (garden.Shows.Count == 0 && garden.Keys.Count == 0)) return;
        var viewProj = camera.GetViewProjection();
        owner.WorldShader.Use();
        owner.BindEntityTextures(mirror: false);
        foreach (var show in garden.Shows) RenderShow(show, viewProj);
        foreach (var key in garden.Keys)
        {
            Draw(KeyMesh, Matrix4x4.CreateScale(key.Scale) * Matrix4x4.CreateRotationY(key.Yaw)
                          * Matrix4x4.CreateTranslation(key.Position), viewProj, key.Position);
        }
        owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
    }

    private Mesh? KeyMesh
    {
        get
        {
            if (_keyBlock == 0) _keyBlock = ContentRegistry.RequireBlock("garden_key").Id;
            return CellMesh(_keyBlock);
        }
    }

    private void RenderShow(GardenGateShow show, in Matrix4x4 viewProj)
    {
        var shake = show.Shake;
        var turn = Matrix4x4.CreateRotationY(MathF.Atan2(show.Outward.X, show.Outward.Z));
        for (var i = 0; i < show.Cells.Length; i++)
        {
            var cell = show.Cells[i];
            var withered = show.WitheredAt(cell.Ring);
            if (withered >= 1f) continue;
            // Growing vines are green from the first leaf on
            var brown = show.Mode == GardenShowMode.Growing ? Vector4.Zero : GardenWither.BrownOf(withered);
            var opens = cell.Ring == 0 && show.Mode == GardenShowMode.Opening;
            var pose = GardenWither.PoseOf(withered, cell.X * 7 + cell.Y * 13 + cell.Z * 5);
            var place = turn * Matrix4x4.CreateTranslation(cell.Center + shake);
            owner.SetDrawLook(0f, brown, Vector4.Zero);
            // The heart's own block is cut up in front of it (below); behind it stand the leaves of its neighbors
            var body = opens ? show.Cells[0].Block : cell.Block;
            Draw(CellMesh(body), Matrix4x4.CreateScale(opens ? BehindHeart : 1f) * pose * place, viewProj, cell.Center);
            if (opens) RenderFrame(show, pose, place, viewProj, cell);
        }
        if (show.Mode == GardenShowMode.Opening) RenderHeart(show, turn, viewProj);
    }

    // The leaves round the heart on its two faces, withering with the cell
    private void RenderFrame(GardenGateShow show, in Matrix4x4 pose, in Matrix4x4 place, in Matrix4x4 viewProj, GardenShowCell cell)
    {
        var frame = HeartOf(show.Kind, cell.Block)[0];
        Draw(frame, pose * place, viewProj, cell.Center);
        Draw(frame, Matrix4x4.CreateRotationY(MathF.PI) * pose * place, viewProj, cell.Center);
    }

    // The pieces of the heart, the same on both faces of the gate
    private void RenderHeart(GardenGateShow show, in Matrix4x4 turn, in Matrix4x4 viewProj)
    {
        var cell = show.Cells[show.Cells.Length / 2];
        var pieces = HeartOf(show.Kind, cell.Block);
        owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
        for (var side = 0; side < 2; side++)
        {
            var place = Matrix4x4.CreateRotationY(side * MathF.PI) * turn * Matrix4x4.CreateTranslation(cell.Center);
            // Lit from the side it shows
            var at = cell.Center + show.Outward * (side == 0 ? 1f : -1f);
            for (var piece = 1; piece < pieces.Length; piece++)
                DrawPose(pieces[piece], GardenHeartMotion.PoseOf(show.Kind, piece, show.Time), place, viewProj, at);
            // The hand is on the outer side: there the key goes in
            if (side == 0 && show.Kind == GardenGateKind.Key)
                DrawPose(KeyMesh, GardenHeartMotion.KeyPose(show.Time), place, viewProj, at);
        }
        owner.SetDrawFilter(Vector4.Zero, 1f);
    }

    private void DrawPose(Mesh? mesh, in GardenPose pose, in Matrix4x4 place, in Matrix4x4 viewProj, Vector3 at)
    {
        if (!pose.Visible) return;
        owner.SetDrawFilter(new Vector4(WarmGlow, GlowShare * pose.Glow), 1f);
        Draw(mesh, pose.Model * place, viewProj, at);
    }

    private void Draw(Mesh? mesh, in Matrix4x4 model, in Matrix4x4 viewProj, Vector3 at)
    {
        if (mesh == null) return;
        owner.SetDrawUniforms(model, model * viewProj, 1f, owner.LightAt(at));
        mesh.Render();
    }

    // The block's own model about the middle of its cell; null for a block that draws none
    private Mesh? CellMesh(ushort block)
    {
        if (_cells.TryGetValue(block, out var mesh)) return mesh;
        return _cells[block] = BlockType.ById[block]?.BakedModel is { } model ? Primitives.CreateBlockModel(gl, model) : null;
    }

    private Mesh[] HeartOf(GardenGateKind kind, ushort block)
    {
        if (_hearts.TryGetValue(kind, out var pieces)) return pieces;
        var cut = GardenHeartShapes.Cut(kind, BlockType.ById[block]!.FaceTiles[1]);
        pieces = [.. cut.ConvertAll(quads => Primitives.CreateBlockModel(gl, quads, center: Vector3.Zero))];
        return _hearts[kind] = pieces;
    }

    /// <summary>Frees the meshes.</summary>
    public void Dispose()
    {
        foreach (var mesh in _cells.Values) mesh?.Dispose();
        foreach (var pieces in _hearts.Values)
            foreach (var piece in pieces) piece.Dispose();
    }
}
