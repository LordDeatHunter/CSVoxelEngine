namespace VoxelEngine.WorldGen.RiverCountry;

/// <summary>What a column by a river of the jungle's river country wears (<see cref="JungleRivers.GroundAt"/>).</summary>
public enum RiverGround : byte
{
    /// <summary>Not by such a river: the column keeps its biome's ground.</summary>
    None,
    /// <summary>A grassy bank or an island's crown: grass where another river's rim would wear sand.</summary>
    Bank,
    /// <summary>The mud shore.</summary>
    Mud,
}
