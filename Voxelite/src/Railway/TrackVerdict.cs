namespace VoxelEngine.Railway;

/// <summary>Why a span cannot be laid, or <see cref="Ok"/>.</summary>
public enum TrackVerdict : byte
{
    Ok = 0,
    TooShort,
    TooLong,
    TooSharp,
    TooSteep,
    Blocked,
    NoGround,
    NotLoaded,
    NoRails,
    OutOfReach,
    Refused,
}
