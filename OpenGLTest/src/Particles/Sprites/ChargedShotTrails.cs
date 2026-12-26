using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Juice;

namespace VoxelEngine.Particles.Sprites;

/// <summary>
/// What a bow's full-draw shot (<see cref="ThrownProjectile.Critical"/>) leaves in the air, in its bow's own look
/// (<see cref="ShotLook"/>): a ring thrown open at the release, streaks laid along the path with curls wound in a helix
/// round it, and a burst with chips where the shot ends. The trail goes by the distance flown, not by time, so it is as dense
/// at any frame rate. It reads only the world's projectile list, so a client's mirrored arrows look like the local ones.
/// Cosmetic: never on a headless server. Main thread only.
/// </summary>
internal sealed class ChargedShotTrails(SpriteParticleSystem sprites)
{
    private readonly List<Flight> _flights = [];
    // The rings opened this update: arrows of one volley share one
    private readonly List<Vector3> _rings = [];

    /// <summary>Trails every full-draw shot of <paramref name="projectiles"/> within
    /// <see cref="ParticleConfig.ShotTrailRadius"/> of <paramref name="eye"/> and bursts the ones that ended.</summary>
    public void Update(IReadOnlyList<ThrownProjectile> projectiles, Vector3 eye)
    {
        _rings.Clear();
        foreach (var flight in _flights) flight.Seen = false;
        for (var i = 0; i < projectiles.Count; i++)
        {
            if (!projectiles[i].Critical) continue;
            var flight = Find(projectiles[i]);
            if (flight == null)
            {
                _flights.Add(flight = new Flight(projectiles[i]));
                if (InReach(flight.Last, eye)) Release(flight);
            }
            flight.Seen = true;
            Follow(flight, eye);
        }

        for (var i = _flights.Count - 1; i >= 0; i--)
        {
            var flight = _flights[i];
            if (flight.Seen) continue;
            if (!flight.Ended && InReach(flight.Last, eye)) Burst(flight);
            _flights.RemoveAt(i);
        }
    }

    private static bool InReach(Vector3 at, Vector3 eye) =>
        Vector3.DistanceSquared(at, eye) <= ParticleConfig.ShotTrailRadius * ParticleConfig.ShotTrailRadius;

    private Flight? Find(ThrownProjectile projectile)
    {
        foreach (var flight in _flights)
            if (ReferenceEquals(flight.Projectile, projectile)) return flight;
        return null;
    }

    // The ring stands square to the shot, far enough ahead that it never fills the archer's own view
    private void Release(Flight flight)
    {
        var at = flight.Last + flight.Heading * ParticleConfig.ShotRingAhead;
        foreach (var ring in _rings)
            if (Vector3.DistanceSquared(ring, at) < 1f) return;
        _rings.Add(at);
        flight.Heading.BillboardBasis(out var right, out var up);
        sprites.Lay(flight.Look.Flash, at, up, right);
    }

    // Lays the stretch flown since the last update: a streak and a curl at every step of their own spacing
    private void Follow(Flight flight, Vector3 eye)
    {
        var projectile = flight.Projectile;
        var step = projectile.Position - flight.Last;
        var length = step.Length();
        if (projectile.Velocity.LengthSquared() > 1e-4f) flight.Heading = Vector3.Normalize(projectile.Velocity);
        if (length > 1e-4f && !flight.Ended && InReach(projectile.Position, eye))
        {
            var before = flight.Flown;
            foreach (var at in Steps(before, before + length, ParticleConfig.ShotStreakEvery))
                sprites.Throw(flight.Look.Streak, flight.Last + step * ((at - before) / length),
                    flight.Heading * ParticleConfig.ShotStreakDrift);
            flight.Heading.BillboardBasis(out var right, out var up);
            foreach (var at in Steps(before, before + length, ParticleConfig.ShotCurlEvery))
            {
                var (sin, cos) = MathF.SinCos(at / ParticleConfig.ShotCurlTurnBlocks * MathF.Tau);
                var outward = right * cos + up * sin;
                sprites.Throw(flight.Look.Curl,
                    flight.Last + step * ((at - before) / length) + outward * ParticleConfig.ShotCurlRadius,
                    outward * ParticleConfig.ShotCurlSpread);
            }
        }
        flight.Flown += length;
        flight.Last = projectile.Position;
        if (!projectile.Landed || flight.Ended) return;
        // A client's copy rests where it struck until the server's next snapshot takes it
        if (InReach(flight.Last, eye)) Burst(flight);
        flight.Ended = true;
    }

    /// <summary>The distances between <paramref name="from"/> (not counted) and <paramref name="to"/> that are whole
    /// multiples of <paramref name="every"/>, past the stretch in front of the bow that stays clear.</summary>
    internal static IEnumerable<float> Steps(float from, float to, float every)
    {
        for (var n = MathUtils.FloorToInt(from / every) + 1; n * every <= to; n++)
            if (n * every >= ParticleConfig.ShotTrailClear) yield return n * every;
    }

    private void Burst(Flight flight)
    {
        Vector3? tint = null;
        if (flight.Look.Tinted)
        {
            var (r, g, b) = PickupSparkle.Tint(PickupSparkle.BaseColor(flight.Projectile.ItemId, Rarity.Common));
            tint = new Vector3(r, g, b) / 255f;
        }
        // Back out of what it struck, or the face would hide half of it
        var at = flight.Last - flight.Heading * ParticleConfig.ShotBurstBack;
        sprites.Puff(flight.Look.Burst, at, 1, 0f, tint);
        for (var i = 0; i < ParticleConfig.ShotBurstChips; i++)
        {
            var scatter = new Vector3(Random.Shared.NextSingle() - 0.5f, Random.Shared.NextSingle() * 0.7f,
                Random.Shared.NextSingle() - 0.5f) * (2f * ParticleConfig.ShotChipSpeed);
            sprites.Throw(flight.Look.Chips, at, scatter - flight.Heading * (ParticleConfig.ShotChipSpeed * 0.5f), tint);
        }
    }

    // One shot in the air: where its trail has got to
    private sealed class Flight(ThrownProjectile projectile)
    {
        internal ThrownProjectile Projectile { get; } = projectile;
        internal ShotLook Look { get; } = ItemRegistry.TryGet(projectile.BowId)?.Bow?.FullDraw ?? ShotLook.Air;
        internal Vector3 Last { get; set; } = projectile.Position;
        internal Vector3 Heading { get; set; } = projectile.Velocity.NormalizeSafeOr(Vector3.UnitZ);
        internal float Flown { get; set; }
        internal bool Seen { get; set; }
        internal bool Ended { get; set; }
    }
}
