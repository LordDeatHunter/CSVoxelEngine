namespace VoxelEngine.Config;

/// <summary>Tuning of the drying racks (<see cref="Simulation.Drying.DryingRackManager"/>).</summary>
public static class DryingConfig
{
    /// <summary>How high over a rack a roof is searched for: a storey or two, so an island far overhead is no roof.</summary>
    public const int RoofSearch = 24;

    /// <summary>Seconds between two looks at the sky over a rack; a roof or a rain cloud does not come and go faster.</summary>
    public const float AirCheckSeconds = 1f;

    /// <summary>Crumbs of catalyst drawn on a piece for each one rubbed in.</summary>
    public const int CrumbsPerUnit = 3;

    /// <summary>The size of a crumb across, as a share of the piece's.</summary>
    public const float CrumbSize = 0.05f;

    /// <summary>How far from a piece's middle crumbs lie at most, as a share of its size: within the smallest sprite's and
    /// the wheel's outline.</summary>
    public const float CrumbReach = 0.24f;
}
