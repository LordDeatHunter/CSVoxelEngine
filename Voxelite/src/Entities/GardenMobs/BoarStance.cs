namespace VoxelEngine.Entities.GardenMobs;

/// <summary>What a <see cref="MossBoar"/> is up to; sent by number, so a new one goes at the end.</summary>
public enum BoarStance : byte
{
    /// <summary>Walking, goring or pawing the ground.</summary>
    Calm,

    /// <summary>Running its fixed line.</summary>
    Charging,

    /// <summary>Reeling from the wall it ran into.</summary>
    Stunned,
}
