using System.Numerics;
using VoxelEngine.Particles.LavaStirs;

namespace VoxelEngine.Rendering;

/// <summary>
/// Uploads the lava disturbances to a world program (<c>uLavaStir*</c> in test-vertex.glsl and test-fragment.glsl): the
/// look once, and each frame the disturbances <see cref="LavaStirField"/> packed. The program must be bound. Render
/// thread only.
/// </summary>
internal static class LavaStirUniforms
{
    /// <summary>The one-time part: the level band, the lift's ceiling, the texture drag's cycle and the colors of the tears and the crust plates.</summary>
    internal static void Init(Shader program)
    {
        program.SetUniform("uLavaStirLevel", SurfaceShadingConfig.LavaStirLevelBlocks);
        program.SetUniform("uLavaStirCeiling", SurfaceShadingConfig.LavaStirCeiling);
        program.SetUniform("uLavaStirDrag", new Vector2(SurfaceShadingConfig.LavaStirDragCyclesPerSecond,
            SurfaceShadingConfig.LavaStirGradientScale));
        program.SetUniform("uLavaStirHot", SurfaceShadingConfig.LavaStirHotColor);
        program.SetUniform("uLavaStirCrust", SurfaceShadingConfig.LavaStirCrustColor);
        program.SetUniform("uLavaStirCrustDark", SurfaceShadingConfig.LavaStirCrustDarkColor);
    }

    /// <summary>The per-frame part: how many disturbances the lava takes and what each one does.</summary>
    internal static void Apply(Shader program, LavaStirField field)
    {
        program.SetUniform("uLavaStirCount", field.Count);
        if (field.Count == 0) return;
        program.SetUniformArray4("uLavaStirShape", SurfaceShadingConfig.LavaStirMax, field.Shapes);
        program.SetUniformArray4("uLavaStirFlow", SurfaceShadingConfig.LavaStirMax, field.Flows);
        program.SetUniformArray4("uLavaStirHeat", SurfaceShadingConfig.LavaStirMax, field.Heats);
    }
}
