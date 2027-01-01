using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Items;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The moss boar: an overgrown boar that paws the ground (<c>paw</c>, the tell), fixes its line at the last stroke and
/// charges straight along it, past where its target stood. A step aside dodges it; whoever is in the way is hit once and
/// thrown. A wall or a pillar stops the charge and stuns the boar (<c>stun</c>), when a blow bites deeper: the opening. Up
/// close it gores (<c>gore</c>). One spawned to harry (<see cref="Harries"/>, an add in a boss's hall) goes for whoever
/// keeps away or shoots (<see cref="PickHarried"/>). Main thread only.
/// </summary>
public sealed class MossBoar : GardenMob
{
    /// <summary>The entity file name (<c>assets/data/entities/moss_boar.json</c>).</summary>
    public const string EntityName = "moss_boar";

    public const string GoreClip = "gore";
    public const string PawClip = "paw";

    /// <summary>The looping clips of the charge and of the reeling after it.</summary>
    public const string RunClip = "run";
    public const string StunClip = "stun";

    /// <summary>Timeline event on the paw clip at each stroke of the hoof.</summary>
    public const string PawEvent = "paw";

    // The attack variants: the gore and the pawing that opens a charge
    private const int GoreVariant = 0;
    private const int PawVariant = 1;

    // How far ahead of its body it looks for the step or the wall that stopped it, and the heights it looks at over its
    // feet: one a step reaches, two only a wall does
    private const float ObstacleProbeBlocks = 0.35f;
    private const float StepProbeHeight = 0.5f;
    private static readonly float[] WallProbeHeights = [1.4f, 2.2f];

    // A charge that a ledge or a crowd has brought under this share of its pace for a moment is over
    private const float SpentSpeedShare = 0.2f;
    private const float SpentAfterSeconds = 0.35f;

    private readonly List<IMobTarget> _struck = [];
    private float _goreCooldown;
    private float _chargeCooldown = GardenMobConfig.BoarFirstChargeDelaySeconds;
    private int _strokes;
    private Vector3? _line;
    private float _runLeft;
    private float _runTime;
    private float _stunLeft;
    private IMobTarget? _harried;
    private float _harryLeft;

    /// <param name="type">The kind, with its model and clips.</param>
    /// <param name="position">The body center it stands at.</param>
    /// <param name="harries">Whether it goes for whoever keeps away or shoots.</param>
    /// <param name="spawnIn">Plays the spawn pop; false starts settled.</param>
    public MossBoar(EntityType type, Vector3 position, bool harries = false, bool spawnIn = true)
        : base(type, position, GardenMobConfig.BoarWalkClipSpeed, spawnIn)
    {
        Harries = harries;
    }

    /// <summary>Whether it goes for whoever keeps farthest away or shoots instead of the nearest player.</summary>
    public bool Harries { get; }

    /// <summary>What the boar is up to.</summary>
    public BoarStance Stance { get; private set; }

    /// <inheritdoc />
    public override GardenMobState State => new(Harry: Harries);

    /// <inheritdoc />
    public override float ShoveSpeed => GardenMobConfig.BoarShoveSpeed;

    /// <inheritdoc />
    /// <remarks>A charge runs its line out whoever is left to chase.</remarks>
    public override bool Strolls => Stance == BoarStance.Calm && _line == null;

    /// <inheritdoc />
    public override float DeathSeconds => GardenMobConfig.BoarDeathSeconds;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GardenMobConfig.BoarHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GardenMobConfig.BoarHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => GardenMobConfig.BoarWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => GardenMobConfig.BoarJumpSpeed;

    /// <inheritdoc />
    /// <remarks>It turns with its target until its line is fixed, and never in the middle of a gore.</remarks>
    protected override bool FacesTarget =>
        Stance == BoarStance.Calm && _line == null && !Animation.IsPlaying(GoreClip);

    /// <inheritdoc />
    public override bool IsMidAttack => base.IsMidAttack || (!IsDying && Stance == BoarStance.Charging);

    /// <inheritdoc />
    public override string AttackClip => GoreClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == PawVariant ? PawClip : GoreClip;

    /// <inheritdoc />
    protected override string[] ActedEvents { get; } = [ImpactEvent, PawEvent];

    /// <inheritdoc />
    protected override GardenCue CueOf(string eventName) => eventName switch
    {
        PawEvent => GardenCue.Paw,
        ImpactEvent => GardenCue.Swing,
        _ => GardenCue.None,
    };

