namespace VoxelEngine.Player.Climate;

/// <summary>How cold the place a body stands in is (<see cref="ClimateProbe"/>).</summary>
public enum ColdLevel : byte
{
    /// <summary>Not cold: the cold gauge thaws.</summary>
    None,

    /// <summary>The taiga, or a snowy peak of any biome: the cold builds slowly.</summary>
    Taiga,

    /// <summary>The frozen wasteland: the cold builds fast.</summary>
    Frozen,
}
