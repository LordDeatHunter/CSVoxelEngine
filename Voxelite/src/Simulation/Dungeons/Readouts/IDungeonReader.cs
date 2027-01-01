using System.Numerics;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>Reads one kind of dungeon for the strip. Authoritative side only; main thread only.</summary>
internal interface IDungeonReader
{
    /// <summary>
    /// What a player with their eye at <paramref name="eye"/> is told, or null outside every dungeon of this kind.
    /// <paramref name="last"/> is what they were told before: a dungeon that is done for says nothing to one who comes in
    /// later, but goes on telling the one who was there when it fell until they leave.
    /// </summary>
    DungeonReadout? Read(Vector3 eye, DungeonReadout? last);
}
