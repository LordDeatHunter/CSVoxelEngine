namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One <see cref="Bird"/> species' numbers: its body height and half width, how it flies, how near (blocks) somebody
/// must come to put it to flight, whether it steals loose items (and from how far), and whether it would rather
/// perch in a tree than on the ground.
/// </summary>
public readonly record struct BirdTuning(float Height, float HalfExtent, FlightTuning Flight, float FleeRangeBlocks,
    bool TreePerch, float ThiefRangeBlocks = 0f);
