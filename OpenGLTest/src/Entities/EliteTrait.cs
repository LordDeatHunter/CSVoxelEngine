namespace VoxelEngine.Entities;

/// <summary>What sets an elite mob apart (<see cref="RegionDanger"/>, plans/PROGRESSION.md PR-12); <see cref="None"/>
/// for an ordinary one.</summary>
public enum EliteTrait : byte
{
    None = 0,

    /// <summary>Takes only <see cref="MobConfig.EliteArmoredShare"/> of a blow.</summary>
    Armored = 1,

    /// <summary>Moves <see cref="MobConfig.EliteSwiftFactor"/> times as fast.</summary>
    Swift = 2,

    /// <summary>Its hits envenom.</summary>
    Venomous = 3,
}
