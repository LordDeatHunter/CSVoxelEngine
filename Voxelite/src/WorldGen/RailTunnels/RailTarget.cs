using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Railway;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The chunk a railway stamp writes (world cells in, clipped to the chunk), and its keep-clear mask: the cells round
/// every track's bed where the rails, a cart and its rider go, which no dressing (a post, a lantern, a web, a crate)
/// may take. Owned by one stamp call on one worker thread.
/// </summary>
internal ref struct RailTarget
{
    // Half the width of the clear lane round a track's centerline, blocks
    private const float LaneHalfWidth = 0.9f;

    // Rows kept clear over the cell under the bed: the rails' row, the rider's, and the rider's head
    private const int ClearRows = 3;

    private readonly ushort[] _blocks;
    private readonly Span<bool> _keep;

    public byte[]? State;
    public readonly int X0, Y0, Z0;

    public RailTarget(ushort[] blocks, byte[]? state, int x0, int y0, int z0, Span<bool> keep)
    {
        _blocks = blocks;
        State = state;
        X0 = x0;
        Y0 = y0;
        Z0 = z0;
        _keep = keep;
        _keep.Clear();
    }

    public readonly bool Holds(int x, int y, int z) =>
        (uint)(x - X0) < Chunk.Size && (uint)(y - Y0) < Chunk.Size && (uint)(z - Z0) < Chunk.Size;

    /// <summary>Whether the column (x, z) lies within <paramref name="slack"/> cells of the chunk.</summary>
    public readonly bool Near(float x, float z, float slack) =>
        x >= X0 - slack && x <= X0 + Chunk.Size + slack && z >= Z0 - slack && z <= Z0 + Chunk.Size + slack;

    public readonly ushort At(int x, int y, int z) => _blocks[Chunk.Idx(x - X0, y - Y0, z - Z0)];

    /// <summary>Whether cell (x, y, z) is kept clear for a track.</summary>
    public readonly bool Kept(int x, int y, int z) => Holds(x, y, z) && _keep[Chunk.Idx(x - X0, y - Y0, z - Z0)];

    /// <summary>Writes a cell, assigning its state (the block id decides what the state byte means).</summary>
    public void Set(int x, int y, int z, ushort id, byte cellState = 0)
    {
        if (!Holds(x, y, z)) return;
        var index = Chunk.Idx(x - X0, y - Y0, z - Z0);
        _blocks[index] = id;
        if (State != null || cellState != 0) (State ??= new byte[Chunk.BlockCount])[index] = cellState;
    }

    /// <summary>Writes a dressing cell unless a track keeps it clear.</summary>
    public void Dress(int x, int y, int z, ushort id, byte cellState = 0)
    {
        if (!Kept(x, y, z)) Set(x, y, z, id, cellState);
    }

    /// <summary>Marks the clear lane round a track bed point (rows over the cell under it).</summary>
    public void KeepClear(Vector3 bed, Vector2 normal)
    {
        var ground = (int)MathF.Floor(bed.Y + TrackGraph.BodyLift) - 1;
        for (var across = -LaneHalfWidth; across <= LaneHalfWidth + 1e-3f; across += LaneHalfWidth / 3f)
        {
            var x = (int)MathF.Floor(bed.X + normal.X * across);
            var z = (int)MathF.Floor(bed.Z + normal.Y * across);
            for (var y = ground + 1; y <= ground + ClearRows; y++)
                if (Holds(x, y, z))
                    _keep[Chunk.Idx(x - X0, y - Y0, z - Z0)] = true;
        }
    }

    /// <summary>Marks the clear lane all along a span's curve.</summary>
    public void KeepClear(GeneratedSpan span)
    {
        var curve = new TrackCurve(span.Start, Heading(span.StartYaw, span.StartGrade), span.End, -Heading(span.EndYaw, span.EndGrade));
        for (var i = 0; i <= curve.Segments; i++)
        {
            var point = curve.Sample(i);
            if (!Near(point.X, point.Z, 2f)) continue;
            var direction = curve.Sample(Math.Min(curve.Segments, i + 1)) - curve.Sample(Math.Max(0, i - 1));
            var flat = new Vector2(direction.X, direction.Z);
            flat = flat.LengthSquared() > 1e-8f ? Vector2.Normalize(flat) : Vector2.UnitX;
            KeepClear(point, new Vector2(-flat.Y, flat.X));
        }
    }

    private static Vector3 Heading(float yaw, float grade) =>
        Vector3.Normalize(TrackHeading.Horizontal(yaw) + new Vector3(0f, grade, 0f));
}
