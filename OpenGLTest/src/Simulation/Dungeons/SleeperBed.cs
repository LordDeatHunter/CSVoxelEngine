namespace VoxelEngine.Simulation.Dungeons;

/// <summary>
/// The state byte of a sleeper bed (a block with <see cref="BlockType.SleeperEntity"/>, a dungeon's bedroll): bit 0 says
/// its sleeper has gone (woke or died), so the bed never lays one down again; generation writes it clear. GL-free.
/// </summary>
public static class SleeperBed
{
    /// <summary>Set once the bed's sleeper woke or died.</summary>
    public const byte VacatedBit = 1;

    /// <summary>Whether a bed in <paramref name="state"/> still holds its sleeper.</summary>
    public static bool IsOccupied(byte state) => (state & VacatedBit) == 0;
}
