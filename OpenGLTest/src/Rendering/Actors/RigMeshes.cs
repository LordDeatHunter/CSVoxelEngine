using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Chunks;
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
    // Rig meshes outlive individual mobs. Let removal of a mob release its simulation too.
    private readonly ConditionalWeakTable<RiggedMob, Dictionary<int, BoneFall>> _falls = new();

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
    public Matrix4x4 PartMatrix(RiggedMob mob, int index, ChunkManager? chunks) =>
        Release(chunks, mob, mob.PartMatrix(PartNames[index], Rig), Meshes[index], index);

    /// <summary>Release weapons separately from the hands, including in the shadow pass.</summary>
    public Matrix4x4 HeldMatrix(RiggedMob mob, EntityHeldItem item, Mesh mesh, ChunkManager? chunks) =>
        Release(chunks, mob, item.Matrix(mob.Animation, Rig, mob.Feet, mob.Facing), mesh, Meshes.Length + item.ItemId);

    // Champion scale belongs to the initial world pose. Scaling a trajectory after its
    // sweep would move the contact point away from the face the piece actually struck.
    internal static bool Detached(RiggedMob mob, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] ChunkManager? chunks) =>
        mob.IsDying && mob.ShedsBones && chunks != null;

    private Matrix4x4 Release(ChunkManager? chunks, RiggedMob mob, Matrix4x4 pose, Mesh mesh, int index)
    {
        if (!Detached(mob, chunks)) return pose;
        var pieces = _falls.GetOrCreateValue(mob);
        if (!pieces.TryGetValue(index, out var piece))
        {
            piece = new BoneFall(pose * mob.BodyEffect(mob.Feet), mesh.BoundsMin, mesh.BoundsMax, index);
            pieces.Add(index, piece);
        }
        return piece.Pose(chunks, mob.DeathProgress, mob.DeathSeconds);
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
