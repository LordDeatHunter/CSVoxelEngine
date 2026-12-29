using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>How a ghost reads: how opaque it is, and the color mixed into it that no light touches, with its share.</summary>
internal readonly record struct GhostSweepStyle(float Opacity, Vector3 Color, float OwnLight)
{
    // sRGB-authored, decoded once: the world program blends in linear light
    /// <summary>A structure's blocks still wanted: pale, the block still read.</summary>
    internal static readonly GhostSweepStyle Wanted = new(HudConfig.GhostBlockOpacity,
        ColorSpace.SrgbToLinear(HudConfig.GhostBlockColor), HudConfig.GhostBlockOwnLight);

    /// <summary>What a building site still lacks: a blueprint blue that no ground, snow or built part passes for.</summary>
    internal static readonly GhostSweepStyle Unbuilt = new(HudConfig.UnbuiltOpacity,
        ColorSpace.SrgbToLinear(HudConfig.UnbuiltColor), HudConfig.UnbuiltOwnLight);
}

/// <summary>
/// The see-through draw of what could stand somewhere (a structure's missing blocks, a building site's missing parts) with
/// the world program, in two sweeps, depth and then color, so each pixel shows the nearest ghost face alone. It writes its
/// depth, so it goes after everything that may show through it. Render thread only.
/// </summary>
internal static class GhostSweeps
{
    internal static void Draw(GL gl, RenderManager owner, Mesh mesh, in Matrix4x4 model, in Matrix4x4 viewProj,
        in EntityLightSample light, in GhostSweepStyle look)
    {
        owner.WorldShader.Use();
        owner.BindWorldTextures();
        owner.SetDrawUniforms(model, model * viewProj, look.Opacity, light);
        // A share of it in a pale color no light touches, so it neither goes black at night nor passes for a real block. The
        // eye adaptation brightens the finished frame in the dark; divided out, that share stays the same there
        owner.SetDrawFilter(new Vector4(look.Color / owner.Lighting.EyeExposure, look.OwnLight), 1f);
        gl.Enable(EnableCap.DepthTest);
        gl.Enable(EnableCap.CullFace);
        gl.CullFace(TriangleFace.Back);

        gl.ColorMask(false, false, false, false);
        gl.DepthMask(true);
        mesh.Render();

        // The global depth function lets an equal depth through, so exactly the nearest faces blend
        gl.ColorMask(true, true, true, true);
        gl.DepthMask(false);
        gl.Enable(EnableCap.Blend);
        gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        mesh.Render();

        gl.DepthMask(true);
        gl.Disable(EnableCap.CullFace);
        gl.BindVertexArray(0);
        owner.SetDrawFilter(Vector4.Zero, 1f);
    }
}
