using System.Numerics;
using VoxelEngine.Effects.Flora;

namespace VoxelEngine.Rendering;

/// <summary>
/// Uploads the bodies that push plants aside (<c>uFloraPush*</c> in test-vertex.glsl and shadow-vertex.glsl) to a world or
/// shadow program, as <see cref="FloraPushField"/> packed them. The program must be bound. Render thread only.
/// </summary>
internal static class FloraPushUniforms
{
    internal static void Apply(Shader program, FloraPushField field)
    {
        program.SetUniform("uFloraPushCount", field.Count);
        if (field.Count == 0) return;
        program.SetUniform("uFloraPushBounds", field.Bounds);
        program.SetUniform("uFloraPushShape", new Vector4(FloraPushConfig.ReachBlocks, FloraPushConfig.GapFadeBlocks,
            FloraPushConfig.LeanShare, FloraPushConfig.PressShare));
        program.SetUniformArray4("uFloraPushAt", FloraPushConfig.MaxBodies, field.At);
        program.SetUniformArray4("uFloraPushBody", FloraPushConfig.MaxBodies, field.Bodies);
    }
}
