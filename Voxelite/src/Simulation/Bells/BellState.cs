using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;

namespace VoxelEngine.Simulation.Bells;

/// <summary>
/// What a bell's state byte says about its last stroke: the way it was pushed (the low two bits, a horizontal facing)
/// and a bit that turns over with every stroke, so two strokes the same way still differ and every side sees each one
/// as a cell change. A freshly hung bell is 0. GL-free.
/// </summary>
public static class BellState
{
    private const byte DirectionMask = 3;
    private const byte StrokeBit = 4;

    /// <summary>The state after a bell in <paramref name="state"/> is struck by a hand looking along
    /// <paramref name="look"/>.</summary>
    public static byte Struck(byte state, Vector3 look) =>
        (byte)((~state & StrokeBit) | Placement.LookFacing(look));

    /// <summary>The horizontal way the last stroke pushed the bell.</summary>
    public static Vector3 PushOf(byte state) => Chunks.Chunk.CubeFaces[state & DirectionMask].normal;
}
