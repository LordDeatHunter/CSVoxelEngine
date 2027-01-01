using System.Collections.Generic;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>The plainest <see cref="IGardenRooms"/>: it remembers which rooms are finished and nothing follows from it. What
/// a garden gets while no progress is wired to <see cref="GardenPuzzles.RoomsOf"/>; nothing is lost by it, since every
/// solved puzzle reports its room again after a load.</summary>
internal sealed class FinishedRooms : IGardenRooms
{
    private readonly HashSet<int> _finished = [];

    public void FinishRoom(int space) => _finished.Add(space);

    public bool IsFinished(int space) => _finished.Contains(space);
}
