using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Fossils;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One dinosaur's skeleton on the GPU: a mesh for each part, all in the skeleton's own space, and one of the whole of
/// it, so a finished skeleton is a single draw. Render thread only.</summary>
internal sealed class FossilMeshes : IDisposable
{
    private readonly GL _gl;

    internal FossilMeshes(GL gl, FossilSkeleton skeleton)
    {
        _gl = gl;
        Skeleton = skeleton;
        List<Vertex> all = [];
        List<uint> indices = [];
        Parts = Array.ConvertAll(skeleton.Bones, bone =>
        {
            var part = skeleton.Rig.Parts[bone];
            var (vertices, own) = PlayerRig.Bake(part, Matrix4x4.CreateTranslation(part.Pivot));
            var first = (uint)all.Count;
            all.AddRange(vertices);
            indices.AddRange(own.Select(index => first + index));
            return new Mesh(gl, CollectionsMarshal.AsSpan(vertices), CollectionsMarshal.AsSpan(own));
        });
        Whole = new Mesh(gl, CollectionsMarshal.AsSpan(all), CollectionsMarshal.AsSpan(indices));
        Skin = TextureLoader.Upload(gl, skeleton.Rig.TexturePixels, skeleton.Rig.TextureWidth, skeleton.Rig.TextureHeight, srgb: true);
    }

    /// <summary>The dinosaur.</summary>
    internal FossilSkeleton Skeleton { get; }

    /// <summary>The parts, as <see cref="FossilSkeleton.Parts"/> lists them.</summary>
    internal Mesh[] Parts { get; }

    /// <summary>Every part as one mesh.</summary>
    internal Mesh Whole { get; }

    /// <summary>The texture of all of them.</summary>
    internal uint Skin { get; }

    /// <summary>Frees the meshes and the skin.</summary>
    public void Dispose()
    {
        foreach (var part in Parts) part.Dispose();
        Whole.Dispose();
        _gl.DeleteTexture(Skin);
    }
}
