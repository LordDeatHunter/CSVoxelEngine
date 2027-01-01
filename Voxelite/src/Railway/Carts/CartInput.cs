namespace VoxelEngine.Railway.Carts;

/// <summary>
/// What a cart's rider does this step: W pushes along (<see cref="Push"/> +1: on the way it rolls, from a stand the way
/// the rider looks), S brakes (-1), and A or D (<see cref="Steer"/> -1 or +1) takes the leftmost or rightmost way at the
/// next switch instead of the way it is set. Sent as one byte (<see cref="Pack"/>). GL-free.
/// </summary>
public readonly record struct CartInput(sbyte Push, sbyte Steer)
{
    public byte Pack() => (byte)((Push > 0 ? 1 : 0) | (Push < 0 ? 2 : 0) | (Steer > 0 ? 4 : 0) | (Steer < 0 ? 8 : 0));

    public static CartInput Unpack(byte bits) => new(
        (sbyte)((bits & 1) != 0 ? 1 : (bits & 2) != 0 ? -1 : 0),
        (sbyte)((bits & 4) != 0 ? 1 : (bits & 8) != 0 ? -1 : 0));
}
