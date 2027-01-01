using System;

namespace VoxelEngine.WorldGen.Structures.Citadels;

/// <summary>One bridge of a sky citadel: a plank deck from the cell just outside one building's door
/// (<see cref="FromX"/>, <see cref="FromZ"/>, deck row <see cref="FromY"/>) to the cell outside the other's, fence rails on both
/// sides.</summary>
public readonly record struct CitadelBridge(int FromX, int FromY, int FromZ, int ToX, int ToY, int ToZ)
{
    /// <summary>How many steps the deck takes: the longer horizontal axis.</summary>
    public int Steps => Math.Max(Math.Abs(ToX - FromX), Math.Abs(ToZ - FromZ));
}
