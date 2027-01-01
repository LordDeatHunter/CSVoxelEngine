using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.TowerMobs;

/// <summary>
/// The Skeleton King: the battle tower's boss, raised once by the roof altar's ritual. A big undead humanoid driven
/// by a <see cref="SkeletonKingBrain"/>: in slam reach it smashes its club down (the slam clip; the shockwave goes out
/// at <see cref="ImpactEvent"/>, <see cref="TryTakeSlamImpact"/>, and the ground heaves where the club lands,
/// <see cref="TryTakeSlamLanded"/>), at range it throws a burst of bones (the volley clip: from
/// <see cref="ReleaseEvent"/> the bones leave one after another, <see cref="TryTakeBurstBone"/>), and from phase 2 it calls up skeletons
/// (the summon clip, at <see cref="SummonEvent"/>, <see cref="TryTakeSummon"/>); the manager lands each one. It is
/// leashed to its <see cref="Home"/> on the tower roof: past the leash it walks home (<see cref="HomeMove"/>), and
/// knocked well past it or off the roof it is put back (<see cref="EnforceLeash"/>). With no target engaged for
/// <see cref="MobConfig.SkeletonKingResetSeconds"/> a hurt king heals to full and starts the fight over. Not
/// difficulty-scaled: its pool is its kind's, so a client mirror's boss bar reads the same share. Five attack variants
/// share the replicated attack count by remainder (slam, volley, summon, the block rise on the rise clip, rain on the
/// invoke clip). It sends out block rises (<see cref="Eruptions"/>, one line per phase); from phase 2 it is
/// <see cref="Warded"/> while its skeletons live; in phase 3 bone rains (<see cref="Rains"/>); a client's mirror runs
/// both from its own clip events for their looks. Every attack with a held wind-up marks where it will land the moment
/// it starts (<see cref="Telegraph"/>), for the looks. Main thread only.
/// </summary>
public sealed class SkeletonKing : RealmMob
{
    /// <summary>The entity file name (<c>assets/data/entities/skeleton_king.json</c>).</summary>
    public const string EntityName = "skeleton_king";

    /// <summary>The slam clip, attack variant <see cref="SlamVariant"/>.</summary>
    public const string SlamClip = "slam";

    /// <summary>Timeline event on the slam clip at which the club hits the ground and the shockwave goes out.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>The volley clip, attack variant <see cref="VolleyVariant"/>.</summary>
    public const string VolleyClip = "volley";

    /// <summary>Timeline event on the volley clip at which the bones leave the hand.</summary>
    public const string ReleaseEvent = "release";

    /// <summary>The summon clip, attack variant <see cref="SummonVariant"/>: the club held out in front in both hands.</summary>
    public const string SummonClip = "summon";

    /// <summary>The invoke clip (both arms raised and spread), for the rain, the cage and the roar; its
    /// <see cref="SummonEvent"/> starts their hazard.</summary>
    public const string InvokeClip = "invoke";

    /// <summary>The block rise's clip (attack variant <see cref="EruptionVariant"/>): the club raised behind, the free
    /// arm pointing the lines out, then driven down at the <see cref="ReleaseEvent"/>, which sends them.</summary>
    public const string RiseClip = "rise";

    /// <summary>Timeline event on the summon clip at which the skeletons rise.</summary>
    public const string SummonEvent = "summon";

    /// <summary>The attack variant of the slam.</summary>
    public const int SlamVariant = 0;

    /// <summary>The attack variant of the volley.</summary>
    public const int VolleyVariant = 1;

    /// <summary>The attack variant of the summon.</summary>
    public const int SummonVariant = 2;

    /// <summary>The attack variant of the block rise (the bone eruption, the rise clip; its release sends the lines out).</summary>
    public const int EruptionVariant = 3;

    /// <summary>The attack variant of the bone rain (the invoke clip; its summon event marks the spots).</summary>
    public const int RainVariant = 4;

