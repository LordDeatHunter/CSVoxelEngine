namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// One of the tall flowers that open at a touch: its two halves, its icon on a mural, the note it sings and the color it
/// glows in. Each has a color and a blossom shape no other has.
/// </summary>
/// <param name="Lower">The stem's block.</param>
/// <param name="Upper">The blossom's block over it; its stage is 0 closed, 1 open.</param>
/// <param name="Icon">Its icon.</param>
/// <param name="Note">The sound group of its note.</param>
/// <param name="Tint">Its glow (sRGB).</param>
public sealed record PuzzleFlower(ushort Lower, ushort Upper, GardenIcon Icon, string Note, (byte R, byte G, byte B) Tint)
{
    /// <summary>The blossom's stages.</summary>
    internal const byte Closed = 0;
    internal const byte Open = 1;
}
