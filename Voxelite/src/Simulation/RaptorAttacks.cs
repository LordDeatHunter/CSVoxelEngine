using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation;

/// <summary>
/// What the galeraptors' attacks do to players, on the authoritative side only (owned by <see cref="SkyMobManager"/>):
/// it hands the <b>turn</b> to one raptor per target (the rest wait, <see cref="GiveTurn"/>), bills a rush's <b>rake</b>
/// to the first chest in reach and tells the raptor whether it landed or was turned, throws the <b>feather volley</b>
/// (plain <see cref="MobMissiles"/>, which a block stops), blows the <b>wing gust</b> down the cone it aimed (a push
/// along the ground as far as <see cref="GustPush"/> finds safe, never twice within
/// <see cref="GaleraptorConfig.GustStackSeconds"/> on one target), and hangs the <b>boulder</b> in the talons until it
/// is let go, flies it down and bursts it over the disc it aimed at. Every hit goes through the two billing calls it is
/// given, neither of which takes a lift, with its knockback cut to end on the ground (<see cref="GustPush.CapSpeed"/>):
/// no raptor attack can raise a player or shove one off an island. GL-free, main thread only.
/// </summary>
internal sealed class RaptorAttacks
{
    /// <summary>The item a volley's feather flies as.</summary>
    public const string FeatherItem = "raptor_feather";

    /// <summary>The item a boulder is drawn as, in the talons and falling.</summary>
    public const string BoulderItem = "sky_boulder";

    private readonly ushort _featherId = ContentRegistry.RequireItem(FeatherItem).Id;
    private readonly ushort _boulderId = ContentRegistry.RequireItem(BoulderItem).Id;
    private readonly Func<Galeraptor, IMobTarget, int, HitKind, float, bool> _strike;
    private readonly Func<IMobTarget, int, HitKind, Vector3, float, string, bool> _hit;
    private readonly MobMissiles _feathers = new();
    private readonly List<Rock> _rocks = [];
    private readonly List<ThrownProjectile> _rockBodies = [];
    // The targets some raptor is attacking this frame: nobody else may start on them
    private readonly List<IMobTarget> _taken = [];
    // Whom a gust pushed lately, and for how much longer no other gust pushes them
    private readonly List<(IMobTarget Target, float Left)> _gusted = [];

    /// <param name="strike">Bills a raptor's own blow of a damage and kind with a horizontal knockback speed, shoved
    /// away from the raptor; returns whether it landed (<c>RealmMobManager.Strike</c>, without a lift).</param>
    /// <param name="hit">Bills a hit of a damage and kind from a point with a horizontal knockback speed, named by its
    /// attacker; returns whether it landed (<c>RealmMobManager.Hit</c>, without a lift).</param>
    public RaptorAttacks(Func<Galeraptor, IMobTarget, int, HitKind, float, bool> strike,
        Func<IMobTarget, int, HitKind, Vector3, float, string, bool> hit)
    {
        _strike = strike;
        _hit = hit;
    }

    /// <summary>The feathers in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Feathers => _feathers.Flying;

    /// <summary>The boulders in the talons and falling; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Boulders => _rockBodies;

    /// <summary>The start of a frame: the gust clocks run down and the turns are counted afresh from the raptors
    /// already attacking.</summary>
    public void BeginFrame(IReadOnlyList<SkyMob> mobs, float deltaTime)
    {
        for (var i = _gusted.Count - 1; i >= 0; i--)
        {
            var left = _gusted[i].Left - deltaTime;
            if (left <= 0f) _gusted.RemoveAt(i);
            else _gusted[i] = (_gusted[i].Target, left);
        }

        _taken.Clear();
        for (var i = 0; i < mobs.Count; i++)
            if (mobs[i] is Galeraptor raptor) NoteTurn(raptor);
    }

    /// <summary>Before <paramref name="raptor"/>'s update: it may start an attack on <paramref name="target"/> only
    /// while no other raptor is attacking that target (one in an attack of its own keeps its turn).</summary>
    public void GiveTurn(Galeraptor raptor, IMobTarget? target) =>
        raptor.HasTurn = raptor.IsEngaged || target == null || !_taken.Contains(target);

    /// <summary>After <paramref name="raptor"/>'s update: bills its rake, throws its volley, blows its gust and takes
    /// the rock it grabbed.</summary>
    public void Land(Galeraptor raptor, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        NoteTurn(raptor);
        if (raptor.CanRake) Rake(raptor, targets, chunks);
        if (raptor.TryTakeVolley(out var origin, out var aim)) Throw(raptor, origin, aim);
        if (raptor.TryTakeGust(out var cone)) Blow(raptor, cone, targets, chunks);
        if (!raptor.TryTakeBoulderGrab()) return;
        var body = new ThrownProjectile(_boulderId, raptor.RockPoint, Vector3.Zero, 0f, 1f,
            lifeSeconds: GaleraptorConfig.BoulderCarryMaxSeconds + GaleraptorConfig.BoulderAimSeconds
                         + GaleraptorConfig.BoulderFallMaxSeconds);
        _rocks.Add(new Rock(raptor, body, raptor.DangerDamage(raptor.BoulderDamage)));
        _rockBodies.Add(body);
    }

    /// <summary>After every raptor's update: flies the feathers and the rocks against <paramref name="targets"/>.</summary>
    public void UpdateFlying(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _feathers.Update(deltaTime, chunks, targets);
        var hits = _feathers.Hits;
        for (var i = 0; i < hits.Count; i++)
            _hit(hits[i].Target, hits[i].Damage, HitKind.Projectile, hits[i].Position,
                GustPush.CapSpeed(chunks, hits[i].Target.Eye, hits[i].Position, GaleraptorConfig.VolleyKnockbackSpeed),
                Galeraptor.EntityName);

        for (var i = _rocks.Count - 1; i >= 0; i--)
        {
            if (FlyRock(_rocks[i], deltaTime, chunks, targets)) continue;
            _rockBodies.Remove(_rocks[i].Body);
            _rocks.RemoveAt(i);
        }
    }

