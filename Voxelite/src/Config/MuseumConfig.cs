namespace VoxelEngine.Config;

/// <summary>The museum pedestals (<c>Simulation/Museum</c>, <c>Rendering/Actors/FossilPasses</c>): how a bone goes in and how
/// the skeletons and their plates are drawn.</summary>
public static class MuseumConfig
{
    /// <summary>Seconds between two looks for pedestals that came into range, and for those a blast broke.</summary>
    public const float SweepSeconds = 0.5f;
    /// <summary>How far apart the points are, in blocks, at which the aim is looked for in a pedestal's space.</summary>
    public const float AimStep = 0.1f;

    /// <summary>How loud a bone set in its place knocks, and all of them coming out (0..1).</summary>
    public const float KnockVolume = 0.45f;
    public const float TakeOutVolume = 0.65f;
    /// <summary>How loud a finished dinosaur is cheered (0..1).</summary>
    public const float CompleteVolume = 0.8f;
    /// <summary>The dust a bone set in its place shakes off: how many chips, how fast and how big.</summary>
    public const int DustChips = 9;
    public const float DustSpeed = 0.7f;
    public const float DustSize = 0.045f;

    /// <summary>How clearly the part in hand shows where it would go, and how much of that is its own pale color
    /// (0..1).</summary>
    public const float GhostOpacity = 0.32f;
    public const float GhostOwnLight = 0.35f;
    /// <summary>How near a pedestal is while the part in hand shows on it, in blocks.</summary>
    public const float GhostBlocks = 24f;

    /// <summary>How far a plate is read from and over how many blocks its writing fades there.</summary>
    public const float PlateRangeBlocks = 20f;
    public const float PlateFadeBlocks = 5f;
    /// <summary>The most plates written at once, the nearest ones.</summary>
    public const int DrawnPlates = 16;
}
