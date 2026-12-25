namespace VoxelEngine.WorldGen.Garden;

/// <summary>What a room of the garden's upper floors is for.</summary>
public enum GardenRoomPurpose : byte
{
    /// <summary>Not a room to finish: a hub, a hall, a stair, the boss's floor.</summary>
    None,
    Puzzle,
    Fight,
    /// <summary>A small reward: a key for the taking.</summary>
    Key,
    /// <summary>Quiet: nothing to do but breathe.</summary>
    Rest,
}
