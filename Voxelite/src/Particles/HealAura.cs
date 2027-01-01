using System;
using System.Numerics;

namespace VoxelEngine.Particles;

/// <summary>
/// The aura of a heal taking effect: green pluses (<see cref="FireParticleKind.Heal"/>) in a loose ring round the
/// whole body, at different heights, that come up one after another, rise gently with a slight sway and fade as they
/// climb, over a faint green glow (<see cref="FireParticleKind.HealGlow"/>). Nothing falls and nothing bounces. A
/// named effect any healing can show; the bandage's wrap is its first user (<see cref="Player.Posing.WrapPose.Emit"/>).
/// GL-free; the particles are the fire system's own.
/// </summary>
public static class HealAura
{
    /// <summary>
    /// Raises the aura round a body standing on <paramref name="feet"/>, <paramref name="height"/> blocks tall.
    /// <paramref name="viewerLook"/> is set when the viewer is that body (its own first-person view), who sees only
    /// this placement: the pluses stand farther out to either side of the look, from chest height up, the arc before
    /// the look stays empty (<see cref="ParticleConfig.HealAuraClearDegrees"/>) and there is no glow, so they rise
    /// through the edges of the view and nothing covers its middle.
    /// </summary>
    public static void Emit(FireParticleSystem fire, Vector3 feet, float height, Vector3? viewerLook = null,
        Random? random = null)
    {
        var rng = random ?? Random.Shared;
        if (viewerLook == null)
            fire.Add(new FireParticle(feet + new Vector3(0f, height * 0.5f, 0f), FireParticleKind.HealGlow, rng));

        // Evenly round the ring, each a little off its place; for a viewer inside it, evenly over the two arcs beside
        // the look instead, alternating sides
        var inside = viewerLook != null;
        var ahead = viewerLook is { } look ? MathF.Atan2(look.Z, look.X) : rng.NextSingle() * MathF.Tau;
        var clear = MathUtils.ToRadians(ParticleConfig.HealAuraClearDegrees);
        var side = MathUtils.ToRadians(ParticleConfig.HealAuraViewDegrees) - clear;
        var ring = inside ? ParticleConfig.HealAuraViewRadius : ParticleConfig.HealAuraRadius;
        var lowest = inside ? ParticleConfig.HealAuraViewLowest : ParticleConfig.HealAuraLowest;
        for (var i = 0; i < ParticleConfig.HealAuraCount; i++)
        {
            var share = (i + 0.2f + 0.6f * rng.NextSingle()) / ParticleConfig.HealAuraCount;
            var angle = ahead + (inside ? (i % 2 == 0 ? 1f : -1f) * (clear + side * share) : MathF.Tau * share);
            var radius = ring * (1f + ParticleConfig.HealAuraRadiusJitter * (rng.NextSingle() * 2f - 1f));
            var rise = MathUtils.Lerp(lowest, ParticleConfig.HealAuraHighest, rng.NextSingle());
            var at = feet + new Vector3(MathF.Cos(angle) * radius, height * rise, MathF.Sin(angle) * radius);
            fire.Add(FireParticle.Heal(at, ParticleConfig.HealAuraStagger * rng.NextSingle(), rng));
        }
    }
}
