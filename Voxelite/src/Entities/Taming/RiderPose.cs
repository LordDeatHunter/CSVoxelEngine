namespace VoxelEngine.Entities.Taming;

/// <summary>How a rider sits on a mount (<see cref="MountSpec.Pose"/>, drawn by <see cref="Player.Posing.RidePose"/>).</summary>
public enum RiderPose : byte
{
    /// <summary>Upright, a thigh down each side (the camel, a rail cart's bench).</summary>
    Astride,

    /// <summary>Well forward over a narrow neck, the knees tucked up (the dragonfly).</summary>
    Leaning,

    /// <summary>On a back too broad to straddle: the legs out in front and apart, the body tipping with the mount's
    /// (the sky manta).</summary>
    Flat,
}
