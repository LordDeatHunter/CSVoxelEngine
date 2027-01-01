namespace VoxelEngine.WorldGen.Ocean;

/// <summary>The profile family of one <see cref="OceanSeamount"/>.</summary>
internal enum OceanSeamountKind : byte
{
    /// <summary>A rounded summit whose flank steepness is the site's exponent.</summary>
    Peak,

    /// <summary>A flat-topped table mount: the flank overshoots and is cut level at the top.</summary>
    Guyot,

    /// <summary>A stepped mount: its lift climbs in level benches with short risers.</summary>
    Terraced,
}
