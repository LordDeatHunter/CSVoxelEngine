using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Rendering.Actors;

/// <summary>One wearer's skirt: the style's cloth, laid anew over the legs whenever their pose changed
/// (<see cref="SkirtDrape"/>). Render thread only.</summary>
internal sealed class SkirtMesh : IDisposable
{
    private readonly Vertex[] _vertices;
    // The cloth's points as they were modeled, each once, and which of them every vertex is
    private readonly Vector3[] _rest;
    private readonly Vector3[] _placed;
    private readonly int[] _pointOf;
    private SkirtDrape? _shown;

    /// <summary>What is drawn, with the matrix of <see cref="SkirtDrape.Part"/>.</summary>
    internal Mesh Mesh { get; }

    internal SkirtMesh(GL gl, PlayerRig.RigPart cloth)
    {
        (_vertices, _rest, _pointOf) = Points(cloth);
        _placed = new Vector3[_rest.Length];
        var indices = new ushort[_vertices.Length];
        for (var i = 0; i < indices.Length; i++) indices[i] = checked((ushort)i);
        Mesh = new Mesh(gl, _vertices, indices);
    }

    // Three vertices of its own per triangle, so each keeps its flat normal
    private static (Vertex[] Vertices, Vector3[] Modeled, int[] PointOf) Points(PlayerRig.RigPart cloth)
    {
        var (baked, indices) = PlayerRig.Bake(cloth, Matrix4x4.Identity);
        var vertices = indices.ConvertAll(i => baked[i]).ToArray();
        var rest = new List<Vector3>();
        var seen = new Dictionary<Vector3, int>();
        var pointOf = new int[vertices.Length];
        for (var i = 0; i < vertices.Length; i++)
        {
            if (!seen.TryGetValue(vertices[i].Position, out pointOf[i]))
            {
                seen[vertices[i].Position] = pointOf[i] = rest.Count;
                rest.Add(vertices[i].Position);
            }
        }
        return (vertices, [.. rest], pointOf);
    }

    /// <summary>Lays the cloth over the legs of <paramref name="body"/> as <paramref name="drape"/> has them.</summary>
    internal void Lay(PlayerRig body, in SkirtDrape drape)
    {
        if (_shown == drape) return;
        _shown = drape;
        var (hip, knee) = (body.Parts["ThighR"].Pivot, body.Parts["ShinR"].Pivot);
        for (var i = 0; i < _rest.Length; i++) _placed[i] = drape.Place(_rest[i], hip.X, hip.Y - knee.Y, knee.Y);

        for (var i = 0; i < _vertices.Length; i += 3)
        {
            var (a, b, c) = (_placed[_pointOf[i]], _placed[_pointOf[i + 1]], _placed[_pointOf[i + 2]]);
            var normal = Vector3.Cross(b - a, c - a);
            var length = normal.Length();
            (_vertices[i].Position, _vertices[i + 1].Position, _vertices[i + 2].Position) = (a, b, c);
            if (length < 1e-9f) continue;
            foreach (ref var vertex in _vertices.AsSpan(i, 3)) vertex.SetModelNormal(normal / length);
        }
        Mesh.Update(_vertices);
    }

    public void Dispose() => Mesh.Dispose();
}
