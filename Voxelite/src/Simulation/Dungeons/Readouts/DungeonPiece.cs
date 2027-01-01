namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>What a dungeon counts for the players in it (<see cref="DungeonRow"/>). The order is the row of its icons in
/// the strip's sheet (<c>ui/dungeons/pieces.png</c>) and its byte on the wire.</summary>
public enum DungeonPiece : byte
{
    /// <summary>A battle tower's skeleton: a bone.</summary>
    Skeleton,
    /// <summary>A pyramid's mummy.</summary>
    Mummy,
    /// <summary>A goblin asleep in its hideout.</summary>
    Sleeper,
    EggSac,
    /// <summary>A guard of a volcano's hall.</summary>
    Guard,
    /// <summary>A Lost Garden's room: a leaf, green once it is finished.</summary>
    Room,
    /// <summary>An igloo's yeti.</summary>
    Yeti,
    /// <summary>A loot chest, open once somebody opened it.</summary>
    Chest,
}
