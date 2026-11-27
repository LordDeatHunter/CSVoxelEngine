using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental: the volcano dungeon's boss, a legless column of living magma that lives in the chamber's lava
/// pool (summoned by <c>VolcanoBoss</c>). It never walks: submerged it is a puddle that takes no damage and glides
/// through the lava to its next spot, now and then the platform's center opening (where players on the ring reach it
/// with melee) and otherwise somewhere in the open pool; there it <b>emerges</b>, fights for a while and <b>submerges</b>
/// again. Up, a target in reach is struck (a one-armed <b>slam</b> or <b>sweep</b> on the target's side, now and then a
/// two-fisted <b>smash</b>, each landing at its clip's <see cref="ImpactEvent"/>; a smash also shakes the view and
/// boulders loose from the chamber's walls, <see cref="TryTakeSmashLanded"/>); a farther one with a clear line is
/// <b>spat</b> at (a fan of magma bolts at <see cref="ReleaseEvent"/>). Emerging and submerging are counted with the
/// attacks (<see cref="RealmMob.AttackCount"/>), so a client's mirror plays them and knows from the count alone
/// whether the body is down (<see cref="IsSubmerged"/>). Its feet stay on the lava's surface, where the model's y = 0
/// is. A boss: its pool is never scaled (it spawns at tier 0) and the HUD shows its bar. Main thread only.
/// </summary>
public sealed class MagmaElemental : CaveMob
{
    /// <summary>The entity file name (<c>assets/data/entities/magma_elemental.json</c>).</summary>
    public const string EntityName = "magma_elemental";

    public const string SubmergeClip = "submerge";
    public const string EmergeClip = "emerge";
    public const string PoolClip = "pool";
    public const string SlamRightClip = "slam_r";
    public const string SlamLeftClip = "slam_l";
    public const string SweepRightClip = "sweep_r";
    public const string SweepLeftClip = "sweep_l";
    public const string SmashClip = "smash";
    public const string SpitClip = "spit";

    /// <summary>Timeline event on the strike clips at which the blow lands.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the spit clip at which the bolts leave the mouth.</summary>
    public const string ReleaseEvent = "release";

    // The attack-count variants, in AttackClipOf's order; a fresh count (0) is submerged
    private const int SubmergeVariant = 0;
    private const int EmergeVariant = 1;
    private const int SlamRightVariant = 2;
    private const int SlamLeftVariant = 3;
    private const int SweepRightVariant = 4;
    private const int SweepLeftVariant = 5;
    private const int SmashVariant = 6;
    private const int SpitVariant = 7;

    private static readonly string[] Clips =
        [SubmergeClip, EmergeClip, SlamRightClip, SlamLeftClip, SweepRightClip, SweepLeftClip, SmashClip, SpitClip];

    /// <summary>The kinds of blow, which the manager lands at the impact.</summary>
    public enum Strike { Slam, Sweep, Smash }

    private float _surface;
    private VolcanoSite _site;
    private bool _siteKnown;
    private Vector2 _destination;
    private bool _atCenter = true;
    private float _phaseTimer;
    private float _meleeCooldown;
    private float _spitCooldown = MobConfig.MagmaElementalSpitCooldownSeconds;
    private Strike _strike;
    private int _strikeSide;
    private readonly AimTracker _aim = new();

    /// <param name="position">The body center; its feet (or, inside a volcano's chamber, the chamber's lava surface, found on
    /// its first own frame) are the surface it stands in for life. It always starts down, with no spawn clip: it rises
    /// by emerging. A client's mirror never looks its volcano up (a client runs no worldgen): the server places it.</param>
    public MagmaElemental(EntityType type, Vector3 position, int tier)
        : base(type, position, tier, 1f, spawnIn: false)
    {
        _surface = position.Y - BodyHeight * 0.5f;
        _destination = new Vector2(position.X, position.Z);
        _phaseTimer = MobConfig.MagmaElementalMinSubmergedSeconds;
        Position = new Vector3(position.X, _surface + BodyHeight * 0.5f, position.Z);
        SetGait();
    }

    /// <inheritdoc />
    public override bool IsBoss => true;

