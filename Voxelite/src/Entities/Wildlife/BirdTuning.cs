namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One <see cref="Bird"/> species' numbers: its body height and half width, how it flies, how near (blocks) somebody
/// must come to put it to flight, whether it would rather perch in a tree than on the ground, whether it likes to sit on wires, whether it steals
/// loose items (and from how far), and the speed it paddles at on the water it comes down on instead (0 for a bird
/// of the land).
/// </summary>
public readonly record struct BirdTuning(float Height, float HalfExtent, FlightTuning Flight, float FleeRangeBlocks,
    bool TreePerch, bool WirePerch = true, float ThiefRangeBlocks = 0f, float PaddleSpeed = 0f);
