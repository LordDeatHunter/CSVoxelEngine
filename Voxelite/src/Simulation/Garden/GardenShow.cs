namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// Something a garden does that everybody near sees and hears at the same moment (<see cref="GardenManager.Shown"/>):
/// nothing depends on it, since the blocks and the progress it goes with travel on their own. Singleplayer plays it
/// directly and a server sends it to the clients near the garden.
/// </summary>
/// <param name="Kind">What happens.</param>
/// <param name="Garden">The garden's key (<see cref="GardenRecord.Key"/>).</param>
/// <param name="Index">The doorway's index, or the room's for <see cref="GardenShowKind.KeyTaken"/> and
/// <see cref="GardenShowKind.RoomFinished"/>.</param>
/// <param name="Player">Who took the key (<see cref="Entities.IMobTarget.PlayerId"/>); 0 otherwise.</param>
public readonly record struct GardenShow(GardenShowKind Kind, (int CellX, int CellZ, int Set) Garden, int Index, int Player = 0)
{
    /// <summary>Whether <see cref="Index"/> names a doorway rather than a room.</summary>
    public bool IsOfDoorway => Kind is not (GardenShowKind.KeyTaken or GardenShowKind.RoomFinished);
}
