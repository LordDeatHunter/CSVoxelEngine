using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Particles;

/// <summary>
/// The particles a projectile sheds in flight: every airborne projectile whose item names a
/// <see cref="Item.FlightTrail"/> (a fire wisp's firebolt) leaves those kinds strung along the path it flew this
/// frame, <see cref="ParticleConfig.ProjectileTrailPerSecond"/> of each, and bursts into
/// <see cref="ParticleConfig.ProjectileBurstCount"/> of each where it ends (a hit, a wall, a spent flight). It reads
/// only the world's projectile list, so a client's mirrored projectiles trail and burst like the local ones.
/// Cosmetic: never on a headless server. Main thread only, allocation-free per frame.
/// </summary>
internal sealed class ProjectileTrails(FireParticleSystem fire)
{
    // The trailing projectiles seen last frame and where; one that is gone this frame bursts there
    private List<(ThrownProjectile Projectile, Vector3 Last)> _tracked = [];
    private List<(ThrownProjectile Projectile, Vector3 Last)> _seen = [];

    /// <summary>Sheds this frame's trail off every trailing projectile within
    /// <see cref="ParticleConfig.FireParticleRadius"/> of <paramref name="eye"/>, and bursts the ones that ended.</summary>
    public void Update(float deltaTime, IReadOnlyList<ThrownProjectile> projectiles, Vector3 eye)
    {
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        _seen.Clear();
        for (var i = 0; i < projectiles.Count; i++)
        {
            var projectile = projectiles[i];
            if (TrailOf(projectile) is not { Count: > 0 } trail) continue;
            _seen.Add((projectile, projectile.Position));
            if (Vector3.DistanceSquared(projectile.Position, eye) <= reach) Shed(projectile, trail, deltaTime);
        }

        foreach (var (projectile, last) in _tracked)
        {
            if (Flies(projectile) || Vector3.DistanceSquared(last, eye) > reach) continue;
            foreach (var kind in TrailOf(projectile)!)
                fire.Puff(last, ParticleConfig.ProjectileBurstCount, ParticleConfig.ProjectileBurstSpread, kind);
        }

        (_tracked, _seen) = (_seen, _tracked);
    }

    // A full-draw bow shot sparks whatever it is; anything else trails what its item names
    private static readonly FireParticleKind[] CriticalTrail = [FireParticleKind.Spark];

    private static IReadOnlyList<FireParticleKind>? TrailOf(ThrownProjectile projectile) =>
        projectile.Critical ? CriticalTrail : ItemRegistry.TryGet(projectile.ItemId)?.FlightTrail;

    private bool Flies(ThrownProjectile projectile)
    {
        for (var i = 0; i < _seen.Count; i++)
            if (ReferenceEquals(_seen[i].Projectile, projectile)) return true;
        return false;
    }

    // A whole puff per whole count owed and the fraction as a chance, each somewhere along the stretch flown this
    // frame, so a fast bolt leaves a string of them rather than clumps
    private void Shed(ThrownProjectile projectile, IReadOnlyList<FireParticleKind> trail, float deltaTime)
    {
        var flown = projectile.Velocity * deltaTime;
        var owed = ParticleConfig.ProjectileTrailPerSecond * deltaTime;
        foreach (var kind in trail)
        {
            var count = (int)owed + (Random.Shared.NextSingle() < owed - (int)owed ? 1 : 0);
            for (var n = 0; n < count; n++)
                fire.Puff(projectile.Position - flown * Random.Shared.NextSingle(), 1, ThrownProjectile.HalfExtent, kind);
        }
    }
}
