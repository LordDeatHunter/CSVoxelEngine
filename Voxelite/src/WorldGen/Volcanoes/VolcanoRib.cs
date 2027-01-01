using System;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// A rib of the volcano arena's deck: half slabs one block wide that stick out from the edge of a breakable piece over
/// the open lake, half a block under the deck's top, so a body steps down onto one and back up without a jump and walks
/// off its sides as easily. In the entrance's frame, as every cell of <see cref="VolcanoArena"/>'s plan.
/// </summary>
/// <param name="Piece">The breakable piece it grows from and shares the fate of (<see cref="VolcanoArena.PieceAt"/>).</param>
/// <param name="A">Its first cell, right past the deck's edge.</param>
/// <param name="B">Its first cell, right past the deck's edge.</param>
/// <param name="OutA">The unit step out from the deck.</param>
/// <param name="OutB">The unit step out from the deck.</param>
/// <param name="Length">How many cells long it is.</param>
internal readonly record struct VolcanoRib(int Piece, int A, int B, int OutA, int OutB, int Length)
{
    /// <summary>Its cell <paramref name="index"/> steps out from the first; -1 is the deck's own cell it grows from.</summary>
    internal (int A, int B) Cell(int index) => (A + OutA * index, B + OutB * index);

    /// <summary>How far a point lies from it; negative on it, by how far inside its edge.</summary>
    internal double Distance(double a, double b)
    {
        var along = (a - A) * OutA + (b - B) * OutB;
        var across = Math.Abs((a - A) * OutB - (b - B) * OutA);
        return Math.Max(across - 0.5, Math.Max(-0.5 - along, along - (Length - 0.5)));
    }
}
