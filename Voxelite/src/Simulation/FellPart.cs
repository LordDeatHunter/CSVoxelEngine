using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Graphics;

namespace VoxelEngine.Simulation;

/// <summary>
/// One rigid piece of a felled <see cref="TopplingTree"/>: a set of its blocks, the body they fall
/// as and the meshes that draw them. A tree starts as one part; a segment that hits something breaks
/// off into a part of its own and the rest is rebuilt without it.
/// The CPU mesh is built on a worker (<see cref="TopplingTree.StartMesh"/>) and only taken in by
/// <see cref="PollMesh"/> on the main thread's update, so a whole frame (update and render) sees one
/// state: a part whose mesh is still building draws the mesh it had before (nothing for a new part).
/// </summary>
public sealed class FellPart : IDisposable
{
    private readonly Vector3 _pivot;
    private Task<List<ChunkMeshData>>? _pendingMesh;
    private IReadOnlyList<ChunkMeshData> _meshData = [];
    private readonly List<Mesh> _meshes = [];
    // Nothing to upload until a mesh has been taken in
    private bool _uploaded = true;

    internal List<int> Blocks { get; private set; }
    internal FellBody Body { get; private set; }

    /// <summary>The segments (<see cref="FellSegments"/>) that hit something hard since the tree last broke.</summary>
    internal HashSet<int> Struck { get; } = [];

    // pendingMesh: the part's mesh being built on a worker, or null for a part that is never drawn (a dedicated server's tree)
    internal FellPart(Vector3 pivot, List<int> blocks, FellBody body, Task<List<ChunkMeshData>>? pendingMesh)
    {
        _pivot = pivot;
        Blocks = blocks;
        Body = body;
        _pendingMesh = pendingMesh;
    }

    /// <summary>False until the part's latest mesh, built on its worker, has been taken in by <see cref="PollMesh"/>.</summary>
    internal bool MeshReady => _pendingMesh == null;

    /// <summary>Whether the part's latest mesh is done building (taken in or not).</summary>
    internal bool MeshBuilt => _pendingMesh is null or { IsCompleted: true };

    /// <summary>GPU meshes, uploaded lazily by <see cref="EnsureMesh"/> on first render; empty until then.</summary>
    public IReadOnlyList<Mesh> Meshes => _meshes;

    /// <summary>Model matrix of the part's pivot-relative mesh (row-vector convention like the other
    /// world draws, see SelectionPasses.RenderBlockPop).</summary>
    public Matrix4x4 Model => Body.ModelFor(_pivot);

    /// <summary>Where the part takes its light: just above its own middle. The mesh's origin is the tree's cut, which a
    /// loose piece can turn far under the ground, where it would be drawn black.</summary>
    public Vector3 LightPoint => Body.Center + new Vector3(0f, 0.5f, 0f);

    // The part lost blocks to pieces that broke off: new body, new mesh. The old GPU mesh (those included) stays
    // drawn under the new body, which starts in the old one's pose, until the new mesh is taken in
    internal void Rebuild(List<int> blocks, FellBody body, Task<List<ChunkMeshData>>? pendingMesh)
    {
        Blocks = blocks;
        Body = body;
        _pendingMesh = pendingMesh;
    }

    /// <summary>Takes in the worker's mesh once it is built (main thread, from <see cref="TopplingTree.PollMeshes"/>).
    /// A build that failed is logged and leaves the part undrawn rather than crashing the game.</summary>
    internal void PollMesh()
    {
        if (_pendingMesh is not { IsCompleted: true } done) return;
        _pendingMesh = null;
        if (done.IsCompletedSuccessfully)
            _meshData = done.Result;
        else
        {
            Log.WriteLine($"[fell] falling tree mesh failed: {done.Exception?.GetBaseException()}");
            _meshData = [];
        }
        _uploaded = false;
    }

    /// <summary>Uploads the taken-in meshes on first render (GL is only legal on the main thread), replacing the
    /// ones drawn before.</summary>
    public void EnsureMesh(GL gl)
    {
        if (_uploaded) return;
        _uploaded = true;

        DisposeMeshes();
        foreach (var data in _meshData)
        {
            if (data.Vertices.Count == 0) continue;
            _meshes.Add(new Mesh(gl,
                CollectionsMarshal.AsSpan(data.Vertices),
                CollectionsMarshal.AsSpan(data.Indices)));
        }
        // The CPU copy is on the GPU now
        _meshData = [];
    }

    private void DisposeMeshes()
    {
        foreach (var mesh in _meshes)
            mesh.Dispose();
        _meshes.Clear();
    }

    public void Dispose()
    {
        DisposeMeshes();
        GC.SuppressFinalize(this);
    }
}
