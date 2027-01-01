namespace VoxelEngine.WorldGen.Ocean;

/// <summary>What covers one column of the Dynamic sea floor (<see cref="OceanSediments"/>).</summary>
internal enum OceanSedimentKind : byte
{
    /// <summary>Plain shelf sand.</summary>
    Sand,

    /// <summary>Pale sand with shell fragments, in patches on the shelf.</summary>
    ShellSand,

    /// <summary>Gravel: shelf patches, basin patches and the scree at the foot of a slope.</summary>
    Gravel,

    /// <summary>Sea clay, on the mid-depth slopes.</summary>
    Clay,

    /// <summary>Mud, the main cover of the slopes and the basins.</summary>
    Mud,

    /// <summary>Silt, the fine ooze of the deep basins and the abyss.</summary>
    Silt,

    /// <summary>Bare stone: steep ground and the occasional outcrop region.</summary>
    Rock,
}
