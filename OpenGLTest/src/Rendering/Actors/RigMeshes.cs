using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Entities;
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

    private RigMeshes(GL gl, PlayerRig rig, string[] partNames, Mesh[] meshes, uint texture, uint mask)
    {
        _gl = gl;
        _mask = mask;
        Rig = rig;
        PartNames = partNames;
        Meshes = meshes;
        Texture = texture;
    }

    public PlayerRig Rig { get; }
    public string[] PartNames { get; }
    public Mesh[] Meshes { get; }
    public uint Texture { get; }

    /// <summary>Builds the part meshes and uploads the skin of <paramref name="type"/>.</summary>
    public static RigMeshes Build(GL gl, EntityType type)
    {
        var rig = PlayerRig.FromBbmodel(type.Model);
        var byName = PlayerRig.BuildMeshes(gl, rig);
        var names = new string[byName.Count];
        byName.Keys.CopyTo(names, 0);
        Array.Sort(names, StringComparer.Ordinal);
        var meshes = new Mesh[names.Length];
        for (var i = 0; i < names.Length; i++)
            meshes[i] = byName[names[i]];
        var texture = TextureLoader.Upload(gl, rig.TexturePixels, rig.TextureWidth, rig.TextureHeight, srgb: true);
        var mask = 0u;
        if (type.EmissiveMaskPath is { } maskPath)
        {
            // A glowing kind's skin is registered, so every world draw that binds it glows through its mask
            mask = TextureLoader.LoadFromFile(gl, maskPath, srgb: false);
            EmissiveTextures.Register(texture, mask, type.Emissive);
        }
        return new RigMeshes(gl, rig, names, meshes, texture, mask);
    }

    /// <summary>The world matrix of part <paramref name="index"/> of <paramref name="mob"/> as the mob poses it
    /// (<see cref="RiggedMob.PartMatrix"/>), before its body effect.</summary>
    public Matrix4x4 PartMatrix(RiggedMob mob, int index) =>
        Release(mob, mob.PartMatrix(PartNames[index], Rig), Meshes[index], index);

    /// <summary>Release weapons separately from the hands, including in the shadow pass.</summary>
    public Matrix4x4 HeldMatrix(RiggedMob mob, EntityHeldItem item, Mesh mesh) =>
        Release(mob, item.Matrix(mob.Animation, Rig, mob.Feet, mob.Facing), mesh, Meshes.Length + item.ItemId);

    private static Matrix4x4 Release(RiggedMob mob, Matrix4x4 pose, Mesh mesh, int index) =>
        mob.IsDying && mob.ShedsBones
            ? BoneFall.Pose(pose, mesh.BoundsMin, mesh.BoundsMax, mob.Feet.Y, index, mob.DeathProgress, mob.DeathSeconds)
            : pose;

    public void Dispose()
    {
        foreach (var mesh in Meshes)
            mesh.Dispose();
        EmissiveTextures.Forget(Texture);
        _gl.DeleteTexture(Texture);
        if (_mask != 0) _gl.DeleteTexture(_mask);
    }
}
