namespace VoxelEngine.Electricity;

/// <summary>Why a wire cannot be hung, or <see cref="Ok"/>.</summary>
public enum WireVerdict : byte
{
    Ok = 0,
    TooFar,
    Blocked,
    NoConnector,
    SameConnector,
    Duplicate,
    Full,
    NotLoaded,
    NoWire,
}
