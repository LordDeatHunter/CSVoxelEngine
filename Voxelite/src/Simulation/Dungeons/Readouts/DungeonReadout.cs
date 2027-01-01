namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>
/// What the dungeon strip tells one player about the dungeon they are in, and all it needs: which one
/// (<paramref name="Theme"/>, a <see cref="DungeonThemeKeys"/> or a room-set dungeon's name), where in it they stand, what
/// is to clear there, the way on and the boss. Worked out on the authoritative side (<see cref="DungeonReadouts"/>), sent
/// to a client when it changes (<c>DungeonReadoutCodec</c>). It only ever says what the player could see or count.
/// </summary>
/// <param name="Theme">The dungeon's key.</param>
/// <param name="Place">Where in it: "Floor 2/5", "Crypt"; empty in a dungeon that is one place.</param>
/// <param name="Main">What there is to clear at that place.</param>
/// <param name="Extra">What else counts there (chests).</param>
/// <param name="Door">The way on from there.</param>
/// <param name="Boss">The boss, where it can be seen.</param>
/// <param name="Keys">The keys on the shared ring, or null where the dungeon has none.</param>
public readonly record struct DungeonReadout(string Theme, string Place, DungeonRow Main = default,
    DungeonRow Extra = default, DungeonDoor Door = DungeonDoor.None, DungeonBoss Boss = DungeonBoss.None, int? Keys = null)
{
    /// <summary>The place's name for floor <paramref name="floor"/> (from 1) of <paramref name="floors"/>; empty for a
    /// dungeon of a single one.</summary>
    public static string FloorName(int floor, int floors) => floors > 1 ? $"Floor {floor}/{floors}" : "";
}
