using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>
/// The cloud sheep of the islands' meadows: a small grazer in a fleece like a cloud, which keeps to its herd
/// (<see cref="Mob.WanderAnchor"/>, set by <see cref="Simulation.SkyFauna.CloudSheepHerds"/>). It lets a player walk up to
/// it and shear it (<see cref="TryShear"/>), and the fleece grows back; it runs from a galeraptor and from whoever hurt
/// it, bounding as it goes (<see cref="Startle"/>). Its wool carries it: off an edge it sinks slowly, legs paddling, and
/// comes to no harm. What a mirror cannot read from its motion, the float and how much wool it wears, rides its
/// <see cref="Posture"/>. Main thread only.
/// </summary>
public sealed class CloudSheep : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/cloud_sheep.json</c>).</summary>
    public const string EntityName = "cloud_sheep";

    /// <summary>What it is shorn for, and what a woolly one leaves when it is killed.</summary>
    public const string WoolItem = "cloud_wool";

    public const string GrazeClip = "graze";
    public const string AlertClip = "alert";
    public const string HopClip = "hop";
    public const string ShornClip = "shorn";
    public const string GallopClip = "run";

    /// <summary>The loop of its slow fall.</summary>
    public const string FloatClip = "float";

    /// <summary>The rig's bones that are wool.</summary>
    public const string FleecePart = "Fleece", TailPart = "Tail";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by this index
    private const int GrazeAction = 0;
    private const int AlertAction = 1;
    private const int HopAction = 2;
    private const int ShornAction = 3;

    // The posture byte: bit 0 the float, bits 1-4 how much of the wool is missing (0 a whole fleece)
    private const byte FloatingBit = 0x01;
    private const int MissingShift = 1;
    private const int MissingSteps = 15;

    private float _regrowLeft;
    // On a mirror, how much wool the server says is missing
    private float? _mirroredWool;

    private Vector3 _fleeFrom;
    private float _fleeLeft;
    private float _veer;
    private bool _freshScare;
    private float _boundIn;
    private float _habitIn = Roll(CloudSheepConfig.HabitMinSeconds, CloudSheepConfig.HabitMaxSeconds);

    private float _fallTime;
    private bool _floating;
    private bool _floatGait;

    public CloudSheep(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, CloudSheepConfig.WalkSpeed, spawnIn)
    {
    }

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.CloudSheep;

    /// <inheritdoc />
    protected override float BaseBodyHeight => CloudSheepConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => CloudSheepConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => CloudSheepConfig.ShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => CloudSheepConfig.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => CloudSheepConfig.JumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsFleeing ? CloudSheepConfig.RunSpeed / CloudSheepConfig.WalkSpeed : 1f;

    /// <inheritdoc />
    protected override string RunClip => GallopClip;

    /// <inheritdoc />
    protected override float RunSpeed => CloudSheepConfig.RunSpeed;

    // Running from something it goes nowhere else
    /// <inheritdoc />
    protected override bool Wanders => !IsFleeing;

    /// <inheritdoc />
    public override string AttackClip => GrazeClip;

    /// <inheritdoc />
    protected override int AttackVariants => 4;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant switch
    {
        AlertAction => AlertClip,
        HopAction => HopClip,
        ShornAction => ShornClip,
        _ => GrazeClip,
    };

    /// <inheritdoc />
    protected override bool IdleActionPlaying => Animation.IsPlaying(GrazeClip) || Animation.IsPlaying(AlertClip);

    /// <summary>Whether it is running from something.</summary>
    public bool IsFleeing => _fleeLeft > 0f;

    /// <summary>What it runs from, while <see cref="IsFleeing"/>.</summary>
    public Vector3 FleesFrom => _fleeFrom;

    /// <summary>Whether it is sinking through the air on its wool.</summary>
    public bool IsFloating => _floating;

    /// <inheritdoc />
    protected override bool IsStartled => IsFleeing;

    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && !IsFleeing;

    /// <summary>How much of its fleece has grown, 0 (bare) to 1 (whole).</summary>
    public float Wool => _mirroredWool ?? 1f - _regrowLeft / CloudSheepConfig.RegrowSeconds;

    /// <summary>Whether its fleece is whole, so it may be shorn.</summary>
    public bool IsWoolly => Wool >= 1f;

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group names with
    /// wool on it and every clip of the sheep's life.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "CloudSheep", [.. EntityContract.HumanoidParts, FleecePart, TailPart]);
        foreach (var clip in (string[])[EntityAnimator.IdleClip, EntityAnimator.WalkClip, GallopClip, GrazeClip, AlertClip,
                     HopClip, ShornClip, FloatClip])
            EntityContract.RequireClip(type, "CloudSheep", clip);
    }

    /// <summary>Shears it: true, bare and with a shudder, when its fleece was whole. It holds no grudge.</summary>
    public bool TryShear()
    {
        if (!IsWoolly || IsDying || IsDead) return false;
        _regrowLeft = CloudSheepConfig.RegrowSeconds;
        StartAttack(ShornAction);
        return true;
    }

    /// <summary>Sends it running from <paramref name="from"/> for a while. A scare of its own
    /// (<paramref name="spreads"/>) takes the sheep round it along (<see cref="TakeScare"/>); one caught from another
    /// does not spread further.</summary>
    public void Startle(Vector3 from, bool spreads = true)
    {
        if (IsDying || IsDead) return;
        if (!IsFleeing)
        {
            var spread = CloudSheepConfig.FleeVeerDegrees * (MathF.PI / 180f);
            _veer = Roll(-spread, spread);
            _boundIn = 0f;
            _freshScare |= spreads;
            if (IsAsleep) WakeUp();
            if (IdleActionPlaying) Animation.CutAction();
        }
        _fleeFrom = from;
        _fleeLeft = CloudSheepConfig.FleeSeconds;
    }

    /// <summary>True once after a scare of its own, for its herd to catch.</summary>
    public bool TakeScare()
    {
        var fresh = _freshScare;
        _freshScare = false;
        return fresh;
    }

    /// <summary>Lifts its head at something far off, unless it is busy.</summary>
    public void Perk()
    {
        if (IsFleeing || IsAsleep || !IsGrounded || (Animation.IsActionPlaying && !Animation.IsPlaying(GrazeClip))) return;
        StartAttack(AlertAction);
        _habitIn = MathF.Max(_habitIn, CloudSheepConfig.HabitMinSeconds);
    }

    // Players are no threat to it. Only the frame after a blow it looks who is nearest, and runs from there
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (!_hurt) return false;
        _hurt = false;
        var from = Position + Forward;
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var squared = Vector3.DistanceSquared(targets[i].Eye, Position);
            if (squared >= nearest) continue;
            nearest = squared;
            from = targets[i].Eye;
        }
        Startle(from);
        return false;
    }

    private bool _hurt;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _hurt = true;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _fleeLeft = MathF.Max(0f, _fleeLeft - scaledDelta);
        _boundIn = MathF.Max(0f, _boundIn - scaledDelta);
        _regrowLeft = MathF.Max(0f, _regrowLeft - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <inheritdoc />
    protected override void IdleTick(float deltaTime)
    {
        if (IsFleeing) return;
        _habitIn -= deltaTime;
        if (_habitIn > 0f || !IsGrounded || Animation.IsActionPlaying) return;
        _habitIn = Roll(CloudSheepConfig.HabitMinSeconds, CloudSheepConfig.HabitMaxSeconds);
        if (Random.Shared.NextSingle() < CloudSheepConfig.GambolShare) Bound();
        else StartAttack(GrazeAction);
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (IsFleeing && !IsDying) move = Flee(deltaTime, chunks);
        CatchFall(deltaTime);
        base.Locomote(NoseFirst(move, deltaTime), target, wander, deltaTime, chunks);
        KeepNose();
        RefreshFloatGait();
    }

    // Away from the scare, turned by this flight's veer, in bounds wherever there is ground ahead to land on
    private Vector3 Flee(float deltaTime, ChunkManager chunks)
    {
        var away = Position - _fleeFrom;
        away.Y = 0f;
        away = away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : Forward;
        var (sin, cos) = MathF.SinCos(_veer);
        var move = new Vector3(away.X * cos - away.Z * sin, 0f, away.X * sin + away.Z * cos);
        FaceYaw(YawOf(move), deltaTime);
        // Only along the way it really runs, once it has come round to it
        var along = Vector3.Dot(Velocity, move);
        if (_boundIn > 0f || !IsGrounded || !IsRunning || along < CloudSheepConfig.RunSpeed * 0.9f) return move;
        _boundIn = Roll(CloudSheepConfig.BoundMinSeconds, CloudSheepConfig.BoundMaxSeconds);
        for (var ahead = 1f; ahead <= CloudSheepConfig.BoundLookBlocks; ahead++)
            if (IsLedgeAhead(Velocity, ahead, chunks, null))
                return move;
        Bound();
        return move;
    }

    private void Bound()
    {
        SetVelocity(Velocity with { Y = CloudSheepConfig.BoundSpeed });
        IsGrounded = false;
        StartAttack(HopAction);
    }

    // The wool holds the fall to a slow sink, and stops the run it went over the edge with
    private void CatchFall(float deltaTime)
    {
        var falling = !IsGrounded && !IsDying && Velocity.Y < 0f;
        _fallTime = falling ? _fallTime + deltaTime : 0f;
        _floating = _fallTime >= CloudSheepConfig.FloatAfterSeconds;
        if (!falling) return;

        var velocity = Velocity;
        velocity.Y = MathF.Max(velocity.Y, -CloudSheepConfig.FallSpeed);
        var across = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        if (_floating && across > CloudSheepConfig.DriftSpeed)
        {
            var kept = MathUtils.Damp(across, CloudSheepConfig.DriftSpeed, 3f, deltaTime) / across;
            velocity.X *= kept;
            velocity.Z *= kept;
        }
        SetVelocity(velocity);
    }

    // The float loop takes the place of the gaits once it no longer moves at a run (the shared gait rule would put its
    // own pair back as the run ends), and hands them back at the landing
    private void RefreshFloatGait()
    {
        var wanted = _floating && !IsRunning && !IsAsleep;
        if (wanted == _floatGait) return;
        _floatGait = wanted;
        if (wanted) Animation.SetGait(FloatClip, FloatClip, WalkSpeed, CloudSheepConfig.FloatBlendSeconds);
        else if (!IsAsleep) ApplyAwakeGait(CloudSheepConfig.FloatBlendSeconds);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        RefreshFloatGait();
    }

    /// <inheritdoc />
    public override byte Posture =>
        (byte)((_floating ? FloatingBit : 0) | ((int)MathF.Ceiling((1f - Wool) * MissingSteps) << MissingShift));

    /// <inheritdoc />
    public override void MirrorPosture(byte posture)
    {
        _floating = (posture & FloatingBit) != 0;
        _mirroredWool = 1f - ((posture >> MissingShift) & MissingSteps) / (float)MissingSteps;
        RefreshFloatGait();
    }

    /// <inheritdoc />
    public override byte PostureShowing(string clip) => clip switch
    {
        FloatClip => FloatingBit,
        // The shudder is the freshly shorn sheep's
        ShornClip => MissingSteps << MissingShift,
        _ => 0,
    };

    /// <inheritdoc />
    internal override int? SavedHabit => _regrowLeft > 0f ? (int)MathF.Ceiling(_regrowLeft) : null;

    /// <inheritdoc />
    internal override void RestoreHabit(int saved) => _regrowLeft = Math.Clamp(saved, 0, CloudSheepConfig.RegrowSeconds);

    /// <summary>The size the wool is drawn at when <paramref name="wool"/> (0..1) of it has grown: nothing on a bare
    /// sheep, then from <see cref="CloudSheepConfig.WoolSproutScale"/> to whole.</summary>
    public static float WoolScale(float wool) => wool <= 0f
        ? 0f
        : MathUtils.Lerp(CloudSheepConfig.WoolSproutScale, 1f, MathF.Min(wool, 1f));

    /// <inheritdoc />
    public override void PosePartsAt(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts)
    {
        base.PosePartsAt(skeleton, root, parts);
        if (Wool >= 1f) return;
        var scale = Matrix4x4.CreateScale(MathF.Max(WoolScale(Wool), HiddenPartScale));
        foreach (var part in (ReadOnlySpan<string>)[FleecePart, TailPart])
            if (skeleton.IndexOf(part) is >= 0 and var i)
                parts[i] = scale * parts[i];
    }
}
