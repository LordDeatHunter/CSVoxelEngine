namespace VoxelEngine.WorldGen.Arches;

/// <summary>Which vines a mega arch carries (<see cref="MegaArchVines"/>), decided by its site's climate.</summary>
internal enum MegaArchVineKind : byte
{
    /// <summary>Bare rock: a cold or dry site, or one the roll left bare.</summary>
    None,

    /// <summary>Hanging moss under the spans and cliff vines down the sides (a mild, moist site).</summary>
    Moss,

    /// <summary>Jungle vines under the spans and cliff vines down the sides (a hot, soaked site).</summary>
    Jungle,
}
