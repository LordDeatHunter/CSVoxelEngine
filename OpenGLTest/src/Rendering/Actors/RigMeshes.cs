using System;
using Silk.NET.OpenGL;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Graphics;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// One clip-animated entity kind's GL side: its rig, one mesh per Blockbench group and its skin,
/// built once from the content load's parse (<see cref="EntityType.Model"/>). The part names are
/// every rig group, ordinal-sorted, so a group the file adds beyond the required ones draws too;
/// <see cref="Meshes"/> is index-aligned with them. Render thread only.
/// </summary>
internal sealed class RigMeshes : IDisposable
{
    private readonly GL _gl;

    // The skin's emissive mask, 0 for a kind that does not glow
    private readonly uint _mask;

    private RigMeshes(GL gl, RigSkeleton skeleton, Mesh[] meshes, uint texture, uint mask)
    {
        _gl = gl;
        _mask = mask;
        Skeleton = skeleton;
        Meshes = meshes;
        Texture = texture;
    }

    /// <summary>The rig's parts by index, and how they are posed.</summary>
    public RigSkeleton Skeleton { get; }

    public PlayerRig Rig => Skeleton.Rig;
    public string[] PartNames => Skeleton.Names;
    public Mesh[] Meshes { get; }
    public uint Texture { get; }

    /// <summary>The kind's <see cref="RigSkeleton.Reach"/> with all it can carry, NaN until <see cref="MobPasses"/>
    /// worked it out.</summary>
    public float Reach { get; set; } = float.NaN;

    /// <summary>Builds the part meshes and uploads the skin of <paramref name="type"/>.</summary>
    public static RigMeshes Build(GL gl, EntityType type)
    {
        var rig = PlayerRig.FromBbmodel(type.Model);
        var byName = PlayerRig.BuildMeshes(gl, rig);
        var skeleton = new RigSkeleton(rig);
        var meshes = Array.ConvertAll(skeleton.Names, name => byName[name]);
        var texture = TextureLoader.Upload(gl, rig.TexturePixels, rig.TextureWidth, rig.TextureHeight, srgb: true);
        var mask = 0u;
        if (type.EmissiveMaskPath is { } maskPath)
        {
            // A glowing kind's skin is registered, so every world draw that binds it glows through its mask
            mask = TextureLoader.LoadFromFile(gl, maskPath, srgb: false);
            EmissiveTextures.Register(texture, mask, type.Emissive);
        }
        return new RigMeshes(gl, skeleton, meshes, texture, mask);
    }

    public void Dispose()
    {
        foreach (var mesh in Meshes)
            mesh.Dispose();
        EmissiveTextures.Forget(Texture);
        _gl.DeleteTexture(Texture);
        if (_mask != 0) _gl.DeleteTexture(_mask);
    }
}
