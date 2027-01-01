using System;
using System.Collections.Generic;
using System.Runtime.Intrinsics;

namespace VoxelEngine.Chunks.Culling;

/// <summary>
/// What the per-frame chunk passes test of every <see cref="ChunkRenderLists.Renderable"/> chunk, in flat arrays that run
/// beside that list, so a pass looks at eight chunks at a time and touches a <see cref="Chunk"/> object only once it draws
/// it: the box corner, whether the chunk has opaque geometry and may cast a shadow, and its cave-cull cell
/// (<see cref="MeshedChunkWindow.CellOf"/>). <see cref="ChunkRenderLists"/> writes a chunk's row on every mesh change
/// and moves it with the list's swap-remove. Main thread only.
/// </summary>
internal sealed class ChunkCullTable(List<Chunk> chunks)
{
    /// <summary>How many rows one <see cref="Corners"/> read covers.</summary>
    internal const int Lanes = 8;

    /// <summary>The chunk has an opaque mesh.</summary>
    internal const int Opaque = 1;

    /// <summary>The chunk has an opaque mesh the sun can reach (see <see cref="MayCast"/>).</summary>
    internal const int Casts = 2;

    private float[] _x = [], _y = [], _z = [];
    private int[] _flags = [], _cells = [];

    /// <summary>The chunks the rows describe, by row.</summary>
    internal List<Chunk> Chunks => chunks;

    /// <summary>How many rows there are.</summary>
    internal int Count => chunks.Count;

    /// <summary>The cave-cull cell of a row's chunk.</summary>
    internal int CellAt(int row) => _cells[row];

    /// <summary>Writes the row of the chunk at <see cref="Chunk.RenderIndex"/>, new or remeshed.</summary>
    internal void Write(Chunk chunk)
    {
        var row = chunk.RenderIndex;
        if (row >= _x.Length) Grow(row + 1);
        _x[row] = chunk.WorldMin.X;
        _y[row] = chunk.WorldMin.Y;
        _z[row] = chunk.WorldMin.Z;
        _flags[row] = (chunk.HasMesh ? Opaque : 0) | (MayCast(chunk) ? Casts : 0);
        _cells[row] = MeshedChunkWindow.CellOf((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z);
    }

    /// <summary>Follows the list's swap-remove: the row at <paramref name="from"/> becomes the row at
    /// <paramref name="to"/>.</summary>
    internal void Move(int from, int to)
    {
        _x[to] = _x[from];
        _y[to] = _y[from];
        _z[to] = _z[from];
        _flags[to] = _flags[from];
        _cells[to] = _cells[from];
    }

    /// <summary>
    /// Whether a chunk's opaque mesh can shadow anything. A cascade's ortho box is twice its radius wide and four times its
    /// radius deep, so its frustum admits every chunk of a column right down to bedrock, and a chunk whose top sits below
    /// the lowest surface height in its own 16x16 column is completely under the terrain: no sunlight reaches it. A
    /// 1-block margin keeps the surface block itself (and the face under it) in. Trees do poke above the surface, but
    /// only into the chunk ABOVE, whose own top is then above that column's surface height and so is never skipped.
    /// (Written as top + 1 &gt;= min rather than top &gt;= min - 1 so the int.MinValue sentinel on a chunk with no block
    /// data cannot wrap and cull everything.) A water-only chunk has no opaque mesh: fluids are no casters.
    /// </summary>
    internal static bool MayCast(Chunk chunk) => chunk.HasMesh && chunk.UpperBoundY + 1 >= chunk.SurfaceMinY;

    /// <summary>The low box corners of the rows from <paramref name="row"/> on, a multiple of <see cref="Lanes"/>.</summary>
    internal (Vector256<float> X, Vector256<float> Y, Vector256<float> Z) Corners(int row) =>
        (Vector256.Create(_x, row), Vector256.Create(_y, row), Vector256.Create(_z, row));

    /// <summary>
    /// The lanes of <paramref name="mask"/> that are rows and whose chunk has every flag of <paramref name="flags"/>, as
    /// one bit a lane.
    /// </summary>
    internal uint Rows(int row, Vector256<float> mask, int flags)
    {
        var wanted = Vector256.Create(flags);
        var kept = mask.AsInt32() & Vector256.Equals(Vector256.Create(_flags, row) & wanted, wanted);
        var bits = Vector256.ExtractMostSignificantBits(kept);
        var left = Count - row;
        return left < Lanes ? bits & (1u << left) - 1 : bits;
    }

    // Kept a multiple of Lanes long, so the last read never runs past the arrays
    private void Grow(int rows)
    {
        var length = Math.Max(512, (rows + rows / 2 + Lanes - 1) / Lanes * Lanes);
        Array.Resize(ref _x, length);
        Array.Resize(ref _y, length);
        Array.Resize(ref _z, length);
        Array.Resize(ref _flags, length);
        Array.Resize(ref _cells, length);
    }
}
