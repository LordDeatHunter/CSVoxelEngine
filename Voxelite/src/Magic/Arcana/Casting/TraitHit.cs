using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>One mob a form hit, as a trait sees it.</summary>
/// <param name="Cast">The cast that hit.</param>
/// <param name="Mob">The mob.</param>
/// <param name="From">Where the hit came from (the staff, or the body that landed).</param>
/// <param name="Direction">The unit direction the spell was moving in.</param>
/// <param name="Strength">The trait's strength in the spell.</param>
/// <param name="Damage">The damage the hit dealt, before rounding (a held form's is a tick's fraction).</param>
internal readonly record struct TraitHit(FormCast Cast, Mob Mob, Vector3 From, Vector3 Direction, int Strength,
    float Damage);
