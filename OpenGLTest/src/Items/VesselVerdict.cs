namespace VoxelEngine.Items;

/// <summary>Why a container refuses a liquid (<see cref="LiquidVessels.Judge"/>).</summary>
public enum VesselVerdict
{
    /// <summary>It takes the liquid.</summary>
    Takes,

    /// <summary>The item is no fluid container at all (or there is none).</summary>
    NoContainer,

    /// <summary>It already holds another liquid or metal; liquids never mix.</summary>
    HoldsOther,

    /// <summary>It holds this liquid up to its capacity.</summary>
    Full,

    /// <summary>A hot material offered to a vessel that is not heatproof (a latex bucket).</summary>
    NotHeatproof,
}
