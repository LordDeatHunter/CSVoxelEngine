using System.Numerics;

namespace VoxelEngine.Simulation.Milking;

/// <summary>
/// One pull's jet of milk (<see cref="MilkStream"/>) from a teat at <paramref name="From"/> to the ground at
/// <paramref name="To"/>, of the liquid <paramref name="Material"/>. While it is <paramref name="Flowing"/> it reaches
/// <paramref name="Share"/> of the way down; cut off, only its last <paramref name="Share"/> still falls.
/// </summary>
internal readonly record struct MilkJet(Vector3 From, Vector3 To, byte Material, float Share, bool Flowing)
{
    /// <summary>The jet at <paramref name="progress"/> (0..1) of its pull.</summary>
    internal static MilkJet At(float progress, Vector3 from, Vector3 to, byte material)
    {
        var flowing = progress < MilkingConfig.SquirtCutShare;
        var share = flowing
            ? progress / MilkingConfig.SquirtFallShare
            : 1f - (progress - MilkingConfig.SquirtCutShare) / MilkingConfig.SquirtFallShare;
        return new MilkJet(from, to, material, MathUtils.Clamp01(share), flowing);
    }
}
