namespace VoxelEngine.Content.Arcana;

/// <summary>A trait at a strength: what an orb adds to a spell, or what a compiled spell ends up with.</summary>
/// <param name="Trait">The trait.</param>
/// <param name="Strength">Its strength, 1 or more.</param>
public readonly record struct TraitAmount(ArcanaTrait Trait, int Strength);
