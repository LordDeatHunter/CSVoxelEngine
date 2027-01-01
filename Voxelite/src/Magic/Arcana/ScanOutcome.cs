using System.Collections.Generic;

namespace VoxelEngine.Magic.Arcana;

/// <summary>What a study of <paramref name="Thing"/> does or did: the verdict and the aspects it teaches.</summary>
/// <param name="Thing">The thing's key (<see cref="Content.Arcana.ArcanaThings"/>).</param>
/// <param name="Verdict">Whether it counts.</param>
/// <param name="Learned">The aspects (at their tiers) it completes, base ones first, then fusions that become known.</param>
public sealed record ScanOutcome(string Thing, ScanVerdict Verdict, IReadOnlyList<ArcanaOrb> Learned);