    /// <summary>Whether its gore lands on a player whose eye is at <paramref name="eye"/>: in reach and still in front of
    /// it.</summary>
    public bool GoreReaches(Vector3 eye) =>
        MobTargets.InMeleeReach(Position, eye, GardenMobConfig.BoarGoreReach)
        && MobGuard.FromFront(Position, Forward, eye, GardenMobConfig.BoarGoreHalfAngleDegrees);

    /// <summary>Whether the charge runs <paramref name="target"/> down now; true once a charge for each target.</summary>
    public bool RunsDown(IMobTarget target)
    {
        if (Stance != BoarStance.Charging || _struck.Contains(target)
            || !MobTargets.BodyTouches(target.Eye, Position, BodyHalfWidth + GardenMobConfig.BoarChargeTouchBlocks))
            return false;
        _struck.Add(target);
        return true;
    }

    /// <summary>
    /// The target a harrying boar at <paramref name="position"/> goes for: the farthest living one with a bow or a staff in
    /// hand, else the farthest, within <see cref="GardenMobConfig.BoarHarryRadiusBlocks"/>; an immune one only when nobody
    /// else is there. -1 with nobody in reach.
    /// </summary>
    public static int PickHarried(IReadOnlyList<IMobTarget> targets, Vector3 position)
    {
        const float radius = GardenMobConfig.BoarHarryRadiusBlocks;
        var best = -1;
        var bestScore = float.NegativeInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            var away = new Vector2(target.Eye.X - position.X, target.Eye.Z - position.Z).Length();
            if (target.IsDead || away > radius) continue;
            // Any shooter outranks anybody else, and anybody who can be hurt outranks one who cannot
            var score = away + (Shoots(target) ? radius * 2f : 0f) - (target.IsImmune ? radius * 4f : 0f);
            if (score <= bestScore) continue;
            best = i;
            bestScore = score;
        }
        return best;
    }

    /// <summary>The target a harrying boar goes for this frame (<see cref="PickHarried"/>): it keeps to one for
    /// <see cref="GardenMobConfig.BoarHarryHoldSeconds"/>, and all through its pawing and its charge.</summary>
    public int HarriedTarget(IReadOnlyList<IMobTarget> targets, float deltaTime)
    {
        _harryLeft -= deltaTime;
        if (_harried is { IsDead: false } && (_harryLeft > 0f || IsMidAttack))
        {
            for (var i = 0; i < targets.Count; i++)
                if (ReferenceEquals(targets[i], _harried)) return i;
        }
        var picked = PickHarried(targets, Position);
        _harried = picked < 0 ? null : targets[picked];
        _harryLeft = GardenMobConfig.BoarHarryHoldSeconds;
        return picked;
    }

    private static bool Shoots(IMobTarget target) =>
        ItemRegistry.TryGet(target.HeldItem) is { } item && (item is StaffItem || item.Bow != null);

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from)
    {
        amount = base.ScaleDamage(amount, from);
        return Stance == BoarStance.Stunned
            ? (int)MathF.Round(amount * GardenMobConfig.BoarStunDamageFactor)
            : amount;
    }

    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed)
    {
        // Nothing turns a charge but a wall
        if (Stance != BoarStance.Charging) base.Shove(direction, speed);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _goreCooldown = MathF.Max(0f, _goreCooldown - scaledDelta);
        if (Stance == BoarStance.Calm) _chargeCooldown = MathF.Max(0f, _chargeCooldown - scaledDelta);
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (IsDying) return;
        if (Stance == BoarStance.Stunned && (_stunLeft -= deltaTime) <= 0f) Take(BoarStance.Calm);

        // The last stroke fixes the line: whoever steps out of it after this is safe
        if (TakeEvent(PawEvent) && ++_strokes == GardenMobConfig.BoarLockStroke) FixLine(target);
        if (_line != null && Stance == BoarStance.Calm && !Animation.IsPlaying(PawClip))
        {
            _struck.Clear();
            _runTime = 0f;
            Take(BoarStance.Charging);
        }
    }

    // The straight run through where the target stands now, or ahead with nobody there
    private void FixLine(IMobTarget? target)
    {
        var to = target == null ? Vector3.Zero : target.Eye - Position;
        to.Y = 0f;
        var dist = to.Length();
        _line = dist < 1e-3f ? Forward : to / dist;
        _runLeft = Math.Clamp(dist + GardenMobConfig.BoarChargeOverrunBlocks, GardenMobConfig.BoarChargeMinRunBlocks,
            GardenMobConfig.BoarChargeMaxRunBlocks);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (Stance != BoarStance.Calm) return Vector3.Zero;
        if (MobTargets.InMeleeReach(Position, target.Eye, GardenMobConfig.BoarGoreReach))
        {
            if (_goreCooldown <= 0f)
            {
                StartAttack(GoreVariant);
                _goreCooldown = GardenMobConfig.BoarGoreCooldownSeconds;
                return Vector3.Zero;
            }
        }
        else if (_chargeCooldown <= 0f && IsGrounded
                 && dist >= GardenMobConfig.BoarChargeMinBlocks && dist <= GardenMobConfig.BoarChargeMaxBlocks
                 && MathF.Abs(ChestOf(target.Eye).Y - Position.Y) <= GardenMobConfig.BoarChargeMaxRise
                 && SeesTarget(EyePoint, target, chunks))
        {
            _strokes = 0;
            _line = null;
            StartAttack(PawVariant);
            return Vector3.Zero;
        }
        return dist <= GardenMobConfig.BoarStandoffBlocks ? Vector3.Zero : toward;
    }

    /// <inheritdoc />
    protected override bool IsCommitted => Stance == BoarStance.Charging;

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (Stance != BoarStance.Charging || IsDying || _line is not { } line)
        {
            base.Locomote(Stance == BoarStance.Calm ? move : Vector3.Zero, target, wander, deltaTime, chunks);
            return;
        }

        var from = Position;
        var pace = GardenMobConfig.BoarChargeSpeed * MoveFactor;
        FaceYaw(YawOf(line), deltaTime);
        Walk(line, target?.Eye, pace, pace * 0.5f, JumpSpeed, deltaTime, chunks);

        _runTime += deltaTime;
        _runLeft -= Vector3.Dot(Position - from, line);
        var along = Vector3.Dot(Velocity, line);
        if (HitWall && IsGrounded && along < pace * GardenMobConfig.BoarGrazeSpeedShare && !StepAhead(line, chunks))
        {
            _stunLeft = GardenMobConfig.BoarStunSeconds;
            Take(BoarStance.Stunned);
        }
        else if (_runLeft <= 0f || _runTime >= GardenMobConfig.BoarChargeMaxSeconds
                 || (_runTime >= SpentAfterSeconds && IsGrounded && along < pace * SpentSpeedShare && !HitWall))
        {
            Take(BoarStance.Calm);
        }
    }

    // Whether what stopped the charge is a step it can jump: something low across its width, and nothing above it
    private bool StepAhead(Vector3 line, ChunkManager chunks)
    {
        var side = new Vector3(-line.Z, 0f, line.X) * (BodyHalfWidth * 0.9f);
        var front = Feet + line * (BodyHalfWidth + ObstacleProbeBlocks);
        var low = false;
        for (var i = -1; i <= 1; i++)
        {
            var at = front + side * i;
            foreach (var height in WallProbeHeights)
                if (Solid(at + new Vector3(0f, height, 0f), chunks)) return false;
            low |= Solid(at + new Vector3(0f, StepProbeHeight, 0f), chunks);
        }
        return low;
    }

    private static bool Solid(Vector3 at, ChunkManager chunks)
    {
        var (x, y, z) = at.BlockCell();
        return chunks.TryGetCell(x, y, z, out var id, out var state) && BlockType.IsSolidCell(id, state);
    }

    // Takes a stance, here or on a client's mirror: its gait, and the cue of a charge that sets off or ends in a wall
    private void Take(BoarStance stance)
    {
        if (stance == Stance) return;
        Stance = stance;
        switch (stance)
        {
            case BoarStance.Charging:
                Animation.SetGait(RunClip, RunClip, GardenMobConfig.BoarChargeClipSpeed);
                Note(GardenCue.Charge);
                return;
            case BoarStance.Stunned:
                Animation.SetGait(StunClip, StunClip, 1f);
                Note(GardenCue.Stun);
                break;
            default:
                Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, GardenMobConfig.BoarWalkClipSpeed);
                break;
        }
        _line = null;
        _chargeCooldown = GardenMobConfig.BoarChargeCooldownSeconds;
    }

    /// <inheritdoc />
    protected override ushort PackPose() => (ushort)Stance;

    /// <inheritdoc />
    protected override void MirrorPose(ushort pose) =>
        Take(pose <= (ushort)BoarStance.Stunned ? (BoarStance)pose : BoarStance.Calm);

    /// <summary>Throws, naming the model file, unless the model has the boar's parts, its walk, run and stun clips, the
    /// pawing with its strokes, the gore with its impact and the spawn clip.</summary>
    public static void ValidateContent(EntityType type) =>
        RequireModel(type, "Moss boar", ["Torso", "Head", "Jaw", "ArmR", "ArmL", "LegR", "LegL"],
            (EntityAnimator.WalkClip, []), (RunClip, []), (StunClip, []), (PawClip, [PawEvent]),
            (GoreClip, [ImpactEvent]), (SpawnClip, []));
}
