namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The pond candidate that reaches a column (<see cref="WaterBodies.LakeSample(float, float, out int, out int, out PondCandidate)"/>):
/// its roll's <paramref name="Hash"/> (further values read with <see cref="SplitMix64.Unit"/>), its center, its nominal
/// radius, its 0..1 size roll and whether it is a <paramref name="Steep"/> mountain tarn (its rim climbs past
/// <see cref="WorldGenerationConfig.LakeSiteFlatness"/>, which only a tarn may). A pure function of the pond's cell and the seed.
/// </summary>
internal readonly record struct PondCandidate(ulong Hash, float CenterX, float CenterZ, float Nominal, float Size,
    bool Steep = false);
