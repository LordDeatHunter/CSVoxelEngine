using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>Where a form arrived and ended, as a trait sees it.</summary>
/// <param name="Cast">The cast that landed.</param>
/// <param name="At">Where it ended.</param>
/// <param name="Size">How far across its end reached, in blocks.</param>
/// <param name="Struck">Whether it hit a mob on its way or at its end.</param>
/// <param name="Gathered">Whether the form itself already drew things in (a singularity), so a pull adds no more.</param>
/// <param name="Strength">The trait's strength in the spell.</param>
internal readonly record struct TraitLand(FormCast Cast, Vector3 At, float Size, bool Struck, bool Gathered, int Strength);
