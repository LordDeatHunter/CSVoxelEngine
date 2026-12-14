using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Player;
using VoxelEngine.Content.Models;
using VoxelEngine.Graphics;

namespace VoxelEngine.Entities;

/// <summary>
/// A runtime entity model: the elements parsed from a Blockbench project, baked into one
/// <see cref="Mesh"/> in model space (each part's pivot added back) plus the skin pixels. A
/// single model matrix places the whole entity, so there is no per-part posing — entity motion
/// and squish are expressed by the caller's transform instead.
/// </summary>
public sealed class EntityModel
{
    private readonly PlayerRig.RigPart _part;

    private EntityModel(BbmodelData data)
    {
        TexturePixels = data.TexturePixels!;
        TextureWidth = data.TextureWidth;
        TextureHeight = data.TextureHeight;
        _part = PlayerRig.Flatten(data);
    }

    /// <summary>Top-first RGBA skin, as the Blockbench project supplied it.</summary>
    public byte[] TexturePixels { get; }

    public int TextureWidth { get; }

    public int TextureHeight { get; }

    /// <summary>
    /// Loads a model and its skin. Entity models carry no required groups, so whatever the
    /// project authored is kept; a missing texture is a content error that names the file.
    /// </summary>
    public static EntityModel Load(string path) =>
        FromData(BbmodelLoader.Load(path, Array.Empty<string>()), path);

    /// <summary>
    /// Builds a model from an already parsed project (<see cref="EntityType.Variants"/>), so a
    /// renderer never parses a file twice. <paramref name="path"/> only names the file in errors.
    /// </summary>
    public static EntityModel FromData(BbmodelData data, string path)
    {
        RequireTexture(data, path);

        return new EntityModel(data);
    }

    /// <summary>
    /// Rest bounds of each rigid element in model space, including all joint and element rotations.
    /// </summary>
    public static IEnumerable<(Vector3 Min, Vector3 Max)> CubeBoxes(BbmodelData data)
    {
        foreach (var part in data.Parts.Values)
            foreach (var cube in part.Cubes)
                yield return (CubeMin(part, cube), CubeMax(part, cube));
    }

    /// <summary>Throws naming the file when a project carries no skin; an entity model needs one.</summary>
    internal static void RequireTexture(BbmodelData data, string path)
    {
        if (data.TexturePixels == null)
            throw new InvalidOperationException(
                $"Entity model '{path}' has no texture; add a 'textures' entry pointing at its skin.");
    }

    /// <summary>The model-space boxes of the baked cubes, in build order (test seam).</summary>
    internal IEnumerable<(Vector3 Min, Vector3 Max)> BakedBoxes()
    {
        foreach (var cube in _part.Cubes)
            yield return (cube.Min, cube.Max);
    }

    private static Vector3 CubeMin(BbmodelPart part, BbmodelCube cube) => cube.Min + part.Pivot;

    private static Vector3 CubeMax(BbmodelPart part, BbmodelCube cube) => cube.Max + part.Pivot;

    /// <summary>Builds the one mesh a draw needs. The caller owns and disposes it.</summary>
    public Mesh BuildMesh(GL gl) => PlayerRig.BuildTransformedMesh(gl, _part, Matrix4x4.Identity);
}
