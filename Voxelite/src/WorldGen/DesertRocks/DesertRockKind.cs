namespace VoxelEngine.WorldGen.DesertRocks;

/// <summary>The kinds of desert rock formation (<see cref="DesertRockSites"/>).</summary>
internal enum DesertRockKind : byte
{
    /// <summary>A sheer, round-shouldered tower on a wide base of stepped strata, sometimes with a smaller butte or a
    /// hoodoo spire beside it and an alcove eroded into its base.</summary>
    Butte,

    /// <summary>A thin freestanding arch on two slim legs, each standing on a low plinth.</summary>
    SlenderArch,

    /// <summary>A massive arch: a thick rib on broad buttressed legs, now and then running on into a rock fin.</summary>
    GreatArch,

    /// <summary>Smooth, rounded slickrock swells cut by a winding trough, banded thin in swirling red, orange and cream.</summary>
    WaveRock,

    /// <summary>A domed, layered rock with a walk-through tunnel and alcoves, or a deep grotto you can stand in and look
    /// out of.</summary>
    CaveRock,
}
