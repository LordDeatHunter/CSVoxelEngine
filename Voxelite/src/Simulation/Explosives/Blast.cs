using System;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Explosives;

/// <summary>
/// One explosion: what it clears (<see cref="BlastCrater"/>), whom it hurts (<see cref="BlastHarm"/>) and how it looks and
/// sounds (<see cref="Particles.ExplosiveEffects"/>) all follow from its <paramref name="Radius"/> and <paramref name="Damage"/>.
/// </summary>
/// <param name="Center">Where it goes off.</param>
/// <param name="Radius">How far it reaches, in blocks.</param>
/// <param name="Damage">What it deals at the center.</param>
/// <param name="Owner">The player whose kills these are (who threw the stick that began the chain), or null.</param>
public readonly record struct Blast(Vector3 Center, float Radius, int Damage, PlayerHealth? Owner = null)
{
    /// <summary>Its size against the dynamite the shared effects are tuned at.</summary>
    public float Size => Radius / ExplosionConfig.ReferenceRadius;

    /// <summary>The damage it deals <paramref name="distance"/> blocks from its center: all of it there, falling evenly
    /// to a single point at the edge, nothing past it.</summary>
    public int DamageAt(float distance)
    {
        if (Damage <= 0 || !(distance < Radius)) return 0;
        return Math.Max(1, (int)MathF.Round(Damage * (1f - MathF.Max(0f, distance) / Radius)));
    }
}
