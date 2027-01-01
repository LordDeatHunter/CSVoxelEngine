using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Simulation;

/// <summary>
/// The missiles a mob manager's kinds launch at players (a hell caster's fire bolts, a skeleton's arrows, the
/// Skeleton King's bones and slam shards): plain <see cref="ThrownProjectile"/>s flying under gravity, each carrying
/// its launcher's damage. Each update flies them, stops one on any target it touches (an immune target is spared),
/// records the first non-immune target it touched as a hit (<see cref="Hits"/>; a ground-only missile, the slam's rubble,
/// passes through a target in the air as if it were not there), and drops a missile that touched
/// someone or struck a block or outlived its flight. A missile never touches a mob, so a launcher's own kind is
/// never hurt by it. The owning manager bills the hits and adds its own extras (a burn, a trail).
/// GL-free, main thread only, allocation-free per frame.
/// </summary>
internal sealed class MobMissiles
{
    private readonly List<ThrownProjectile> _flying = [];
    // Parallel to _flying: the damage each missile carries (its launcher's, already scaled)
    private readonly List<int> _damage = [];
    // Parallel to _flying: whether the missile only touches grounded targets (a jump clears it)
    private readonly List<bool> _groundOnly = [];
    // Parallel to _flying: half the edge of the cube each missile touches a body with
    private readonly List<float> _touch = [];
    private readonly List<MissileHit> _hits = [];
    private readonly List<Vector3> _landings = [];

    /// <summary>Where missiles struck a block during the most recent <see cref="Update"/> (a glob that splats).</summary>
    public IReadOnlyList<Vector3> Landings => _landings;

    /// <summary>The missiles in flight; drawn and mirrored like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Flying => _flying;

    /// <summary>The non-immune targets the missiles touched during the most recent <see cref="Update"/>.</summary>
    public IReadOnlyList<MissileHit> Hits => _hits;

    /// <summary>Launches a missile of item <paramref name="itemId"/> carrying <paramref name="damage"/>, falling under
    /// <paramref name="gravityScale"/> of the throw gravity and spent after <paramref name="lifeSeconds"/> (a bone
    /// shard's are shorter than an arrow's). A <paramref name="groundOnly"/> missile (the slam's rubble) never touches a
    /// target in the air (<see cref="IMobTarget.IsGrounded"/> false), so a jump dodges it. A missile drawn bigger than a
    /// thrown item (a yeti's boulder) touches bodies with a cube <paramref name="touchHalfExtent"/> to each side.</summary>
    public ThrownProjectile Launch(ushort itemId, Vector3 origin, Vector3 velocity, int damage, float gravityScale = 1f,
        float lifeSeconds = PlayerConfig.ThrowLifetimeSeconds, bool groundOnly = false,
        float touchHalfExtent = ThrownProjectile.HalfExtent)
    {
        var missile = new ThrownProjectile(itemId, origin, velocity, 0f, 1f, gravityScale, lifeSeconds);
        _flying.Add(missile);
        _damage.Add(damage);
        _groundOnly.Add(groundOnly);
        _touch.Add(touchHalfExtent);
        return missile;
    }

    /// <summary>
    /// Flies every missile one frame against <paramref name="targets"/>, refilling <see cref="Hits"/> with the
    /// first non-immune target each touched; a missile that touched any target, struck a block or outlived its
    /// flight is dropped.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _hits.Clear();
        _landings.Clear();
        for (var i = _flying.Count - 1; i >= 0; i--)
        {
            var missile = _flying[i];
            var alive = missile.Update(deltaTime, chunks, null, out _);

            var touched = false;
            for (var t = 0; t < targets.Count; t++)
            {
                var target = targets[t];
                if (_groundOnly[i] && !target.IsGrounded) continue;
                if (!MobTargets.BodyTouches(target.Eye, missile.Position, _touch[i])) continue;
                touched = true;
                if (target.IsImmune) continue;
                _hits.Add(new MissileHit(target, _damage[i],
                    MobTargets.MissileSource(target.Eye, missile.Position, missile.Velocity)));
                break;
            }

            if (!touched && alive) continue;
            if (!touched && missile.Landed) _landings.Add(missile.Position);
            _flying.RemoveAt(i);
            _damage.RemoveAt(i);
            _groundOnly.RemoveAt(i);
            _touch.RemoveAt(i);
        }
    }

    /// <summary>Drops the missile at <paramref name="index"/> of <see cref="Flying"/> (a trap's dart that struck a mob, which
    /// the owner tests itself).</summary>
    public void Drop(int index)
    {
        _flying.RemoveAt(index);
        _damage.RemoveAt(index);
        _groundOnly.RemoveAt(index);
        _touch.RemoveAt(index);
    }

    /// <summary>One missile hit: who it touched, the damage it carried and the point it came from
    /// (<see cref="MobTargets.MissileSource"/>).</summary>
    public readonly record struct MissileHit(IMobTarget Target, int Damage, Vector3 Position);
}
