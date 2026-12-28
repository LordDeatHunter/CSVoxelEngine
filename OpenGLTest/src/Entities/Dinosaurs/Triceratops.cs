using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// The triceratops: a grazer six blocks long that minds nobody until it is hurt or crowded
/// (<see cref="TriceratopsConfig.CrowdSeconds"/>). Then it paws the ground (<see cref="WindupClip"/>) and from the clip's
/// <see cref="ReleaseEvent"/> charges in a straight line it cannot turn out of, its head the blow
/// (<see cref="IsRamming"/>); up close it gores. Rock or a thick trunk in its way ends the charge in a daze
/// (<see cref="DazeClip"/>, <see cref="CrashesAt"/>), and two or three of those wear it out (<see cref="IsWornOut"/>): only
/// then does it take food from a hand, which tames it. Tamed it is never provoked; ridden, its front rider's attack has it
/// ram (<see cref="TryRam"/>). That it is worn out rides its <see cref="Posture"/> to a client; the rest is counted clips and
/// velocity. Main thread only.
/// </summary>
public sealed class Triceratops(EntityType type, Vector3 position, bool spawnIn = true)
    : Animal(type, position, TriceratopsConfig.WalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/triceratops.json</c>).</summary>
    public const string EntityName = "triceratops";

    public const string GoreClip = "gore";
    public const string WindupClip = "windup";
    public const string DazeClip = "daze";
    public const string RamClip = "ram";
    public const string GrazeClip = "graze";
    public const string ChargeClip = "run";

    /// <summary>Timeline event on the gore clip at which the horns strike.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the windup clip at which the charge starts.</summary>
    public const string ReleaseEvent = "release";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int GoreAction = 0;
    private const int WindupAction = 1;
    private const int DazeAction = 2;
    private const int RamAction = 3;
    private const int GrazeAction = 4;

    private const byte WornOutBit = 1;

    // The horned head, the shoulders, the rump, the tail
    private static readonly BodyPart[] Boxes =
    [
        new(2.1f, 0f, 1.75f, 0.8f, 0.95f), new(0.7f, 0f, 1.5f, 0.9f, 0.95f), new(-0.8f, 0f, 1.5f, 0.9f, 0.95f),
        new(-2.2f, 0f, 1.2f, 0.45f, 0.45f),
    ];

    private readonly HashSet<object> _rammed = [];
    private float _anger;
    private float _crowdedFor;
    private Vector3? _wrongedFrom;
    private IMobTarget? _offender;
    private float _goreCooldown;
    private float _chargeCooldown;
    private float _grazeIn = Roll(TriceratopsConfig.GrazeMinSeconds, TriceratopsConfig.GrazeMaxSeconds);

    private bool _charging;
    private Vector3 _chargeDirection;
    private float _chargeLeft;
    private float _chargeAge;

    private int _crashes;
    private int _crashesToWear = Random.Shared.Next(TriceratopsConfig.WearMin, TriceratopsConfig.WearMax + 1);
    private float _crashMemory;
    private float _wornOut;
    private bool _wornOutMirrored;

    private float _ramLeft;
    private float _ramIn;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Triceratops;

    /// <inheritdoc />
    protected override float BaseBodyHeight => TriceratopsConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => TriceratopsConfig.HalfExtent;

    /// <inheritdoc />
    protected override ReadOnlySpan<BodyPart> BodyBoxes => Boxes;

    /// <inheritdoc />
    public override float ShoveSpeed => TriceratopsConfig.ShoveSpeed;

    /// <inheritdoc />
    public override string FootfallSfx => SfxLibrary.TriceratopsStepGroup;

    /// <inheritdoc />
    protected override float WalkSpeed => TriceratopsConfig.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => TriceratopsConfig.JumpSpeed;

    /// <inheritdoc />
    protected override string RunClip => ChargeClip;

    /// <inheritdoc />
    protected override float RunSpeed => TriceratopsConfig.ChargeSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => _charging || IsHurryingHome ? RunSpeed / WalkSpeed : IsProvoked ? 2f : 1f;

    /// <summary>Whether it is angry with somebody.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <summary>Whether it is running its charge right now.</summary>
    public bool IsCharging => _charging;

    /// <summary>Whether it stands dazed.</summary>
    public bool IsDazed => Animation.IsPlaying(DazeClip);

    /// <inheritdoc />
    public override bool IsWornOut => (_wornOut > 0f || _wornOutMirrored) && !IsTamed;

    /// <inheritdoc />
    public override bool ShowsHealthbar => IsProvoked || base.ShowsHealthbar;

    // The charge is one straight line: nothing turns it
    /// <inheritdoc />
    protected override bool FacesTarget => !_charging && !IsDazed;

    /// <inheritdoc />
    protected override bool IsCommitted => _charging;

    /// <inheritdoc />
    protected override bool Wanders => !IsDazed && !IsWornOut;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsProvoked && !IsWornOut;

    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsPlaying(GrazeClip);

    /// <inheritdoc />
    protected override bool ActsThroughAction => IdleActionPlaying;

    /// <inheritdoc />
    public override string AttackClip => GoreClip;

    /// <inheritdoc />
    protected override int AttackVariants => 5;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        WindupAction => WindupClip,
        DazeAction => DazeClip,
        RamAction => RamClip,
        GrazeAction => GrazeClip,
        _ => GoreClip,
    };

    /// <inheritdoc />
    public override float DeathSeconds => TriceratopsConfig.DeathSeconds;

    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? ShrinkAway(feet) : base.ShapeEffect(feet);

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group names with its
    /// saddles and chests, every clip it plays, the impact event on its gore and the release on its windup.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireHumanoid(type, "Triceratops", GoreClip, ImpactEvent);
        EntityContract.RequireParts(type, "Triceratops", [SaddlePart, SaddlePartOf(1), ChestsPart]);
        foreach (var clip in (string[])[ChargeClip, DazeClip, RamClip, GrazeClip, SleepClip])
            EntityContract.RequireClip(type, "Triceratops", clip);
        EntityContract.RequireEvent(type, "Triceratops", EntityContract.RequireClip(type, "Triceratops", WindupClip), ReleaseEvent);
    }

    // --- Its temper ---

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (IsWornOut) return false;
        if (IsProvoked)
        {
            FindOffender(targets);
            return true;
        }
        return CrowdedBy(targets) != null;
    }

    /// <inheritdoc />
    protected override float NoticeRadiusBlocks => TriceratopsConfig.AngerRangeBlocks;

    /// <inheritdoc />
    public override IMobTarget? Quarry => IsProvoked ? _offender : null;

    // Somebody too close for its liking; a sneaking one may come nearer
    private static bool Crowds(IMobTarget target, Vector3 center)
    {
        if (target.IsImmune || target.IsDead) return false;
        var range = TriceratopsConfig.CrowdRangeBlocks * (target.IsSneaking ? 0.5f : 1f);
        return Vector3.DistanceSquared(target.Eye, center) <= range * range;
    }

    private IMobTarget? CrowdedBy(IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
            if (Crowds(targets[i], Position)) return targets[i];
        return null;
    }

    // Whoever stands nearest to where the wrong came from did it
    private void FindOffender(IReadOnlyList<IMobTarget> targets)
    {
        if (_wrongedFrom is not { } from) return;
        _wrongedFrom = null;
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var distance = Vector3.DistanceSquared(targets[i].Eye, from);
            if (distance >= nearest) continue;
            nearest = distance;
            _offender = targets[i];
        }
    }

    /// <inheritdoc />
    protected override void OnWronged(Vector3 from) => _wrongedFrom = from;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        // Dazed it does not know who hit it, and a tamed one never turns on its people
        if (amount > 0 && !IsTamed && !IsDazed) Provoke();
    }

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from)
    {
        var scaled = base.ScaleDamage(amount, from);
        return IsDazed ? (int)MathF.Round(scaled * TriceratopsConfig.DazedDamageFactor) : scaled;
    }

    private void Provoke()
    {
        if (!IsProvoked)
        {
            _chargeCooldown = 0f;
            if (IdleActionPlaying) Animation.CutAction();
            Voice(SfxLibrary.TriceratopsRoarGroup);
        }
        _anger = TriceratopsConfig.AngerSeconds;
    }

    /// <inheritdoc />
    protected override void OnTamed()
    {
        _anger = _wornOut = _crowdedFor = 0f;
        _crashes = 0;
        _charging = false;
        _offender = null;
        Animation.CutAction();
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _goreCooldown = MathF.Max(0f, _goreCooldown - scaledDelta);
        _chargeCooldown = MathF.Max(0f, _chargeCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
        _crashMemory = MathF.Max(0f, _crashMemory - scaledDelta);
        if (_crashMemory <= 0f) _crashes = 0;
        TickRam(scaledDelta);
    }

    // The windup ends in the charge whether or not its target is still there to see
    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (IsDying) return;
        _crowdedFor = target != null && !IsProvoked && Crowds(target, Position) ? _crowdedFor + deltaTime : 0f;
        if (_crowdedFor >= TriceratopsConfig.CrowdSeconds)
        {
            _offender = target;
            Provoke();
        }
        TickWornOut(deltaTime);
        if (!Animation.ConsumeEvent(ReleaseEvent) || IsTamed) return;
        _charging = true;
        _chargeDirection = FacingDirection;
        _chargeLeft = TriceratopsConfig.ChargeSeconds;
        _chargeAge = 0f;
        _rammed.Clear();
        Voice(SfxLibrary.TriceratopsRoarGroup);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_charging) return _chargeDirection;
        // Crowded but still patient, it only looks at them
        if (!IsProvoked) return Vector3.Zero;
        if (IdleActionPlaying) Animation.CutAction();

        var sees = SeesTarget(EyePoint, target, chunks);
        if (sees) _anger = TriceratopsConfig.AngerSeconds;
        if (StrikeReaches(target.Eye) && _goreCooldown <= 0f)
        {
            StartAttack(GoreAction);
            _goreCooldown = TriceratopsConfig.GoreCooldownSeconds;
            Voice(SfxLibrary.BoarGoreGroup);
            return Vector3.Zero;
        }

        if (dist < TriceratopsConfig.ChargeMinRangeBlocks) return Vector3.Zero;
        if (_chargeCooldown > 0f || !sees || !IsGrounded || dist > TriceratopsConfig.ChargeMaxRangeBlocks) return toward;

        StartAttack(WindupAction);
        _chargeCooldown = TriceratopsConfig.ChargeCooldownMaxSeconds;
        Voice(SfxLibrary.BoarPawGroup);
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        if (IsProvoked || IsWornOut || Bond is { Following: true }) return;
        _grazeIn -= deltaTime;
        if (_grazeIn > 0f || !IsGrounded || Animation.IsActionPlaying) return;
        _grazeIn = Roll(TriceratopsConfig.GrazeMinSeconds, TriceratopsConfig.GrazeMaxSeconds);
        StartAttack(GrazeAction);
    }

    // --- The charge and the crash ---

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (!_charging || IsDying)
        {
            _charging = false;
            // Dazed or worn out it stands where it is
            base.Locomote(IsDazed || IsWornOut ? Vector3.Zero : move, target, wander, deltaTime, chunks);
            return;
        }

        _chargeAge += deltaTime;
        _chargeLeft -= deltaTime;
        FaceYaw(YawOf(_chargeDirection), deltaTime);
        if (CrashesAt(chunks, Feet, _chargeDirection))
        {
            EndCharge();
            SetVelocity(-_chargeDirection * 2f);
            Crash();
            return;
        }

        base.Locomote(_chargeDirection, null, null, deltaTime, chunks);
        var velocity = Velocity;
        var speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        var stalled = _chargeAge > TriceratopsConfig.ChargeStallGraceSeconds
                      && speed < TriceratopsConfig.ChargeSpeed * TriceratopsConfig.ChargeStallFraction;
        if (_chargeLeft <= 0f || stalled) EndCharge();
    }

    private void EndCharge()
    {
        _charging = false;
        _chargeCooldown = Roll(TriceratopsConfig.ChargeCooldownMinSeconds, TriceratopsConfig.ChargeCooldownMaxSeconds);
    }

    private void Crash()
    {
        _crashes++;
        _crashMemory = TriceratopsConfig.WearMemorySeconds;
        if (_crashes >= _crashesToWear)
        {
            _wornOut = TriceratopsConfig.WornOutSeconds;
            _anger = 0f;
            _offender = null;
        }
        StartAttack(DazeAction);
        Voice(SfxLibrary.BoarCrashGroup);
    }

    // Worn out it goes on reeling until it is fed or has its breath back; then one more crash does it again
    private void TickWornOut(float deltaTime)
    {
        if (_wornOut <= 0f) return;
        _wornOut -= deltaTime;
        if (_wornOut <= 0f)
        {
            _crashes = Math.Max(0, _crashesToWear - 1);
            Animation.CutAction();
        }
        else if (!Animation.IsActionPlaying) StartAttack(DazeAction);
    }

    /// <summary>Whether a charge along the unit <paramref name="direction"/> from <paramref name="feet"/> is about to run its
    /// head into something that dazes it: rock, or a trunk at its full thickness, a wall as high as its head and not a ledge
    /// it steps up.</summary>
    public static bool CrashesAt(ChunkManager chunks, Vector3 feet, Vector3 direction)
    {
        var side = new Vector3(-direction.Z, 0f, direction.X) * TriceratopsConfig.CrashHalfWidthBlocks;
        for (var across = -1; across <= 1; across++)
            for (var ahead = TriceratopsConfig.CrashAheadBlocks; ahead > 0.5f; ahead -= 0.9f)
                if (IsWall(chunks, feet + direction * ahead + side * across)) return true;
        return false;
    }

    private static bool IsWall(ChunkManager chunks, Vector3 at) =>
        Dazes(chunks, at + new Vector3(0f, TriceratopsConfig.CrashLowBlocks, 0f))
        && Dazes(chunks, at + new Vector3(0f, TriceratopsConfig.CrashHighBlocks, 0f));

    private static bool Dazes(ChunkManager chunks, Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return chunks.TryGetCell(x, y, z, out var id, out var state) && BlockType.HoldsFullFace(id, state)
               && (BlockType.IsTreeWood(id) || BlockType.ById[id] is { Sfx: "hit_rock" or "hit_metal" });
    }

    // --- The rider's ram ---

    /// <inheritdoc />
    public override bool CanRam => true;

    /// <inheritdoc />
    public override bool TryRam()
    {
        if (!IsDriven || IsDying || _ramIn > 0f || Stamina?.CanSprint == false) return false;
        _ramLeft = TamingConfig.RamSeconds;
        _ramIn = TamingConfig.RamCooldownSeconds - TamingConfig.RamCooldownSlackSeconds;
        _rammed.Clear();
        StartAttack(RamAction);
        Voice(SfxLibrary.TriceratopsRoarGroup);
        return true;
    }

    /// <inheritdoc />
    public override void TickRidden(float deltaTime)
    {
        TickRam(deltaTime);
        base.TickRidden(deltaTime);
    }

    private void TickRam(float deltaTime)
    {
        _ramLeft = MathF.Max(0f, _ramLeft - deltaTime);
        _ramIn = MathF.Max(0f, _ramIn - deltaTime);
    }

    // --- Its blows ---

    /// <inheritdoc />
    public override bool IsRamming => !IsDying && (_charging || _ramLeft > 0f);

    /// <inheritdoc />
    public override (Vector3 Center, float HalfExtent) RamFront =>
        (Feet + FacingDirection * TriceratopsConfig.RamAheadBlocks + new Vector3(0f, TriceratopsConfig.RamHalfExtent, 0f),
            TriceratopsConfig.RamHalfExtent);

    // Each body is thrown once per charge
    /// <inheritdoc />
    public override bool TryClaimRamHit(object victim) => _rammed.Add(victim);

    /// <inheritdoc />
    public override bool TryTakeStrike() => !IsTamed && Animation.ConsumeEvent(ImpactEvent);

    /// <inheritdoc />
    public override bool StrikeReaches(Vector3 eye) =>
        MobTargets.InMeleeReach(Position, eye, TriceratopsConfig.GoreReach)
        && Vector3.Dot(FacingDirection, Vector3.Normalize(eye - Position)) > 0.5f;

    /// <inheritdoc />
    public override int StrikeDamage =>
        IsTamed ? TriceratopsConfig.RamDamage : _charging ? TriceratopsConfig.ChargeDamage : TriceratopsConfig.GoreDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed =>
        IsTamed ? TriceratopsConfig.RamKnockbackSpeed
        : _charging ? TriceratopsConfig.ChargeKnockbackSpeed : TriceratopsConfig.GoreKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift =>
        _charging ? TriceratopsConfig.ChargeKnockbackLift : TriceratopsConfig.GoreKnockbackLift;

    // --- A client's mirror ---

    /// <inheritdoc />
    public override byte Posture => IsWornOut ? WornOutBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) => _wornOutMirrored = (posture & WornOutBit) != 0;
}
