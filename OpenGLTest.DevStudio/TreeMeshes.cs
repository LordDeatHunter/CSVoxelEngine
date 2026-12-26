using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Graphics;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The TREES section's meshes: a <see cref="TreePreviewState"/>'s ground and grown tree, meshed by the real chunk mesher
/// through <see cref="CellBatchMesher"/>. They are built again only when <see cref="TreePreviewState.Version"/> moved, so a
/// slider drag costs at most one rebuild a rendered frame. Render thread only.
/// </summary>
internal sealed class TreeMeshes(GL gl) : IDisposable
{
    private readonly List<Mesh> _meshes = [];
    private int _version = -1;

    /// <summary>The meshes of <paramref name="state"/>'s cells as they stand now.</summary>
    internal IReadOnlyList<Mesh> Of(TreePreviewState state)
    {
        if (state.Version == _version) return _meshes;
        Rebuild(state.MeshCells);
        _version = state.Version;
        return _meshes;
    }

    private void Rebuild(IReadOnlyList<TreeCell> cells)
    {
        Dispose();
        var translucent = 0;
        foreach (var data in CellBatchMesher.Build(cells))
        {
            translucent += data.TranslucentVertices.Count;
            if (data.Vertices.Count == 0) continue;
            ToDisplaySpaceTint(data.Vertices);
            _meshes.Add(new Mesh(gl, CollectionsMarshal.AsSpan(data.Vertices),
                CollectionsMarshal.AsSpan(data.Indices)));
        }
        // Trees and grass mesh no translucent geometry; if a species ever does, say so rather than
        // silently leaving it out of the preview.
        if (translucent > 0)
            Log.Warn($"Tree preview: {translucent} translucent vertices are not drawn.");
    }

    // The chunk mesher bakes a biome tint as a *linear* multiplier against the decoded gray of the
    // textureless tiles (BiomeTint.VertexTint). The debugger samples its atlas undecoded and never
    // encodes, so that multiplier would lift a tinted face about three times too bright here. Rebake
    // it so the gray texel times Gain lands on the color the game displays: encode(grayLin * v * Gain).
    private static void ToDisplaySpaceTint(List<Vertex> vertices)
    {
        var grayLinear = ColorSpace.SrgbToLinear(SurfaceShadingConfig.BiomeTintTextureGray) * BiomeTint.Gain;
        var grayDisplay = SurfaceShadingConfig.BiomeTintTextureGray * BiomeTint.Gain;
        var span = CollectionsMarshal.AsSpan(vertices);
        for (var i = 0; i < span.Length; i++)
        {
            ref var v = ref span[i];
            if (!v.IsBiomeTinted) continue;
            var c = v.PackedColor;
            var r = Rebake(c & 0xFF);
            var g = Rebake((c >> 8) & 0xFF);
            var b = Rebake((c >> 16) & 0xFF);
            v.PackedColor = (c & 0xFF000000u) | r | (g << 8) | (b << 16);
        }

        uint Rebake(uint channel)
        {
            var display = ColorSpace.LinearToSrgb(channel / 255f * grayLinear) / grayDisplay;
            return (uint)Math.Clamp(MathF.Round(display * 255f), 0f, 255f);
        }
    }

    public void Dispose()
    {
        foreach (var mesh in _meshes) mesh.Dispose();
        _meshes.Clear();
    }
}
