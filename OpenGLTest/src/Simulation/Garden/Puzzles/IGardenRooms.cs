namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>What the puzzles need of a garden's progress: to say that a room is finished, by its index in
/// <see cref="WorldGen.Garden.GardenLayout.Spaces"/>, and to ask.</summary>
public interface IGardenRooms
{
    /// <summary>The room is finished: whatever that opens or hands out follows. Doing it again changes nothing.</summary>
    void FinishRoom(int space);

    bool IsFinished(int space);
}
