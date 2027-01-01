using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Effects.Surfaces;

namespace VoxelEngine.Rendering;

/// <summary>
/// The forcefield's uniforms on a world program: the film's look (<see cref="ForcefieldShimmer"/>) and what the altar's beam
/// does to it (<see cref="ForcefieldDissolve"/>) once, where it was struck every frame.
/// </summary>
internal static class ForcefieldUniforms
{
    /// <summary>The one-time part. A strength of 0 leaves the plain tile.</summary>
    internal static void Init(Shader program)
    {
        program.SetUniform("uForcefieldLayer", (float)ContentRegistry.RequireBlock("tower_forcefield").Top);
        program.SetUniform("uForcefield", SurfaceShadingConfig.ForcefieldStrength);
        program.SetUniform("uForcefieldColor",
            ColorSpace.SrgbToLinear(SurfaceShadingConfig.ForcefieldColor) * SurfaceShadingConfig.ForcefieldGlow);
        program.SetUniform("uForcefieldTerms", new Vector4(SurfaceShadingConfig.ForcefieldFilmAlpha,
            SurfaceShadingConfig.ForcefieldRimAlpha, SurfaceShadingConfig.ForcefieldHexAlpha, SurfaceShadingConfig.ForcefieldBandAlpha));
        program.SetUniform("uForcefieldCells", SurfaceShadingConfig.ForcefieldHexCellsPerBlock);
        program.SetUniform("uForcefieldFade",
            new Vector2(SurfaceShadingConfig.ForcefieldDetailFadeNearBlocks, SurfaceShadingConfig.ForcefieldDetailFadeFarBlocks));
        program.SetUniform("uForcefieldLight", ColorSpace.SrgbToLinear(TowerSceneConfig.LightColor) * TowerSceneConfig.LightGlow);
        program.SetUniform("uForcefieldRings", new Vector4(TowerSceneConfig.RingSpeed, TowerSceneConfig.RingSpacing,
            TowerSceneConfig.RingAlpha, TowerSceneConfig.DissolveEdgeShare));
        program.SetUniform("uForcefieldCharge", new Vector3(TowerSceneConfig.ChargeAlpha, TowerSceneConfig.ChargeHexAlpha,
            TowerSceneConfig.DissolveNoiseShare));
    }

    /// <summary>The per-frame part. The dissolve's progress goes up ready made, so its clock lives in one place.</summary>
    internal static void Apply(Shader program, ForcefieldHit hit)
    {
        program.SetUniform("uForcefieldHit", new Vector4(hit.At, hit.SinceHit));
        program.SetUniform("uForcefieldDissolve", new Vector2(hit.Reach, ForcefieldDissolve.Progress(hit.SinceHit)));
    }
}
