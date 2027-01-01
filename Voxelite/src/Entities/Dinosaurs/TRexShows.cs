using System;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>What there was to see and hear of a T-rex since the last look (<see cref="TRex.TakeShows"/>), raised by its own
/// clips and speed on the side that decides and on a client's mirror alike.</summary>
[Flags]
public enum TRexShows
{
    None = 0,
    Step = 1,
    Bite = 2,
    Tail = 4,
    Stomp = 8,
    Roar = 16,
    Ram = 32,
    Thud = 64,
    Snore = 128,
    Stir = 256,
}