    /// <summary>The grave charge's attack variant (the <see cref="ChargeClip"/>, its rush begun at the release event).</summary>
    public const int ChargeVariant = 5;

    /// <summary>The bone cage's attack variant (the invoke clip, the cage marked at its event).</summary>
    public const int CageVariant = 6;

    /// <summary>The whirlwind's attack variant (the <see cref="WhirlClip"/>, the sweep landing at its impact).</summary>
    public const int WhirlVariant = 7;

    /// <summary>The second form's roar (the invoke clip, the push at its event).</summary>
    public const int RoarVariant = 8;

    /// <summary>The grave charge's wind-up clip: the body dropped low, the club drawn back, a <see cref="ReleaseEvent"/>
    /// where the rush begins.</summary>
    public const string ChargeClip = "charge";

    /// <summary>The whirlwind's clip: a crouch, then the club swept all round, an <see cref="ImpactEvent"/> at the sweep.</summary>
    public const string WhirlClip = "whirl";

    private readonly List<BoneEruption> _eruptions = [];
    private readonly List<BoneRain> _rains = [];
    private readonly List<BoneCage> _cages = [];
    // Where the attack winding up will land (the looks' trembling ground and chips), and the lines a rise will run
    private readonly List<Vector3> _telegraph = [];
    private Vector3[]? _riseLines;
    private bool _telegraphStarted;

    private IMobTarget? _volleyTarget;
    private int _boneIndex;
    private float _stagger;
    private float _chargeLeft;
    private Vector3 _chargeDir;
    private bool _roarPending;
    private float _unengaged;
    private readonly BoneBurst _burst = new();
    // Where the last slam's club landed, until the ground heave takes it (cosmetic; null when none is pending)
    private Vector3? _slamLanded;

    /// <param name="type">The king's kind, with its model and clips.</param>
    /// <param name="position">The body center it spawns at.</param>
    /// <param name="home">The tower it belongs to and the feet it is leashed to.</param>
    /// <param name="spawnIn">Plays the spawn clip (the rise) and the pop-in; false starts settled.</param>
    /// <param name="roll">The brain's roll source (0..1); null rolls at random.</param>
    public SkeletonKing(EntityType type, Vector3 position, SkeletonKingHome home, bool spawnIn = true,
        Func<float>? roll = null)
        : base(type, position, MobConfig.SkeletonKingWalkSpeed, spawnIn)
    {
        Home = home;
        Brain = new SkeletonKingBrain(roll ?? Random.Shared.NextSingle);
    }

    /// <summary>The tower the king belongs to and the feet it is leashed to, fixed for life.</summary>
    public SkeletonKingHome Home { get; }

    /// <summary>The king's decisions: phase, cooldowns, attack choice.</summary>
    public SkeletonKingBrain Brain { get; }

    /// <summary>The fight's phase, 1..3 (a mirror holds the server's).</summary>
    public int Phase => Brain.Phase;

    /// <summary>Whether its summoned skeletons ward it (phase 2 on, while one lives; set by the manager): it takes
    /// <see cref="MobConfig.SkeletonKingWardDamageShare"/> of a blow.</summary>
    public bool Warded { get; internal set; }

    /// <summary>The bone eruptions running.</summary>
    public IReadOnlyList<BoneEruption> Eruptions => _eruptions;

