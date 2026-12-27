namespace VoxelEngine.Config;

/// <summary>Tuning of the drying racks (<see cref="Simulation.Drying.DryingRackManager"/>).</summary>
public static class DryingConfig
{
    /// <summary>How high over a rack a roof is searched for: a storey or two, so an island far overhead is no roof.</summary>
    public const int RoofSearch = 24;

    /// <summary>Seconds between two looks at the sky over a rack; a roof or a rain cloud does not come and go faster.</summary>
    public const float AirCheckSeconds = 1f;

    /// <summary>The size a hung item's sprite is drawn at, in blocks.</summary>
    public const float HungSize = 0.44f;

    /// <summary>How far each hung item is turned against the one beside it, in radians, so a full pole reads as bundles.</summary>
    public const float HungTwist = 0.42f;
}
