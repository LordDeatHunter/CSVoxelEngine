using System.Numerics;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Graphics;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Rendering;

/// <summary>
/// One CHUNK_DRAW variant of the world program and the uniform locations <see cref="RenderManager"/> and the chunk
/// passes write on it, resolved once. <c>uModel</c>/<c>uMVP</c>/<c>uAlpha</c> do not exist there (the vertex stage
/// takes them from the SSBO), so only the view-projection, the SSBO base index and the frame arrays are resolved.
/// <see cref="RenderManager"/> builds two: <see cref="RenderManager.OpaqueChunks"/> (the opaque chunk, LOD and mirror
/// passes, compiled with <c>OPAQUE_ONLY</c>) and <see cref="RenderManager.TranslucentChunks"/> (water and glass).
/// Render thread only.
/// </summary>
internal sealed class ChunkWorldProgram(Shader shader)
{
    private readonly int _locViewProj = shader.GetUniformLocation("uViewProj");
    private readonly int _locDrawBase = shader.GetUniformLocation("uDrawBase");
    private readonly int _locSceneStale = shader.GetUniformLocation("uWaterSceneStale");

    internal Shader Shader => shader;
    internal int[] LocPointPos { get; } = shader.GetUniformArrayLocations("uPointPos", LightingConfig.MaxPointLights);
    internal int[] LocPointColor { get; } = shader.GetUniformArrayLocations("uPointColor", LightingConfig.MaxPointLights);
    internal int[] LocBlockLightPalette { get; } =
        shader.GetUniformArrayLocations("uBlockLightPalette", BlockLightPalette.MaxSlots);

    /// <summary>Binds the program and sets the pass's view-projection.</summary>
    internal void Use(in Matrix4x4 viewProj)
    {
        shader.Use();
        shader.SetUniform(_locViewProj, viewProj);
    }

    /// <summary>Whether the scene copy is not this frame's, so near water draws its far look, which reads none. The
    /// program has to be bound.</summary>
    internal void SetSceneStale(bool stale) => shader.SetUniform(_locSceneStale, stale ? 1f : 0f);

    /// <summary>Issues the pass <paramref name="draws"/> has gathered since its last <c>BeginPass</c>.</summary>
    internal void Draw(ChunkDrawBatch draws, uint vao) => draws.Draw(vao, shader, _locDrawBase);

    /// <summary>Issues <paramref name="count"/> of the current pass's commands from its
    /// <paramref name="passOffset"/>-th on (<see cref="ChunkDrawBatch.DrawRange"/>).</summary>
    internal void DrawRange(ChunkDrawBatch draws, uint vao, int passOffset, int count) =>
        draws.DrawRange(vao, shader, _locDrawBase, passOffset, count);
}
