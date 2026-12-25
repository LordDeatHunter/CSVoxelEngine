using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The spitter bloom: a big flower rooted on a floor, a wall or a ceiling (<see cref="Face"/>), which never leaves its spot.
/// Only its head turns, following its target; it spits a fan of seeds in an arc (<c>spit</c>), then shuts its petals for a
/// moment (<c>closed</c>), when a blow does little. Somebody close only gets a weak snap (<c>snap</c>). It dies with the
/// block it grows from. Main thread only.
/// </summary>
public sealed class SpitterBloom : GardenMob
{
    /// <summary>The entity file name (<c>assets/data/entities/spitter_bloom.json</c>).</summary>
    public const string EntityName = "spitter_bloom";

    /// <summary>The seed it spits: a projectile-only item.</summary>
    public const string SeedItemName = "bloom_seed";

    public const string SpitClip = "spit";
    public const string SnapClip = "snap";

    /// <summary>The looping clip of the shut bud.</summary>
    public const string ClosedClip = "closed";

    /// <summary>The model group the aim turns, petals and throat with it.</summary>
    public const string HeadPart = "Head";

    // The attack variants: the spit and the snap
    private const int SpitVariant = 0;
    private const int SnapVariant = 1;

    // The packed pose: the face in 3 bits, the shut bud, then the head's pitch in 7 bits over -90..90 degrees
    private const int FaceMask = 0x7;
    private const int ShutBit = 0x8;
    private const int PitchShift = 4;
    private const int PitchSteps = 127;

    private readonly AimTracker _aim = new();
    private readonly Vector3 _anchor;
    private float _pitch;
    private float _netPitch;
    private float _spitCooldown = GardenMobConfig.BloomFirstSpitDelaySeconds;
    private float _snapCooldown;
    private bool _shutDue;
    private float _shutLeft;
    private float _hostCheck;
    private (Vector3 Origin, Vector3 Velocity)? _volley;

    // Which parts turn with the head, worked out once per rig
    private RigSkeleton? _headRig;
    private bool[] _headParts = [];
    private int _headIndex;

    /// <param name="type">The kind, with its model and clips.</param>
    /// <param name="position">Any point of the cell it grows in (<see cref="GardenFaces.AnchorIn"/>).</param>
    /// <param name="face">The face it grows from.</param>
    /// <param name="spawnIn">Plays the spawn pop; false starts settled.</param>
    public SpitterBloom(EntityType type, Vector3 position, GardenFace face, bool spawnIn = true)
        : base(type, CenterOf(GardenFaces.AnchorIn(position, face), face, 1f), 1f, spawnIn)
    {
        Face = face;
        _anchor = GardenFaces.AnchorIn(position, face);
        var rest = RestAim();
        StandFacing(rest.Yaw);
        _pitch = _netPitch = rest.Pitch;
    }

    /// <summary>The face it grows from.</summary>
    public GardenFace Face { get; }

    /// <summary>Whether its petals are shut: a blow does <see cref="GardenMobConfig.BloomShutDamageShare"/> of its
    /// damage.</summary>
    public bool IsShut { get; private set; }

    /// <inheritdoc />
    public override GardenMobState State => new(Face: Face);

    /// <inheritdoc />
    public override float ShoveSpeed => 0f;

    /// <inheritdoc />
    public override bool Strolls => false;

    /// <inheritdoc />
    public override float DeathSeconds => GardenMobConfig.BloomDeathSeconds;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GardenMobConfig.BloomHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GardenMobConfig.BloomHalfExtent;

    /// <inheritdoc />
    protected override string MoveClip => EntityAnimator.IdleClip;

    /// <inheritdoc />
    protected override float WalkSpeed => 0f;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <inheritdoc />
    /// <remarks>Its head turns at its own rate (<see cref="Aim"/>), and not at all while it is shut.</remarks>
    protected override bool FacesTarget => false;

    /// <inheritdoc />
    /// <remarks>The body of one on a wall or a ceiling reaches into the blocks beside its cell.</remarks>
    protected override bool Suffocates => false;

    /// <inheritdoc />
    public override string AttackClip => SpitClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == SnapVariant ? SnapClip : SpitClip;

    /// <inheritdoc />
    protected override string[] ActedEvents { get; } = [ImpactEvent, ReleaseEvent];

    /// <inheritdoc />
    protected override GardenCue CueOf(string eventName) => eventName switch
    {
        ReleaseEvent => GardenCue.Shoot,
        ImpactEvent => GardenCue.Swing,
        _ => GardenCue.None,
    };

    /// <summary>The middle of its head, which the aim turns about.</summary>
    public Vector3 HeadPoint => _anchor + GardenFaces.Normal(Face) * (GardenMobConfig.BloomHeadHeight * BodyScale);

