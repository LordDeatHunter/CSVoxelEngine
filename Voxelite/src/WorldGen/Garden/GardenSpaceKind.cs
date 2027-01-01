namespace VoxelEngine.WorldGen.Garden;

/// <summary>What a space of the garden (<see cref="GardenSpace"/>) is.</summary>
public enum GardenSpaceKind : byte
{
    /// <summary>An upper floor's middle: the halls leave it and the symbol gate over the way down stands in it.</summary>
    Hub,
    /// <summary>A wide hallway.</summary>
    Hall,
    /// <summary>The tunnel in from the mouth.</summary>
    Entrance,
    /// <summary>A room of an upper floor, with a <see cref="GardenRoomPurpose"/>.</summary>
    Room,
    /// <summary>The shaft of a spiral stair, from the floor it goes down to up to the ceiling of the one it leaves.</summary>
    Stair,
    /// <summary>The short way from the lower stair to the boss hall.</summary>
    Approach,
    BossHall,
    /// <summary>The room behind the boss hall.</summary>
    Treasury,
}
