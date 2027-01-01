using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>One cell a form touched, as a trait sees it.</summary>
/// <param name="Cast">The cast that touched it.</param>
/// <param name="Cell">The cell's integer coordinates.</param>
/// <param name="Strength">The trait's strength in the spell.</param>
internal readonly record struct TraitTouch(FormCast Cast, Vector3 Cell, int Strength);