    /// <inheritdoc />
    public override float BossBarRange => MobConfig.MagmaElementalBossBarRangeBlocks;

    /// <inheritdoc />
    public override string AttackClip => SubmergeClip;

    /// <inheritdoc />
    protected override int AttackVariants => Clips.Length;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => Clips[variant];

    /// <summary>Whether the body is down in the lava (melting, a puddle gliding, not yet risen): the last clip the attack
    /// count names is the melt. A down body is short and takes no damage. A fresh one starts down.</summary>
    public bool IsSubmerged => AttackClipFor(AttackCount) == SubmergeClip;

    /// <summary>Whether it is down in, or up out of, the platform's center opening rather than the open pool.</summary>
    public bool AtCenter => _atCenter;

    /// <inheritdoc />
    protected override float BaseBodyHeight =>
        IsSubmerged ? MobConfig.MagmaElementalSubmergedHeight : MobConfig.MagmaElementalHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => MobConfig.MagmaElementalHalfExtent;

    /// <inheritdoc />
    public override float DeathSeconds => 2.6f;

    /// <inheritdoc />
    protected override float WalkSpeed => 0f;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <summary>Where the spit's bolts leave: the mouth, in front of the head.</summary>
    public Vector3 SpitOrigin => Feet + Forward * 1.6f + new Vector3(0f, MobConfig.MagmaElementalHeight * 0.75f, 0f);