    /// <summary>The direction its head looks in.</summary>
    public Vector3 AimDirection => Vector3.TransformNormal(-Vector3.UnitZ, AimTurn);

    /// <summary>Where its seeds leave.</summary>
    public Vector3 MouthPoint => HeadPoint + AimDirection * (GardenMobConfig.BloomMouthBlocks * BodyScale);

    private Matrix4x4 AimTurn => Matrix4x4.CreateRotationX(_pitch) * Matrix4x4.CreateRotationY(Facing);

    /// <summary>Whether its snap reaches a player whose eye is at <paramref name="eye"/>, whichever way it grows.</summary>
    public bool SnapReaches(Vector3 eye) =>
        Vector3.DistanceSquared(HeadPoint, ChestOf(eye))
        <= GardenMobConfig.BloomSnapReach * GardenMobConfig.BloomSnapReach;

    /// <summary>True once per spit, at its clip's release: where the seeds leave and how fast the middle one flies.</summary>
    public bool TakeVolley(out Vector3 origin, out Vector3 velocity)
    {
        (origin, velocity) = _volley.GetValueOrDefault();
        var due = _volley.HasValue;
        _volley = null;
        return due;
    }

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from)
    {
        amount = base.ScaleDamage(amount, from);
        return IsShut ? Math.Max(1, (int)MathF.Round(amount * GardenMobConfig.BloomShutDamageShare)) : amount;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _spitCooldown = MathF.Max(0f, _spitCooldown - scaledDelta);
        _snapCooldown = MathF.Max(0f, _snapCooldown - scaledDelta);
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (IsDying) return;

        _aim.Track(deltaTime, Animation.IsPlaying(SpitClip));
        if (TakeEvent(ReleaseEvent))
        {
            var origin = MouthPoint;
            _aim.Solve(origin, GardenMobConfig.BloomSeedSpeed,
                ThrownProjectile.Gravity * GardenMobConfig.BloomSeedGravityScale, out var velocity);
            _volley = (origin, velocity);
            _shutDue = true;
        }

        // The petals close once the spit has played out
        if (_shutDue && !Animation.IsActionPlaying)
        {
            _shutDue = false;
            _shutLeft = GardenMobConfig.BloomShutSeconds;
            SetShut(true);
        }
        else if (IsShut && (_shutLeft -= deltaTime) <= 0f)
        {
            SetShut(false);
        }

        if (IsShut) return;
        var (yaw, pitch) = target == null ? RestAim() : AimAt(ChestOf(target.Eye));
        Aim(yaw, pitch, deltaTime);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (IsShut) return Vector3.Zero;
        if (SnapReaches(target.Eye))
        {
            if (_snapCooldown > 0f) return Vector3.Zero;
            StartAttack(SnapVariant);
            _snapCooldown = GardenMobConfig.BloomSnapCooldownSeconds;
        }
        else if (_spitCooldown <= 0f
                 && Vector3.Distance(HeadPoint, target.Eye) <= GardenMobConfig.BloomSpitMaxRange
                 && SeesTarget(MouthPoint, target, chunks))
        {
            _aim.Lock(target, chunks);
            StartAttack(SpitVariant);
            _spitCooldown = GardenMobConfig.BloomSpitCooldownSeconds;
        }
        return Vector3.Zero;
    }

    /// <inheritdoc />
    /// <remarks>It holds to its root; with the block behind it gone it withers.</remarks>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        Rush(Vector3.Zero, deltaTime, chunks);
        _hostCheck -= deltaTime;
        if (_hostCheck > 0f) return;
        _hostCheck = GardenMobConfig.BloomHostCheckSeconds;
        if (!GardenFaces.Holds(chunks, _anchor, Face)) Slay();
    }

    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed) { }

    /// <inheritdoc />
    internal override void Nudge(Vector3 delta, ChunkManager chunks) { }

    /// <inheritdoc />
    protected override void OnBodyScaleChanged(float previousScale) => Position = CenterOf(_anchor, Face, BodyScale);

    /// <inheritdoc />
    protected override ushort PackPose()
    {
        var steps = (int)MathF.Round((MathUtils.ToDegrees(_pitch) + 90f) / 180f * PitchSteps);
        return (ushort)((int)Face | (IsShut ? ShutBit : 0) | (Math.Clamp(steps, 0, PitchSteps) << PitchShift));
    }

    /// <summary>The face a packed item field (<see cref="GardenMob.PackNet"/>) names.</summary>
    public static GardenFace FaceIn(ushort packed) => GardenFaces.FromNumber(packed & FaceMask);

    /// <inheritdoc />
    protected override void MirrorPose(ushort pose)
    {
        SetShut((pose & ShutBit) != 0);
        _netPitch = MathUtils.ToRadians(((pose >> PitchShift) & PitchSteps) * 180f / PitchSteps - 90f);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        _pitch = MathUtils.Damp(_pitch, _netPitch, NetworkConfig.NetMirrorTurnRate, deltaTime);
    }

    /// <inheritdoc />
    /// <remarks>The rig stands on its face with its stem along the normal; the head, petals and throat then turn about
    /// the neck to where it looks.</remarks>
    public override void PoseParts(RigSkeleton skeleton, Span<Matrix4x4> parts)
    {
        var turn = GardenFaces.Turn(Face);
        PosePartsAt(skeleton, turn * Matrix4x4.CreateTranslation(_anchor), parts);

        FindHead(skeleton);
        var neck = parts[_headIndex].Translation;
        var look = Matrix4x4.CreateTranslation(-neck) * Matrix4x4.Transpose(turn) * AimTurn
                   * Matrix4x4.CreateTranslation(neck);
        for (var i = 0; i < parts.Length; i++)
            if (_headParts[i]) parts[i] *= look;
    }

    /// <inheritdoc />
    /// <remarks>It pops out of its root and withers back into it, whichever way it grows.</remarks>
    protected override Matrix4x4 ShapeEffect(Vector3 feet)
    {
        if (IsDying) return base.ShapeEffect(feet);
        var root = DeathPivot(feet);
        return Matrix4x4.CreateTranslation(-root)
               * Matrix4x4.CreateScale(MathF.Max(MathUtils.EaseOutBack(SpawnProgress), 0.001f))
               * Matrix4x4.CreateTranslation(root);
    }

    /// <inheritdoc />
    protected override Vector3 DeathPivot(Vector3 feet) =>
        feet + (Vector3.UnitY - GardenFaces.Normal(Face)) * (BodyHeight * 0.5f);

    /// <summary>Throws, naming the model file, unless the model has the stem and the head with its throat and petals, the
    /// closed clip, the spit with its release, the snap with its impact and the spawn clip.</summary>
    public static void ValidateContent(EntityType type) =>
        RequireModel(type, "Spitter bloom", ["Stem", HeadPart, "Throat", "Petal0"],
            (ClosedClip, []), (SpitClip, [ReleaseEvent]), (SnapClip, [ImpactEvent]), (SpawnClip, []));

    private static Vector3 CenterOf(Vector3 anchor, GardenFace face, float scale) =>
        anchor + GardenFaces.Normal(face) * (GardenMobConfig.BloomHeight * scale * 0.5f);

    private void SetShut(bool shut)
    {
        if (shut == IsShut) return;
        IsShut = shut;
        var clip = shut ? ClosedClip : EntityAnimator.IdleClip;
        Animation.SetGait(clip, clip, 1f);
        if (shut) Note(GardenCue.Shut);
    }

    // Where the head hangs with nobody to look at: out of a wall, level over a floor, and down from a ceiling
    private (float Yaw, float Pitch) RestAim() => Face switch
    {
        GardenFace.Floor => (Facing, 0f),
        GardenFace.Ceiling => (Facing, MathUtils.ToRadians(GardenMobConfig.BloomCeilingRestPitchDegrees)),
        _ => (YawOf(GardenFaces.Normal(Face)), 0f),
    };

    private (float Yaw, float Pitch) AimAt(Vector3 point)
    {
        var to = point - HeadPoint;
        var across = MathF.Sqrt(to.X * to.X + to.Z * to.Z);
        var limit = MathUtils.ToRadians(GardenMobConfig.BloomMaxPitchDegrees);
        return (across < 1e-3f ? Facing : YawOf(to), Math.Clamp(MathF.Atan2(to.Y, across), -limit, limit));
    }

    private void Aim(float yaw, float pitch, float deltaTime)
    {
        TurnToward(yaw, GardenMobConfig.BloomAimRate, deltaTime);
        _pitch = MathUtils.Damp(_pitch, pitch, GardenMobConfig.BloomAimRate, deltaTime);
    }

    private void FindHead(RigSkeleton skeleton)
    {
        if (ReferenceEquals(_headRig, skeleton)) return;
        _headRig = skeleton;
        _headIndex = skeleton.IndexOf(HeadPart);
        _headParts = new bool[skeleton.Names.Length];
        for (var i = 0; i < _headParts.Length; i++)
            for (var name = skeleton.Names[i]; name != null; name = skeleton.Rig.Parts[name].Parent)
                if (string.Equals(name, HeadPart, StringComparison.OrdinalIgnoreCase)) _headParts[i] = true;
    }
}
