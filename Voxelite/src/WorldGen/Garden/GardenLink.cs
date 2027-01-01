using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// A doorway between two spaces of a garden: <see cref="A"/> on the way in, <see cref="B"/> behind it. It cuts the two
/// cells of wall between them, <see cref="GardenConfig.GateRows"/> rows high; a gate fills the layer on
/// <see cref="A"/>'s side with three by three cells (<see cref="GateCells"/>), the middle one telling its
/// <see cref="Kind"/>.
/// </summary>
/// <param name="Index">Its place in <see cref="GardenLayout.Links"/>.</param>
/// <param name="A">The space before it.</param>
/// <param name="B">The space behind it.</param>
/// <param name="Kind">What closes it.</param>
/// <param name="Side">The side of <paramref name="A"/> it leaves by, in the garden's frame: 0 +u, 1 +v, 2 -u, 3 -v.</param>
/// <param name="Across">The doorway's middle along that side (a v on the sides 0 and 2, a u on 1 and 3).</param>
/// <param name="Half">Its half-width: 1 for a gate or a room's doorway, 2 between two hallways.</param>
/// <param name="FloorY">The world row of its floor.</param>
/// <param name="WallAt">The column of its first cell out from <paramref name="A"/> (a u or a v, as the side runs).</param>
public sealed record GardenLink(int Index, int A, int B, GardenGateKind Kind, int Side, int Across, int Half, int FloorY,
    int WallAt)
{
    /// <summary>The way from <see cref="A"/> to <see cref="B"/>, in the garden's frame.</summary>
    public (int DU, int DV) Facing => Side switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };

    /// <summary>The local column <paramref name="depth"/> cells into the wall (0 on <see cref="A"/>'s side) and
    /// <paramref name="across"/> off the doorway's middle.</summary>
    public (int U, int V) ColumnAt(int depth, int across)
    {
        var along = WallAt + (Side is 0 or 1 ? depth : -depth);
        return (Side & 1) == 0 ? (along, Across + across) : (Across + across, along);
    }

    /// <summary>The nine cells a gate fills, in the garden's frame, bottom up; none for an open doorway.</summary>
    public IEnumerable<(int U, int Y, int V)> GateCells => Kind == GardenGateKind.Open ? [] : FrontCells;

    /// <summary>The nine cells a gate would fill, whatever closes the doorway.</summary>
    internal IEnumerable<(int U, int Y, int V)> FrontCells
    {
        get
        {
            for (var h = 1; h <= GardenConfig.GateRows; h++)
            for (var across = -1; across <= 1; across++)
            {
                var (u, v) = ColumnAt(0, across);
                yield return (u, FloorY + h, v);
            }
        }
    }

    /// <summary>Where the local column lies in the doorway: how deep in the wall and how far off its middle; false off
    /// it.</summary>
    internal bool TryLocate(int u, int v, out int depth, out int across)
    {
        var along = (Side & 1) == 0 ? u : v;
        across = ((Side & 1) == 0 ? v : u) - Across;
        depth = Side is 0 or 1 ? along - WallAt : WallAt - along;
        return depth >= 0 && depth < GardenConfig.ShellBlocks && across >= -Half && across <= Half;
    }

    /// <summary>Whether a gate stands in the cell, or stood there before it opened.</summary>
    public bool IsGateCell(int u, int y, int v) =>
        Kind != GardenGateKind.Open && y > FloorY && y <= FloorY + GardenConfig.GateRows
        && TryLocate(u, v, out var depth, out _) && depth == 0;
}
