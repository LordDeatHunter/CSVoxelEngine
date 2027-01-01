using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// One reaction between two neighboring ring places, for a screen to draw as a link between them: a cancel (both do
/// nothing) or a fusion (both become <see cref="Result"/>).
/// </summary>
/// <param name="First">The lower ring position of the pair (for the 3-0 pair, 3).</param>
/// <param name="Second">The other position, the next one round the circle.</param>
/// <param name="Fuses">True for a fusion, false for a cancel.</param>
/// <param name="Result">The fused aspect, at <paramref name="Tier"/>; null for a cancel.</param>
/// <param name="Tier">The fused orb's tier: the weaker parent's; 0 for a cancel.</param>
public readonly record struct RingReaction(int First, int Second, bool Fuses, ArcanaAspect? Result, int Tier);
