using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The burnt sticks of the campfires: a black skin over each stick that has burned, thickening as its fuel runs out, and
/// the pieces a burnt-through stick crumbles into. The chunk still meshes the pile, so a burning fire never remeshes
/// it; a crumbling stick has left the cell and is drawn here alone. Render thread only.
/// </summary>
internal sealed class CharredStickPass(GL gl, RenderManager owner)
{
    private static readonly Vector4 CharTint = new(CampfireConfig.CharLinear, CampfireConfig.CharCover);

    internal void Render(Camera camera, CampfireManager campfires)
    {
        if (camera == null || !campfires.HasBurntSticks) return;
        // The log cube of the pile's own bark: under the char only its grain shows
        var mesh = owner.BlockCubes.Get(ContentRegistry.RequireBlock("oak_log").Id);
        if (mesh == null) return;

        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        owner.WorldShader.Use();
        owner.BindWorldTextures();
        gl.Enable(EnableCap.Blend);
        gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        owner.SetDrawLook(0f, CharTint, Vector4.Zero);

        // The skin leaves the depth to the stick under it, so what is drawn after meets the same pile lit or not
        gl.DepthMask(false);
        foreach (var (cell, stick, charred) in campfires.CharredView())
        {
            if (charred <= 0f || !StationPasses.InView(frustum, cell)) continue;
            var alpha = 1f - MathF.Pow(1f - charred, CampfireConfig.CharGamma);
            Draw(mesh, StickMatrix(cell, stick), viewProj, alpha, cell);
        }
        gl.DepthMask(true);

        foreach (var (cell, stick, progress) in campfires.CrumblingView())
        {
            if (progress >= 1f || !StationPasses.InView(frustum, cell)) continue;
            for (var i = 0; i < CampfireConfig.CrumblePieces; i++)
                Draw(mesh, PieceMatrix(cell, stick, i, progress), viewProj, 1f, cell);
        }
        owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
    }

    private void Draw(Mesh mesh, in Matrix4x4 model, in Matrix4x4 viewProj, float alpha, Vector3 cell)
    {
        owner.SetDrawUniforms(model, model * viewProj, alpha, owner.LightAt(cell + new Vector3(0.5f)));
        mesh.Render();
    }

    // The unit cube laid over a whole stick, a skin's breadth wider on every side
    private static Matrix4x4 StickMatrix(Vector3 cell, int stick)
    {
        var (size, center, yaw) = StickBox(cell, stick);
        return Matrix4x4.CreateScale(size + new Vector3(2f * CampfireConfig.CharSkin))
               * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(center);
    }

    // Piece `index` along the stick, `progress` (0..1) into its crumble: a pure function of both, so every client shows the
    // same fall from the time alone
    private static Matrix4x4 PieceMatrix(Vector3 cell, int stick, int index, float progress)
    {
        var (size, center, yaw) = StickBox(cell, stick);
        size += new Vector3(2f * CampfireConfig.CharSkin);
        // Three unrelated rolls a piece; any spread does
        var order = Roll(index, 0.618f);
        var side = Roll(index, 0.414f) * 2f - 1f;
        var tip = Roll(index, 0.732f) * 2f - 1f;

        var fall = MathUtils.Clamp01((progress - order * CampfireConfig.CrumbleStagger) / (1f - CampfireConfig.CrumbleStagger));
        var eased = MathUtils.EaseInQuad(fall);
        var scale = MathUtils.Lerp(1f, CampfireConfig.CrumbleEndScale, eased);
        var length = size.X / CampfireConfig.CrumblePieces;
        var along = (index + 0.5f) * length - size.X * 0.5f;
        var floor = cell.Y + size.Y * scale * 0.5f;
        return Matrix4x4.CreateScale(length * scale, size.Y * scale, size.Z * scale)
               * Matrix4x4.CreateRotationZ(tip * CampfireConfig.CrumbleTiltRadians * eased)
               * Matrix4x4.CreateTranslation(along, 0f, side * CampfireConfig.CrumbleScatterBlocks * eased)
               * Matrix4x4.CreateRotationY(yaw)
               * Matrix4x4.CreateTranslation(center with { Y = MathUtils.Lerp(center.Y, floor, eased) });
    }

    private static float Roll(int index, float step) => (index + 1) * step % 1f;

    private static (Vector3 Size, Vector3 Center, float Yaw) StickBox(Vector3 cell, int stick)
    {
        int x = (int)cell.X, z = (int)cell.Z;
        StackEmitter.BranchStick(x, z, BranchPileGenerator.VariantAt(x, z), stick, out var min, out var max,
            out _, out _, out _, out _);
        return (max - min, cell + (min + max) * 0.5f, BranchPileGenerator.YawAt(x, z, stick));
    }
}
