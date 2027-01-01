using System.Numerics;

namespace VoxelEngine.Content.Stations;

/// <summary>How a drying rack's load hangs when so many pieces of its kind fit on it.</summary>
/// <param name="Size">The size a piece is drawn at, in blocks: 1 is a block's own size.</param>
/// <param name="Pegs">Where each piece hangs, by the rack's facing and then by peg, in the cell (0..1): the point a sprite's
/// stem is tied to, or the middle of the floor a block stands on. They fill in this order.</param>
/// <param name="Turns">How far each peg's piece is turned about its own upright axis, in radians.</param>
public sealed record DryingHang(float Size, Vector3[][] Pegs, float[] Turns)
{
    /// <summary>How many pieces hang this way.</summary>
    public int Count => Turns.Length;
}
