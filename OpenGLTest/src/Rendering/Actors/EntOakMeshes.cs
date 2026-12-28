using System;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Actors;

/// <summary>An <see cref="EntOakMesh"/> on the GPU; a part with nothing in it is null. Render thread only.</summary>
internal sealed class EntOakMeshes(GL gl, EntOakMesh mesh) : IDisposable
{
    /// <summary>The trunk and the branches.</summary>
    internal Mesh? Wood { get; } = Upload(gl, mesh.Wood);

    /// <summary>The leaf cubes.</summary>
    internal Mesh? Leaves { get; } = Upload(gl, mesh.Leaves);

    /// <summary>The fins of their fringe.</summary>
    internal Mesh? Fins { get; } = Upload(gl, mesh.Fins);

    private static Mesh? Upload(GL gl, EntOakMesh.Part part) => part.Indices.Count == 0
        ? null
        : new Mesh(gl, CollectionsMarshal.AsSpan(part.Vertices), CollectionsMarshal.AsSpan(part.Indices));

    public void Dispose()
    {
        Wood?.Dispose();
        Leaves?.Dispose();
        Fins?.Dispose();
    }
}