    /// <summary>The bone rains marked or falling.</summary>
    public IReadOnlyList<BoneRain> Rains => _rains;

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from) =>
        Warded ? (int)MathF.Ceiling(amount * MobConfig.SkeletonKingWardDamageShare) : amount;

    /// <inheritdoc />
    public override bool IsBoss => true;

    /// <inheritdoc />
    public override bool IsUndead => true;

    /// <inheritdoc />
    public override bool ShedsBones => true;

    /// <inheritdoc />
    public override bool ShowsHealthbar => false;

    /// <inheritdoc />
    public override float BossBarRange => MobConfig.SkeletonKingBossBarRangeBlocks;

    /// <inheritdoc />
    protected override float BaseBodyHeight => MobConfig.SkeletonKingHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => MobConfig.SkeletonKingHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => MobConfig.SkeletonKingWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => MobConfig.SkeletonKingJumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor =>
        IsCharging ? MobConfig.SkeletonKingChargeSpeedFactor : Brain.SpeedFactor;

    /// <inheritdoc />
    /// <remarks>A charge runs straight along the line it started on; it never turns to follow.</remarks>
    protected override bool FacesTarget => !IsCharging;

    /// <inheritdoc />
    /// <remarks>The rush is decided while the charge clip still plays.</remarks>
    protected override bool ActsThroughAction => IsCharging;

    /// <summary>Whether a grave charge is rushing.</summary>
    public bool IsCharging => _chargeLeft > 0f;

    /// <summary>Which charge this is (it counts up at each rush), so the manager hits a target once per charge.</summary>
    public int ChargeNumber { get; private set; }

    /// <summary>Whether a blocked bludgeon or charge left the king staggering: it stands open, attacking nothing.</summary>
    public bool IsStaggered => _stagger > 0f;

    /// <summary>The bone cages marked and not yet burst.</summary>
    public IReadOnlyList<BoneCage> Cages => _cages;

    /// <summary>A cage that burst this step (its spots bill like eruption bursts), or null.</summary>
    public BoneCage? BurstCage { get; private set; }

    /// <summary>Whether the last impact event was the whirlwind's sweep (else it was the bludgeon's smash).</summary>
    public bool ImpactIsWhirl => CurrentVariant == WhirlVariant;

    /// <inheritdoc />
    public override string AttackClip => SlamClip;

    /// <inheritdoc />
    protected override int AttackVariants => 9;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        VolleyVariant => VolleyClip,
        EruptionVariant => RiseClip,
        SummonVariant => SummonClip,
        RainVariant or CageVariant or RoarVariant => InvokeClip,
        ChargeVariant => ChargeClip,
        WhirlVariant => WhirlClip,
        _ => SlamClip,
    };

    /// <summary>Where the bones leave the hand: a little in front of the body at shoulder height.</summary>
    public Vector3 VolleyOrigin => Position + Forward * 0.6f + new Vector3(0f, BodyHeight * 0.2f, 0f);

    /// <summary>Where the club strikes the ground: in front of the feet by <see cref="MobConfig.SkeletonKingSlamReachBlocks"/>.</summary>
    public Vector3 SlamPoint => Feet + Forward * MobConfig.SkeletonKingSlamReachBlocks;

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and every attack clip
    /// carrying its event (<see cref="EventOf"/>).</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "SkeletonKing";
        EntityContract.RequireHumanoid(type, kind, SlamClip, ImpactEvent);
        foreach (var clip in (ReadOnlySpan<string>)[VolleyClip, SummonClip, InvokeClip, RiseClip, ChargeClip, WhirlClip])
            EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, clip), EventOf(clip));
    }

    /// <summary>The timeline event that lands each attack clip's blow: the slam's and the whirlwind's impact, the
    /// summon's and the invoke's summon, and the release of the rest.</summary>
    public static string EventOf(string clip) => clip switch
    {
        SlamClip or WhirlClip => ImpactEvent,
        SummonClip or InvokeClip => SummonEvent,
        _ => ReleaseEvent,
    };

    /// <summary>Where summon spot <paramref name="index"/> of <paramref name="spots"/> lies round a king with its feet at
    /// <paramref name="feet"/> facing <paramref name="facing"/> (radians): on a <see cref="MobConfig.SkeletonKingSummonRadius"/>
    /// ring, the first straight ahead. The manager raises its skeletons there and the wind-up marks them.</summary>
    public static Vector3 SummonSpot(Vector3 feet, float facing, int index, int spots)
    {
        var (sin, cos) = MathF.SinCos(facing + MathF.Tau * index / spots);
        return new Vector3(feet.X + cos * MobConfig.SkeletonKingSummonRadius, feet.Y,
            feet.Z + sin * MobConfig.SkeletonKingSummonRadius);
    }

    /// <summary>Where the attack winding up will land: the slam's cone and ring, the whirlwind's rings, the charge's line,
    /// the rise's lines or the summon's spots, marked the moment it starts (here and on a client's mirror) and held for
    /// <see cref="TelegraphLeft"/>; empty when nothing winds up. Cosmetic: the looks tremble that ground, and a summon's
    /// spots are its ground marks (KingGroundMarks).</summary>
    public IReadOnlyList<Vector3> Telegraph => _telegraph;

    /// <summary>Seconds until the winding-up attack lands (its clip's event, which also ends the marks), 0 when none
    /// winds up.</summary>
    public float TelegraphLeft { get; private set; }

    /// <summary>The attack winding up, as it was aimed when it started (its ground marks, <see cref="KingGroundMarks"/>),
    /// or null when nothing winds up; cleared with the <see cref="Telegraph"/>.</summary>
    public KingWindup? Windup { get; private set; }

    /// <inheritdoc />
    /// <remarks>Every attack's wind-up plays <see cref="MobConfig.SkeletonKingWindupFactor"/> times as long as its clip
    /// was authored, so a player has time to read its ground marks and get out.</remarks>
    protected override float WindupFactorOf(int variant) => MobConfig.SkeletonKingWindupFactor;

    /// <summary>True once per telegraph, after its attack started: the looks start its trembling then.</summary>
    public bool TryTakeTelegraphStarted()
    {
        if (!_telegraphStarted) return false;
        _telegraphStarted = false;
        return true;
    }

    /// <summary>Whether a king centered at <paramref name="center"/> starts a slam at a player whose eye is at
    /// <paramref name="eye"/>.</summary>
    public static bool InSlamReach(Vector3 center, Vector3 eye) =>
        MobTargets.InMeleeReach(center, eye, MobConfig.SkeletonKingSlamTriggerReach);

    /// <summary>Whether a target's <paramref name="eye"/> stands in the bludgeon's cone: within
    /// <see cref="MobConfig.SkeletonKingBludgeonReach"/> of the king's <paramref name="center"/>, inside
    /// <see cref="MobConfig.SkeletonKingBludgeonHalfAngleDegrees"/> of its <paramref name="forward"/>, its feet within
    /// <see cref="MobConfig.SkeletonKingSlamHeight"/> of the king's <paramref name="feet"/>. Behind or beside the king is
    /// safe.</summary>
    public static bool InBludgeon(Vector3 center, Vector3 feet, Vector3 forward, Vector3 eye)
    {
        var targetFeet = eye.Y - Player.Camera.EyeHeight;
        if (MathF.Abs(targetFeet - feet.Y) > MobConfig.SkeletonKingSlamHeight) return false;
        var to = new Vector3(eye.X - center.X, 0f, eye.Z - center.Z);
        if (to.Length() > MobConfig.SkeletonKingBludgeonReach) return false;
        return Guarding.MobGuard.FromFront(center, forward, eye, MobConfig.SkeletonKingBludgeonHalfAngleDegrees);
    }

    /// <summary>Whether a target's <paramref name="eye"/> is caught by the shockwave ring round the king's
    /// <paramref name="feet"/> at an impact (the bludgeon's past its cone, or the whirlwind's) of
    /// <paramref name="radius"/>.</summary>
    public static bool InRing(Vector3 feet, Vector3 eye, float radius) =>
        MobTargets.InShockwave(feet, eye, radius, MobConfig.SkeletonKingSlamHeight);

    /// <summary>Where a volley bone flies at a target whose chest is at <paramref name="chest"/> moving at
    /// <paramref name="velocity"/>: ahead of it along its ground velocity by the time a bone at
    /// <see cref="MobConfig.SkeletonKingVolleySpeed"/> takes to cover the distance from <paramref name="origin"/>.</summary>
    public static Vector3 LeadPoint(Vector3 origin, Vector3 chest, Vector3 velocity)
    {
        var flight = Vector3.Distance(origin, chest) / MobConfig.SkeletonKingVolleySpeed;
        return chest + new Vector3(velocity.X, 0f, velocity.Z) * flight;
    }

    /// <summary>The unit horizontal direction home for a king at <paramref name="position"/> that has walked past
    /// its leash radius; zero inside it.</summary>
    public static Vector3 HomeMove(Vector3 position, SkeletonKingHome home)
    {
        var to = new Vector3(home.Feet.X - position.X, 0f, home.Feet.Z - position.Z);
        var dist = to.Length();
        return dist > home.LeashRadius && dist > 1e-3f ? to / dist : Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        Brain.Tick(scaledDelta);
        _burst.Tick(scaledDelta);
        _stagger = MathF.Max(0f, _stagger - scaledDelta);
        _chargeLeft = MathF.Max(0f, _chargeLeft - scaledDelta);
        TickHazards(scaledDelta);
        _unengaged += scaledDelta;
        if (_unengaged < MobConfig.SkeletonKingResetSeconds || Health >= MaxHealth) return;

        // Left alone long enough: the king heals and the fight starts over
        Health = MaxHealth;
        Brain.Reset();
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        _unengaged = 0f;
        Brain.Observe(Health / (float)MaxHealth);

        var home = HomeMove(Position, Home);
        if (IsCharging)
        {
            // The rush runs on along its line until it times out or reaches the leash
            if (home == Vector3.Zero) return _chargeDir;
            _chargeLeft = 0f;
        }
        if (home != Vector3.Zero) return home;
        if (IsStaggered) return Vector3.Zero;

        var inReach = InSlamReach(Position, target.Eye);
        switch (Brain.Choose(dist, inReach, SeesTarget(EyePoint, target, chunks), IsGrounded))
        {
            case SkeletonKingAttack.Slam:
                StartAttack(SlamVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Volley:
                // The bones are aimed as each leaves the hand, led at where the target is going (TryTakeBurstBone)
                _volleyTarget = target;
                StartAttack(VolleyVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Summon:
                StartAttack(SummonVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Eruption:
                // Squared up to the target the moment it starts, so the line runs at it
                Facing = YawOf(target.Eye - Position);
                StartAttack(EruptionVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Rain:
                StartAttack(RainVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Charge:
                Facing = YawOf(target.Eye - Position);
                StartAttack(ChargeVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Cage:
                Facing = YawOf(target.Eye - Position);
                StartAttack(CageVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Whirl:
                StartAttack(WhirlVariant);
                return Vector3.Zero;
            case SkeletonKingAttack.Roar:
                StartAttack(RoarVariant);
                return Vector3.Zero;
            default:
                // Already in reach with nothing ready: hold ground instead of walking into the target
                return inReach ? Vector3.Zero : toward;
        }
    }

    /// <summary>A shield blocked the bludgeon or the charge: the rush stops and the king staggers, open and attacking
    /// nothing, for <see cref="MobConfig.SkeletonKingBlockedStaggerSeconds"/> (the reward for the block).</summary>
    public void Stagger()
    {
        _chargeLeft = 0f;
        _stagger = MobConfig.SkeletonKingBlockedStaggerSeconds;
        EndTelegraph();
        Animation.CutAction();
        Animation.PlayOverlay(HurtClip);
    }

    /// <summary>True once per bludgeon or whirlwind, at its clip's impact event; the manager finds the targets it
    /// reaches (<see cref="InBludgeon"/>, <see cref="InRing"/>, <see cref="ImpactIsWhirl"/>). A bludgeon's landing is
    /// also kept for the ground heave (<see cref="TryTakeSlamLanded"/>).</summary>
    public bool TryTakeSlamImpact()
    {
        if (!Animation.ConsumeEvent(ImpactEvent)) return false;
        if (!ImpactIsWhirl) _slamLanded = SlamPoint;
        EndTelegraph();
        return true;
    }

    /// <summary>True once per bludgeon whose club has landed, with where it struck (<see cref="SlamPoint"/>): the
    /// cosmetic ground heave's cue, on the authoritative world (the manager took the impact) and on a client's mirror
    /// (its own clip reached the impact, <see cref="AnimateMirror"/>).</summary>
    public bool TryTakeSlamLanded(out Vector3 at)
    {
        at = _slamLanded ?? default;
        if (_slamLanded == null) return false;
        _slamLanded = null;
        return true;
    }

    /// <summary>
    /// True once for each bone of a volley's burst whose moment has come: the volley clip's release event starts a
    /// <see cref="BoneBurst"/> of <see cref="MobConfig.SkeletonKingBurstBones"/> (more when enraged) over
    /// <see cref="MobConfig.SkeletonKingBurstSeconds"/>, and every bone leaves the hand as it stands then, toward where
    /// the target will be (<see cref="LeadPoint"/>). The first <see cref="MobConfig.SkeletonKingVolleyAimedBones"/> fly
    /// true (<paramref name="aimed"/>); the rest spread. A dying king's burst stops.
    /// </summary>
    public bool TryTakeBurstBone(out Vector3 origin, out Vector3 aim, out bool aimed)
    {
        var released = Animation.ConsumeEvent(ReleaseEvent);
        if (released) EndTelegraph();
        if (released && !StartHazard())
        {
            _burst.Start(MobConfig.SkeletonKingBurstBones + (Brain.IsEnraged ? MobConfig.SkeletonKingBurstEnrageExtraBones : 0),
                MobConfig.SkeletonKingBurstSeconds);
            _boneIndex = 0;
        }
        origin = VolleyOrigin;
        aim = _volleyTarget is { } target ? LeadPoint(origin, ChestOf(target.Eye), target.Velocity) : origin + Forward * 8f;
        aimed = _boneIndex < MobConfig.SkeletonKingVolleyAimedBones;
        if (IsDying || IsDead)
        {
            _burst.Stop();
            return false;
        }
        if (!_burst.TryTake()) return false;
        _boneIndex++;
        return true;
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        // A mirror never lands the bludgeon (the server bills it), but its club still strikes the ground: the heave plays
        if (Animation.ConsumeEvent(ImpactEvent))
        {
            if (!ImpactIsWhirl) _slamLanded = SlamPoint;
            EndTelegraph();
        }
        // Its eruptions, rains and cages run from its own clip events, for their looks only
        if (Animation.ConsumeEvent(ReleaseEvent) | Animation.ConsumeEvent(SummonEvent))
        {
            EndTelegraph();
            StartHazard();
        }
        _roarPending = false;
        TickHazards(deltaTime);
    }

    /// <summary>True once per summon, at the summon clip's summon event; the manager raises the skeletons. The rain's,
    /// the cage's and the roar's summon event starts their own hazard instead.</summary>
    public bool TryTakeSummon()
    {
        if (!Animation.ConsumeEvent(SummonEvent)) return false;
        EndTelegraph();
        return !StartHazard();
    }

    /// <summary>True once per roar, at its event: the manager pushes every target near the king away.</summary>
    public bool TryTakeRoar()
    {
        if (!_roarPending) return false;
        _roarPending = false;
        return true;
    }

    // At a release or summon event: an eruption, rain, cage, charge or roar starts its hazard (and the event is spent
    // on it); false for the volley and the summon, whose events the manager lands as before
    private bool StartHazard()
    {
        var line = GroundForward;
        switch (CurrentVariant)
        {
            case EruptionVariant:
                // The lines the wind-up marked (a mirror that missed the start runs one straight)
                _eruptions.Add(new BoneEruption(Feet, _riseLines ?? [line]));
                _riseLines = null;
                return true;
            case RainVariant:
                _rains.Add(new BoneRain(Home.Feet, AttackCount));
                return true;
            case CageVariant:
                var cage = new BoneCage(Feet + line * MobConfig.SkeletonKingCageDistance, AttackCount);
                _cages.Add(cage);
                return true;
            case ChargeVariant:
                _chargeDir = line;
                _chargeLeft = MobConfig.SkeletonKingChargeSeconds;
                ChargeNumber++;
                return true;
            case RoarVariant:
                _roarPending = true;
                return true;
            default:
                return false;
        }
    }

    // The way the body faces on the ground plane, a unit vector
    private Vector3 GroundForward
    {
        get
        {
            var flat = new Vector3(Forward.X, 0f, Forward.Z);
            return flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitX;
        }
    }

    /// <inheritdoc />
    /// <remarks>Every held wind-up marks its <see cref="Telegraph"/> (the ground that trembles) and its
    /// <see cref="Windup"/> (its ground marks) until its blow lands, so the wind-up shows where the blow will land (here
    /// and on a client's mirror alike). A rise picks its lines now, one per phase, so the marks are the lines it will
    /// run.</remarks>
    protected override void OnAttackStarted(int variant)
    {
        var line = GroundForward;
        var feet = Feet;
        EndTelegraph();
        switch (variant)
        {
            case SlamVariant:
                for (var r = 1.5f; r <= MobConfig.SkeletonKingBludgeonReach; r += 1.2f)
                for (var a = -MobConfig.SkeletonKingBludgeonHalfAngleDegrees;
                     a <= MobConfig.SkeletonKingBludgeonHalfAngleDegrees + 0.1f; a += 25f)
                    _telegraph.Add(feet + line.TurnAboutY(MathUtils.ToRadians(a)) * r);
                MarkRing(feet, line, MobConfig.SkeletonKingBludgeonRingRadius, 20);
                break;
            case ChargeVariant:
                for (var d = 1.5f; d <= 9f; d += 1.2f)
                    _telegraph.Add(feet + line * d);
                break;
            case WhirlVariant:
                for (var i = 0; i < 12; i++)
                    _telegraph.Add(feet + line.TurnAboutY(MathF.Tau * i / 12f) * (MobConfig.SkeletonKingWhirlRadius * 0.8f));
                MarkRing(feet, line, MobConfig.SkeletonKingWhirlRadius * 0.55f, 10);
                MarkRing(feet, line, MobConfig.SkeletonKingWhirlRadius, 18);
                break;
            case EruptionVariant:
                _riseLines = BoneEruption.LineDirections(line, Phase, AttackCount);
                var rise = new BoneEruption(feet, _riseLines);
                for (var l = 0; l < _riseLines.Length; l++)
                for (var i = 0; i < BoneEruption.PointCount; i++)
                    _telegraph.Add(rise.PointAt(l, i));
                break;
            case SummonVariant:
                var spots = MobConfig.SkeletonKingSummonCount * 2;
                for (var s = 0; s < spots; s++)
                    _telegraph.Add(SummonSpot(feet, Facing, s, spots));
                break;
        }
        if (_telegraph.Count == 0) return;
        var clip = AttackClipOf(variant);
        TelegraphLeft = EventTime(clip, EventOf(clip)) * WindupFactorOf(variant);
        _telegraphStarted = TelegraphLeft > 0f;
        if (!_telegraphStarted)
        {
            EndTelegraph();
            return;
        }
        Windup = new KingWindup(variant, feet, line, TelegraphLeft, variant == EruptionVariant ? _riseLines : null);
    }

    // Marks count points evenly round a ring of the radius about the feet
    private void MarkRing(Vector3 feet, Vector3 line, float radius, int count)
    {
        for (var i = 0; i < count; i++)
            _telegraph.Add(feet + line.TurnAboutY(MathF.Tau * (i + 0.5f) / count) * radius);
    }

    // Seconds from the start of the clip to its event, 0 when either is missing
    private float EventTime(string clipName, string eventName)
    {
        foreach (var clip in Type.Model.Animations)
        {
            if (!string.Equals(clip.Name, clipName, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var e in clip.Events)
                if (string.Equals(e.Name, eventName, StringComparison.OrdinalIgnoreCase))
                    return e.Time;
        }
        return 0f;
    }

    private void EndTelegraph()
    {
        _telegraph.Clear();
        TelegraphLeft = 0f;
        _telegraphStarted = false;
        Windup = null;
    }

    // The eruptions' cracks this step: they gate the bursts (BoneEruption.Tick) and are read by nothing else
    private readonly List<Vector3> _scratchCracks = [];
    private readonly List<Vector3> _scratchBursts = [];

    /// <summary>The points of every eruption that burst this step (and the bursts of a cage that went off), for the
    /// manager (the damage) and the looks; filled by the king's own tick. An eruption's cracks running ahead of its
    /// bursts are drawn as its ground marks instead (KingGroundMarks).</summary>
    public IReadOnlyList<Vector3> NewBursts => _scratchBursts;

    /// <summary>The rain whose bones fell this step, or null.</summary>
    public BoneRain? FallenRain { get; private set; }

    /// <summary>How many of <see cref="NewBursts"/> are the eruptions' (they come first; a cage's bursts follow and bill
    /// on their own, <see cref="BurstCage"/>).</summary>
    public int EruptionBurstCount { get; private set; }

    private void TickHazards(float dt)
    {
        if (TelegraphLeft > 0f)
        {
            TelegraphLeft -= dt;
            if (TelegraphLeft <= 0f || IsDying || IsDead) EndTelegraph();
        }
        _scratchCracks.Clear();
        _scratchBursts.Clear();
        FallenRain = null;
        BurstCage = null;
        foreach (var eruption in _eruptions)
            eruption.Tick(dt, _scratchCracks, _scratchBursts);
        EruptionBurstCount = _scratchBursts.Count;
        _eruptions.RemoveAll(static e => e.Done);
        foreach (var rain in _rains)
            if (rain.Tick(dt))
                FallenRain = rain;
        _rains.RemoveAll(static r => r.Done);
        foreach (var cage in _cages)
        {
            if (!cage.Tick(dt)) continue;
            BurstCage = cage;
            _scratchBursts.AddRange(cage.Points);
        }
        _cages.RemoveAll(static c => c.Done);
    }

    /// <summary>
    /// Puts a king that fell more than <see cref="MobConfig.SkeletonKingLeashDropBlocks"/> below its home's feet, or
    /// was knocked more than <see cref="MobConfig.SkeletonKingLeashMarginBlocks"/> past its leash, back on its home
    /// with no velocity. True when it did.
    /// </summary>
    internal bool EnforceLeash()
    {
        var dx = Position.X - Home.Feet.X;
        var dz = Position.Z - Home.Feet.Z;
        var limit = Home.LeashRadius + MobConfig.SkeletonKingLeashMarginBlocks;
        var fell = Feet.Y < Home.Feet.Y - MobConfig.SkeletonKingLeashDropBlocks;
        if (!fell && dx * dx + dz * dz <= limit * limit) return false;

        Position = Home.Feet + new Vector3(0f, BodyHeight * 0.5f, 0f);
        SetVelocity(Vector3.Zero);
        return true;
    }

    /// <summary>A client's mirror takes the phase the server reported.</summary>
    public void MirrorPhase(int phase) => Brain.SetPhase(phase);

    /// <summary>The bit of the king's network item field above its phase byte that carries <see cref="Warded"/>.</summary>
    public const ushort NetWardBit = 0x100;

    /// <summary>The king's network item field: its phase in the low byte and <see cref="NetWardBit"/> while warded.</summary>
    public ushort PackNet() => (ushort)((byte)Phase | (Warded ? NetWardBit : 0));

    /// <summary>A client's mirror takes the phase and ward the server packed (<see cref="PackNet"/>); the phase is
    /// clamped to the fight's three.</summary>
    public void MirrorNet(ushort packed)
    {
        MirrorPhase(Math.Clamp(packed & 0xFF, 1, 3));
        Warded = (packed & NetWardBit) != 0;
    }
}