    /// <summary>Throws, naming the model file, unless the model holds the puddle and the head, the idle and pool loops,
    /// every clip the attack count names, each strike with its impact event and the spit with its release.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Magma Elemental";
        EntityContract.RequireParts(type, kind, ["Pool", "Head"]);
        EntityContract.RequireClip(type, kind, EntityAnimator.IdleClip);
        EntityContract.RequireClip(type, kind, PoolClip);
        EntityContract.RequireClip(type, kind, SubmergeClip);
        EntityContract.RequireClip(type, kind, EmergeClip);
        foreach (var strike in new[] { SlamRightClip, SlamLeftClip, SweepRightClip, SweepLeftClip, SmashClip })
            EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, strike), ImpactEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, SpitClip), ReleaseEvent);
    }

    /// <summary>A down body takes no damage: the lava shields it.</summary>
    public override void TakeDamage(int amount)
    {
        if (IsSubmerged) return;
        base.TakeDamage(amount);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        SetGait();
        base.AnimateMirror(deltaTime);
        // A mirror never lands a blow (the server bills it), but its smash still shakes the view where it strikes
        if (Animation.ConsumeEvent(ImpactEvent) && AttackClipFor(AttackCount) == SmashClip) _smashLanded = SmashPoint;
    }

    // Down, the puddle's loop is the resting pose; up, the idle
    private void SetGait()
    {
        var clip = IsSubmerged ? PoolClip : EntityAnimator.IdleClip;
        Animation.SetGait(clip, clip, 1f);
    }

    /// <summary>
    /// The life cycle, every frame whether or not anyone is chased: a clip plays out; down, it glides to its spot and,
    /// there and down long enough, emerges; up, once its time there is spent, it submerges and picks its next spot.
    /// </summary>
    protected override void TickCooldowns(float scaledDelta)
    {
        KnowSite();
        _meleeCooldown = MathF.Max(0f, _meleeCooldown - scaledDelta);
        _spitCooldown = MathF.Max(0f, _spitCooldown - scaledDelta);
        _phaseTimer -= scaledDelta;
        _aim.Track(scaledDelta, Animation.IsActionPlaying);
        SetGait();
        if (IsDying || Animation.IsActionPlaying) return;

        if (IsSubmerged)
        {
            if (_phaseTimer > 0f || !Arrived) return;
            StartAttack(EmergeVariant);
            var stay = MathUtils.Lerp(MobConfig.MagmaElementalSurfacedMinSeconds, MobConfig.MagmaElementalSurfacedMaxSeconds,
                Random.Shared.NextSingle());
            _phaseTimer = _atCenter ? stay * MobConfig.MagmaElementalCenterStayFactor : stay;
            Position = new Vector3(Position.X, _surface + BodyHeight * 0.5f, Position.Z);
            return;
        }

        if (_phaseTimer > 0f) return;
        StartAttack(SubmergeVariant);
        _phaseTimer = MobConfig.MagmaElementalMinSubmergedSeconds;
        PickDestination();
    }

    // The volcano it lives in and its lava's surface, looked up on its first own frame (only the authoritative side runs one)
    private void KnowSite()
    {
        if (_siteKnown) return;
        _siteKnown = true;
        _site = VolcanoSites.At(Position.X, Position.Z);
        if (_site.Exists && _site.Deep.Exists && Position.Y < VolcanoShape.ChamberTop)
            _surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1;
    }

    private bool Arrived => Vector2.DistanceSquared(new Vector2(Position.X, Position.Z), _destination) < 0.01f;

    // The next spot: now and then the opening's center, otherwise open lava clear of every footing yet near enough one
    // (an arm, the ring or a stepping stone) for a player standing there to reach it
    private void PickDestination()
    {
        if (!_site.Exists || !_site.Deep.Exists)
        {
            _atCenter = true;
            return;
        }
        var center = new Vector2(_site.Deep.AxisX + 0.5f, _site.Deep.AxisZ + 0.5f);
        if (!_atCenter && Random.Shared.NextSingle() < MobConfig.MagmaElementalCenterChance)
        {
            _destination = center;
            _atCenter = true;
            return;
        }
        for (var attempt = 0; attempt < 64; attempt++)
        {
            var angle = Random.Shared.NextSingle() * MathF.Tau;
            var radius = MathF.Sqrt(Random.Shared.NextSingle()) * VolcanoArena.PoolRadius;
            var (dx, dz) = (MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
            if (!IsFightingSpot(_site, dx - 0.5, dz - 0.5)) continue;
            _destination = center + new Vector2(dx, dz);
            _atCenter = false;
            return;
        }
        _destination = center;
        _atCenter = true;
    }

    /// <summary>Whether an axis-relative spot is one the body may surface at away from the center: open lava its body
    /// clears every footing by <see cref="MobConfig.MagmaElementalArmClearance"/> in, with some footing within
    /// <see cref="MobConfig.MagmaElementalFootingReach"/> of its body's edge, so a player there can strike it.</summary>
    internal static bool IsFightingSpot(VolcanoSite site, double dx, double dz)
    {
        if (!VolcanoArena.IsOpenLava(site, dx, dz, MobConfig.MagmaElementalArmClearance + MobConfig.MagmaElementalHalfExtent))
            return false;
        return VolcanoArena.FootingDistance(site, dx, dz)
               <= MobConfig.MagmaElementalFootingReach + MobConfig.MagmaElementalHalfExtent;
    }

    /// <summary>Never walks: down it glides toward its spot, its feet always on the lava's surface.</summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        KnowSite();
        var at = new Vector2(Position.X, Position.Z);
        if (IsSubmerged && !Animation.IsActionPlaying && !IsDying)
        {
            var to = _destination - at;
            var step = MobConfig.MagmaElementalTravelSpeed * deltaTime;
            at = to.LengthSquared() <= step * step ? _destination : at + Vector2.Normalize(to) * step;
        }
        Position = new Vector3(at.X, _surface + BodyHeight * 0.5f, at.Y);
        SetVelocity(Vector3.Zero);
        Animation.Update(deltaTime, 0f);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (IsSubmerged) return Vector3.Zero;

        if (dist <= MobConfig.MagmaElementalMeleeReach && InHeightBand(target.Eye))
        {
            if (_meleeCooldown > 0f) return Vector3.Zero;
            // The arm on the target's side, judged as the body turns to face it
            _strikeSide = Vector3.Dot(toward, Right) >= 0f ? 1 : -1;
            var roll = Random.Shared.NextSingle();
            if (roll < MobConfig.MagmaElementalSmashShare)
            {
                _strike = Strike.Smash;
                StartAttack(SmashVariant);
            }
            else if (roll < MobConfig.MagmaElementalSmashShare
                     + (1f - MobConfig.MagmaElementalSmashShare) * MobConfig.MagmaElementalSweepShare)
            {
                _strike = Strike.Sweep;
                StartAttack(_strikeSide > 0 ? SweepRightVariant : SweepLeftVariant);
            }
            else
            {
                _strike = Strike.Slam;
                StartAttack(_strikeSide > 0 ? SlamRightVariant : SlamLeftVariant);
            }
            _meleeCooldown = MobConfig.MagmaElementalMeleeCooldownSeconds;
            return Vector3.Zero;
        }

        if (dist <= MobConfig.MagmaElementalSpitRange && _spitCooldown <= 0f && SeesTarget(SpitOrigin, target, chunks))
        {
            _aim.Lock(target, chunks);
            StartAttack(SpitVariant);
            _spitCooldown = MobConfig.MagmaElementalSpitCooldownSeconds;
        }
        return Vector3.Zero;
    }

    // Whether a target's feet stand within the strikes' height band over the lava
    private bool InHeightBand(Vector3 eye)
    {
        var feet = eye.Y - Camera.EyeHeight;
        return feet >= _surface - MobConfig.MagmaElementalStrikeBelow && feet <= _surface + MobConfig.MagmaElementalStrikeAbove;
    }

    /// <summary>Whether the blow of <paramref name="strike"/> catches a target whose eye is at <paramref name="eye"/>:
    /// inside the height band; a slam or smash within its radius of the point ahead (a slam on its arm's side of it),
    /// a sweep anywhere in reach on its arm's side.</summary>
    public bool StrikeCatches(Strike strike, int side, Vector3 eye)
    {
        if (!InHeightBand(eye)) return false;
        var to = new Vector3(eye.X - Position.X, 0f, eye.Z - Position.Z);
        if (strike == Strike.Sweep)
            return to.Length() <= MobConfig.MagmaElementalMeleeReach && Vector3.Dot(to, Right) * side >= -1f;
        var ahead = Forward * MobConfig.MagmaElementalStrikeAhead + Right * (strike == Strike.Slam ? side * 1.5f : 0f);
        var radius = strike == Strike.Smash ? MobConfig.MagmaElementalSmashRadius : MobConfig.MagmaElementalSlamRadius;
        return (to - ahead).Length() <= radius;
    }

    /// <summary>True once per blow, at its clip's impact: which blow and on which side; the manager lands it. A smash
    /// is also kept for its show (<see cref="TryTakeSmashLanded"/>).</summary>
    public bool TryTakeStrike(out Strike strike, out int side)
    {
        strike = _strike;
        side = _strikeSide;
        if (!Animation.ConsumeEvent(ImpactEvent)) return false;
        if (strike == Strike.Smash) _smashLanded = SmashPoint;
        return true;
    }

    // Where the last smash's fists struck the lava, until its show takes it (cosmetic; null when none is pending)
    private Vector3? _smashLanded;

    // Where the two fists of a smash come down: ahead of the body, on the lava's surface
    private Vector3 SmashPoint => Feet + Forward * MobConfig.MagmaElementalStrikeAhead;

    /// <summary>True once per smash whose fists have landed, with where: the screen shake's cue, on the authoritative
    /// world (the manager took the impact) and on a client's mirror (its own smash clip reached the impact).</summary>
    public bool TryTakeSmashLanded(out Vector3 at)
    {
        at = _smashLanded ?? default;
        if (_smashLanded == null) return false;
        _smashLanded = null;
        return true;
    }

    /// <summary>The volcano whose chamber it lives in, known from its first own frame on the authoritative side (a
    /// client's mirror never looks it up); false outside one.</summary>
    internal bool TryGetSite(out VolcanoSite site)
    {
        site = _site;
        return _siteKnown && _site.Exists && _site.Deep.Exists;
    }

    /// <summary>True once per spit, at the spit clip's release: where the bolts leave and the launch velocity of the
    /// middle one, aimed at the target's chest (<see cref="AimTracker"/>); the manager fans the rest round it.</summary>
    public bool TryTakeSpitRelease(out Vector3 origin, out Vector3 velocity)
    {
        origin = default;
        velocity = default;
        if (!Animation.ConsumeEvent(ReleaseEvent)) return false;

        origin = SpitOrigin;
        _aim.Solve(origin, MobConfig.MagmaElementalBoltSpeed, ThrownProjectile.Gravity, out velocity);
        return true;
    }
}
