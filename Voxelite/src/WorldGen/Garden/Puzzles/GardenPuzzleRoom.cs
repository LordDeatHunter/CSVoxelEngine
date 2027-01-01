using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A puzzle laid out in a room: its kind, its pieces and its answer, a pure function of the garden like every cell of it.
/// What the players have done to it lives in its <c>LivePuzzle</c> (<c>Simulation/Garden/Puzzles</c>).
/// </summary>
public sealed class GardenPuzzleRoom
{
    public required IGardenPuzzle Kind { get; init; }

    /// <summary>The room it fills.</summary>
    public required GardenSpace Room { get; init; }

    /// <summary>The cells of each piece a player can use or step on, the lowest first. A piece's number is its place
    /// here.</summary>
    public required IReadOnlyList<GardenCell[]> Pieces { get; init; }

    /// <summary>The block each piece's last cell was laid with (air for one that is only a place to stand).</summary>
    public required IReadOnlyList<ushort> PieceBlocks { get; init; }

    /// <summary>What solves it, in its kind's own terms: the flowers' pieces in their order, the dials' numbers.</summary>
    public required int[] Answer { get; init; }

    /// <summary>The pictures on its own stones.</summary>
    public required IReadOnlyList<GardenPanel> Panels { get; init; }

    /// <summary>The nooks any of which solves it, the one that is easier to see first; none for a kind that asks for
    /// none.</summary>
    public required IReadOnlyList<GardenNook> Nooks { get; init; }

    /// <summary>The cell its small key rises from and floats over, or null for the middle of the room.</summary>
    public GardenCell? KeyOver { get; init; }
}
