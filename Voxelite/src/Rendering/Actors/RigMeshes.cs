using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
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
    // Rig meshes outlive individual mobs. Let removal of a mob release its simulation too.
    private readonly ConditionalWeakTable<RiggedMob, Dictionary<int, BoneFall>> _falls = new();

    // The skin's emissive mask, 0 for a kind that does not glow
    private readonly uint _mask;

    // The same skin with nothing glowing on it, for a mob whose eyes are dark; the skin itself for a kind that never glows
    private readonly uint _dark;

    private RigMeshes(GL gl, RigSkeleton skeleton, Mesh[] meshes, uint texture, uint mask, uint dark)
    {
        _gl = gl;
        _mask = mask;
        _dark = dark;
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
        var dark = texture;
        if (type.EmissiveMaskPath is { } maskPath)
        {
            // A glowing kind's skin is registered, so every world draw that binds it glows through its mask
            mask = TextureLoader.LoadFromFile(gl, maskPath, srgb: false);
            EmissiveTextures.Register(texture, mask, type.Emissive);
            dark = TextureLoader.Upload(gl, rig.TexturePixels, rig.TextureWidth, rig.TextureHeight, srgb: true);
        }
        return new RigMeshes(gl, skeleton, meshes, texture, mask, dark);
    }

    /// <summary>The skin <paramref name="mob"/> wears now: the glowing one, or the dark one (<see cref="Mob.SkinGlows"/>).</summary>
    public uint SkinOf(Mob mob) => mob.SkinGlows ? Texture : _dark;

    /// <summary>The world matrix of part <paramref name="index"/> of <paramref name="mob"/>, before its body effect: where
    /// its pose (<paramref name="parts"/>, <see cref="RiggedMob.PoseFor"/>) puts it, or where it fell.</summary>
    public Matrix4x4 PartMatrix(RiggedMob mob, ReadOnlySpan<Matrix4x4> parts, int index, ChunkManager? chunks) =>
        Release(chunks, mob, parts[index], Meshes[index], index);

    /// <summary>Release weapons separately from the hands, including in the shadow pass.</summary>
    public Matrix4x4 HeldMatrix(RiggedMob mob, EntityHeldItem item, ReadOnlySpan<Matrix4x4> parts, Mesh mesh,
        ChunkManager? chunks) =>
        Release(chunks, mob, item.Matrix(Skeleton, parts), mesh, Meshes.Length + item.ItemId);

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
        if (_dark != Texture) _gl.DeleteTexture(_dark);
        if (_mask != 0) _gl.DeleteTexture(_mask);
    }
}
