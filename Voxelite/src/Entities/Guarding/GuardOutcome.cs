namespace VoxelEngine.Entities.Guarding;

/// <summary>What a blow did to a mob's guard (<see cref="MobGuard.Receive"/>).</summary>
public enum GuardOutcome : byte
{
    /// <summary>The guard was not up or did not cover the blow: it lands.</summary>
    None,

    /// <summary>The guard turned the blow: no damage.</summary>
    Blocked,

    /// <summary>A heavy blow smashed through the guard: it lands harder and staggers the mob.</summary>
    Broken,
}