    private void NoteTurn(Galeraptor raptor)
    {
        if (raptor is { IsEngaged: true, IsDying: false, Victim: { } victim } && !_taken.Contains(victim))
            _taken.Add(victim);
    }

    // The rush rakes the first chest in reach, once: a hit that lands lets it fly on, one that is turned stuns it
    private void Rake(Galeraptor raptor, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || !Galeraptor.InRakeReach(raptor.Position, target.Eye)) continue;
            raptor.NoteRake(_strike(raptor, target, raptor.RakeDamage, HitKind.Melee,
                GustPush.CapSpeed(chunks, target.Eye, raptor.Position, GaleraptorConfig.RakeKnockbackSpeed)));
            return;
        }
    }

    // A fan of feathers about the line to the aim, each lofted just enough to arrive level
    private void Throw(Galeraptor raptor, Vector3 origin, Vector3 aim)
    {
        var to = aim - origin;
        var distance = to.Length();
        if (distance < 1e-3f) return;
        var seconds = distance / GaleraptorConfig.VolleySpeed;
        var loft = 0.5f * ThrownProjectile.Gravity * GaleraptorConfig.VolleyGravityScale * seconds;
        var count = raptor.VolleyFeathers;
        var damage = raptor.DangerDamage(raptor.VolleyDamage);
        for (var i = 0; i < count; i++)
        {
            var yaw = MathUtils.ToRadians((i - (count - 1) * 0.5f) * GaleraptorConfig.VolleySpreadDegrees);
            var heading = Vector3.Transform(to / distance, Matrix4x4.CreateRotationY(yaw));
            _feathers.Launch(_featherId, origin, heading * GaleraptorConfig.VolleySpeed + new Vector3(0f, loft, 0f), damage,
                GaleraptorConfig.VolleyGravityScale, GaleraptorConfig.VolleyLifeSeconds);
        }
    }

    // The gust pushes everyone standing in the aimed cone along the ground, away from the raptor, as far as the
    // ground allows; nobody a gust pushed a moment ago
    private void Blow(Galeraptor raptor, in RaptorMark cone, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
            if (target.IsImmune || !cone.Covers(feet)
                                || MathF.Abs(feet.Y - cone.Origin.Y) > GaleraptorConfig.GustHeightBlocks || RecentlyGusted(target))
                continue;
            var away = new Vector3(feet.X - raptor.Position.X, 0f, feet.Z - raptor.Position.Z);
            away = away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : cone.Forward;
            var speed = GustPush.SafeSpeed(chunks, feet, away, GaleraptorConfig.GustPushBlocks);
            if (_hit(target, GaleraptorConfig.GustDamage, HitKind.Area, feet - away, speed, raptor.LabelName))
                _gusted.Add((target, GaleraptorConfig.GustStackSeconds));
        }
    }

    private bool RecentlyGusted(IMobTarget target)
    {
        for (var i = 0; i < _gusted.Count; i++)
            if (ReferenceEquals(_gusted[i].Target, target)) return true;
        return false;
    }

    // One frame of a rock: hanging in its carrier's talons until they open (lost with a carrier that no longer holds
    // it), then falling until it touches the ground or somebody, where it bursts. False once it is gone.
    private bool FlyRock(Rock rock, float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        var carrier = rock.Carrier;
        if (!rock.Falling)
        {
            if (carrier.TryTakeBoulderRelease())
            {
                rock.Falling = true;
                rock.Body.MirrorSetState(carrier.RockPoint, Vector3.Zero);
            }
            else if (carrier.HoldsBoulder)
            {
                rock.Body.MirrorSetState(carrier.RockPoint, carrier.Velocity);
                return true;
            }
            else
            {
                return false;
            }
        }

        rock.FallSeconds += deltaTime;
        var flying = rock.Body.Update(deltaTime, chunks, null, out _)
                     && rock.FallSeconds < GaleraptorConfig.BoulderFallMaxSeconds;
        for (var t = 0; flying && t < targets.Count; t++)
            flying = !MobTargets.BodyTouches(targets[t].Eye, rock.Body.Position, GaleraptorConfig.BoulderHalfExtent);
        if (flying) return true;

        Burst(rock, targets, chunks);
        carrier.BoulderLanded();
        return false;
    }

    // Everyone standing in the disc that was aimed at (about where the rock came down, had its mark gone) is hit
    private void Burst(Rock rock, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        var disc = rock.Carrier.Mark is { Kind: RaptorMarkKind.Boulder } marked
            ? marked
            : RaptorMark.Boulder(rock.Body.Position);
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
            if (target.IsImmune || !disc.Covers(feet)
                                || MathF.Abs(feet.Y - disc.Origin.Y) > GaleraptorConfig.BoulderHeightBlocks)
                continue;
            _hit(target, rock.Damage, HitKind.Area, disc.Origin,
                GustPush.CapSpeed(chunks, target.Eye, disc.Origin, GaleraptorConfig.BoulderKnockbackSpeed), rock.Carrier.LabelName);
        }
    }

    private sealed class Rock(Galeraptor carrier, ThrownProjectile body, int damage)
    {
        public Galeraptor Carrier { get; } = carrier;
        public ThrownProjectile Body { get; } = body;
        public int Damage { get; } = damage;
        public bool Falling;
        public float FallSeconds;
    }
}
