using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Arcana.Casting.Forces;

/// <summary>
/// The arrows and enemy spells in flight as the field forms act on them, authoritative and main thread only: which
/// ones are enemy missiles (every projectile in the air that no player threw or shot), and those a pane or a bouncing
/// spell returned, followed until they strike a mob on their way back (as their returner's blow) or end. A returned
/// missile flies back toward where it was launched from, so it finds its shooter.
/// </summary>
internal sealed class MissileGrip(World world)
{
    private readonly List<(ThrownProjectile Missile, PlayerContext Returner, float Left)> _returned = [];

    /// <summary>Every projectile in the air (players' throws included).</summary>
    public IReadOnlyList<ThrownProjectile> All => world.Projectiles;

    /// <summary>Whether <paramref name="missile"/> is one a spell may turn: not a player's throw or shot, still flying.</summary>
    public bool IsEnemy(ThrownProjectile missile)
    {
        if (missile.ThrowerId != 0 || missile.Landed || missile.IsExpired) return false;
        var thrown = world.Throws.Thrown;
        for (var i = 0; i < thrown.Count; i++)
            if (ReferenceEquals(thrown[i], missile)) return false;
        return !IsReturned(missile);
    }

    /// <summary>Whether a spell already returned <paramref name="missile"/>.</summary>
    public bool IsReturned(ThrownProjectile missile)
    {
        foreach (var (returned, _, _) in _returned)
            if (ReferenceEquals(returned, missile)) return true;
        return false;
    }

    /// <summary>
    /// Sends <paramref name="missile"/> back toward where it was launched from, a little faster than it came, as
    /// <paramref name="returner"/>'s: it may now strike mobs (its shooter first of all) and no longer counts as an enemy
    /// missile.
    /// </summary>
    public void Return(ThrownProjectile missile, PlayerContext returner)
    {
        var back = missile.Origin - missile.Position;
        var speed = MathF.Max(missile.Velocity.Length(), 4f) * FieldFormsConfig.ReturnSpeedShare;
        var direction = back.LengthSquared() > 1e-4f ? Vector3.Normalize(back) : -Vector3.Normalize(missile.Velocity);
        // Aimed a little high, so the arc of a missile that falls ends at the shooter rather than its feet
        var flight = back.Length() / speed;
        missile.Redirect(direction * speed + Vector3.UnitY * (ThrownProjectile.Gravity * missile.GravityScale * flight * 0.5f));
        _returned.Add((missile, returner, FieldFormsConfig.ReturnedTrackSeconds));
    }

    /// <summary>
    /// Returns every enemy missile within <paramref name="radius"/> of <paramref name="center"/> (and a little slack)
    /// that is still coming closer, as <paramref name="returner"/>'s (<see cref="Return"/>); how many it returned.
    /// </summary>
    public int ReturnWithin(PlayerContext returner, Vector3 center, float radius)
    {
        var count = 0;
        var reach = radius + FieldFormsConfig.ReturnSlackBlocks;
        var all = All;
        for (var i = 0; i < all.Count; i++)
        {
            var missile = all[i];
            if (Vector3.DistanceSquared(missile.Position, center) > reach * reach || !IsEnemy(missile)) continue;
            if (Vector3.Dot(missile.Velocity, center - missile.Position) <= 0f) continue;
            Return(missile, returner);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Bends every enemy missile within <paramref name="radius"/> of <paramref name="point"/> toward it by at most
    /// <paramref name="turn"/> radians, keeping its speed; one that reaches the point is swallowed (it ends there).
    /// </summary>
    public void DrawWithin(Vector3 point, float radius, float turn)
    {
        var all = All;
        for (var i = 0; i < all.Count; i++)
        {
            var missile = all[i];
            var to = point - missile.Position;
            if (to.LengthSquared() > radius * radius || !IsEnemy(missile)) continue;
            if (to.LengthSquared() < 0.36f)
            {
                missile.Spend();
                continue;
            }
            var speed = missile.Velocity.Length();
            missile.Redirect(Seeking.Turn(missile.Velocity, to, turn) * speed);
        }
    }

    /// <summary>Follows the returned missiles: one that touches a mob strikes it for its own damage and ends.</summary>
    public void Update(float deltaTime)
    {
        for (var i = _returned.Count - 1; i >= 0; i--)
        {
            var (missile, returner, left) = _returned[i];
            left -= deltaTime;
            if (left <= 0f || missile.Landed || missile.IsExpired)
            {
                _returned.RemoveAt(i);
                continue;
            }
            _returned[i] = (missile, returner, left);
            if (ThrownProjectile.FindMobHit(missile.Position, ThrownProjectile.HalfExtent * 2f, world.Mobs) is not { } mob)
                continue;
            var from = missile.Position - missile.Velocity * 0.05f;
            // A bolt of fire sent back at what stands fire rings off it, as its returner's fire spell would
            if (mob.ShrugsOff(ItemRegistry.TryGet(missile.ItemId)?.MissileEffect)) world.Strikes.Glance(mob, from);
            else world.Strikes.StrikeMob(mob, Math.Max(1, missile.Damage), from, returner.Health);
            missile.Spend();
            _returned.RemoveAt(i);
        }
    }
}
