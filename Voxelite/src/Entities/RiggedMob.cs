using System;
using System.Numerics;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Mires;
using VoxelEngine.Player;

namespace VoxelEngine.Entities;

/// <summary>
/// A walking or flying mob animated from the Blockbench clips in its model through an
/// <see cref="EntityAnimator"/>: the goblin and the hell mobs. Owns what they share: the body
/// physics (walking toward a move with a damped velocity, an auto-jump over a one-block step,
/// floating and paddling in water, landings; or, for a kind built with a <see cref="FlightTuning"/>,
/// steered flight with no gravity, <see cref="Fly"/>), the facing that turns toward a goal, the death,
/// spawn and hurt clips, a client mirror's animation, and the procedural body language the clips
/// cannot give (<see cref="BodyEffect"/>). A subclass decides the move and its attacks each frame
/// and hands them to <see cref="Walk"/> or <see cref="Fly"/>, or to <see cref="Tumble"/> for a body rolled up
/// into a bouncing ball. Main thread only.
/// </summary>
public abstract class RiggedMob : Mob
{
    // Optional clips: absent ones simply play nothing, the procedural BodyEffect still shows.
    public const string HurtClip = "hurt";
    public const string DeathClip = "death";
    public const string SpawnClip = "spawn";

    // Damp rate of the walking velocity toward the chosen move, so the body speeds up and turns
    // over a few frames instead of snapping to full speed.
    private const float MoveAccel = 12f;

    // Hit flash: snapped to full on TakeDamage, then fades linearly back over this long.
    private const float HitFlashSeconds = 0.25f;

    // Body language drawn on top of the clips (see BodyEffect): a forward lean that follows the
    // walk, a flinch on a hit, a fall backward on death and the spawn pop.
    private const float TurnRate = 14f;
    private const float LeanPerSpeed = 0.045f;
    private const float MaxLean = 0.2f;
    private const float HitLeanPerKick = 1.1f;
    private const float DeathFallRadians = 1.45f;
    private const float WaterLean = 0.12f;

    // A flyer pitches its nose up while it climbs (and down in a dive) and banks into a turn: in a
    // turn its velocity lags its facing, so the sideways part of the velocity tells which way it turns.
    private const float ClimbPitchPerSpeed = 0.06f;
    private const float MaxFlightPitch = 0.45f;
    private const float BankPerSpeed = 0.12f;
    private const float MaxBank = 0.5f;
    private const float FlightLeanRate = 6f;

    private Vector3 _velocity;
    private bool _inWater;

    /// <summary>Whether it is off the ground and out of the water: nothing to push off or turn on.</summary>
    protected bool IsAirborne => !IsGrounded && !_inWater;
    // How fast the fluid at the feet lets the body move (BlockType.SwimSpeedOf: 1 dry or in water, under 1 in lava or oil)
    private float _fluidSwim = 1f;
    private float _lean;
    private float _bank;
    private bool _facingKnown;
    private bool _deathPlayed;
    private bool _hitWall;

    /// <summary>Whether a block stopped the last frame's move sideways.</summary>
    protected bool HitWall => _hitWall;

    private float _flightClock;
    private readonly float _bobPhase;

    /// <param name="walkReferenceSpeed">The speed the walk (or fly) clip is authored at, which scales its playback.</param>
    /// <param name="spawnIn">Plays the spawn clip and the pop-in; false starts settled.</param>
    /// <param name="flight">Makes the kind a flyer (<see cref="Fly"/>, the <see cref="EntityAnimator.FlyClip"/>
    /// locomotion clip); null walks.</param>
    protected RiggedMob(EntityType type, Vector3 position, float walkReferenceSpeed, bool spawnIn,
        FlightTuning? flight = null) : base(type, position)
    {
        _walkReferenceSpeed = walkReferenceSpeed;
        flight?.Validate();
        Flight = flight;
        if (flight is { } tuning)
        {
            HoverHeight = MathUtils.Lerp(tuning.HoverMinBlocks, tuning.HoverMaxBlocks, Random.Shared.NextSingle());
            _bobPhase = Random.Shared.NextSingle() * MathF.Tau;
        }

        Animation = new EntityAnimator(type.Model.Animations, walkReferenceSpeed, MoveClip);
        if (spawnIn) Animation.Play(SpawnClip);
        else FinishSpawn();
        // A kind whose entity file names a guard raises it (CB-7, CB-11, CB-12)
        if (type.Guard is { } guard) _guard = new MobGuard(guard);
    }

    /// <summary>The guard clip: the guard raised and held (cut when it lowers).</summary>
    public const string GuardClip = "guard";

    /// <summary>The clip a heavy blow through the guard plays: the guard smashed open, the body staggering.</summary>
    public const string GuardBreakClip = "guard_break";

    private readonly MobGuard? _guard;
    private MobGuardState _shownGuard;

    /// <inheritdoc />
    public override MobGuard? Guard => _guard;

    /// <summary>Whether the mob is too busy to raise its guard: an attack clip playing (not the guard's own clips). A kind
    /// adds its own busy moments (a charge).</summary>
    protected virtual bool GuardBusy =>
        Animation.IsActionPlaying && !Animation.IsPlaying(GuardClip) && !Animation.IsPlaying(GuardBreakClip);

    /// <summary>A block set up a counter-swing at <paramref name="target"/>: a kind that answers one swings now. Nothing
    /// by default.</summary>
    protected virtual void Counter(IMobTarget target) { }

    // Whether the target looks this way (inside the guard's cone toward the mob); one that reports no facing always does
    private bool Faces(IMobTarget target) =>
        target.Facing == Vector3.Zero
        || MobGuard.FromFront(target.Eye, target.Facing, Position, _guard!.Tuning.HalfAngleDegrees);

    // The clip the guard state shows: the guard up while up, cut back to the stance when it lowers, the break when a heavy
    // blow smashed it. A server and a client's mirror (MirrorGuard) run the same.
    private void ShowGuard(MobGuardState state)
    {
        if (state == _shownGuard) return;
        var was = _shownGuard;
        _shownGuard = state;
        if (state == MobGuardState.Up) Animation.Play(GuardClip);
        else if (state == MobGuardState.Staggered) Animation.Play(GuardBreakClip);
        else if (was == MobGuardState.Up && Animation.IsPlaying(GuardClip)) Animation.CutAction();
    }

    /// <inheritdoc />
    public override void MirrorGuard(byte flags) =>
        ShowGuard((flags & 2) != 0 ? MobGuardState.Staggered : (flags & 1) != 0 ? MobGuardState.Up : MobGuardState.Down);

    /// <summary>Whether the guard keeps the mob still this frame: about to raise it, behind it raised, or staggering
    /// from a broken one, it neither moves nor attacks.</summary>
    protected bool GuardHolds => _guard is { State: MobGuardState.Reacting or MobGuardState.Up or MobGuardState.Staggered };

    /// <summary>
    /// Runs the kind's guard one frame (nothing for a kind without one, or a dying mob): a <paramref name="target"/>
    /// within the guard's reach (<paramref name="dist"/> blocks off) and facing the mob threatens it, the mob's own swing
    /// never raises it (<see cref="GuardBusy"/>), the guard's clip follows its state, and a block's counter-swing is
    /// taken (<see cref="Counter"/>).
    /// </summary>
    protected void TickGuard(IMobTarget? target, float dist, float deltaTime)
    {
        if (_guard == null || IsDying) return;
        var threatened = target != null && dist <= _guard.Tuning.Reach && Faces(target);
        _guard.Update(deltaTime, threatened, GuardBusy, IsChampion, Random.Shared.NextSingle);
        ShowGuard(_guard.State);
        if (target != null && _guard.TakeCounter()) Counter(target);
    }

    /// <summary>The locomotion clip the animator starts on: walk for a walker, fly for a flyer, and a swimmer's own
    /// (<c>swim</c>). A constant per kind, since the constructor reads it.</summary>
    protected virtual string MoveClip => Flight == null ? EntityAnimator.WalkClip : EntityAnimator.FlyClip;

    /// <summary>The mob's own animation state, driven by its speed and actions.</summary>
    public EntityAnimator Animation { get; }

    /// <summary>How this kind flies, or null for a walker.</summary>
    public FlightTuning? Flight { get; }

    /// <inheritdoc />
    public override bool Flies => Flight.HasValue;

    /// <summary>A flyer's own hover height inside its kind's band, rolled at spawn so a flock spreads out
    /// (0 for a walker): over a chased target's eye (<see cref="FlightSteering.ChaseGoal"/>) or the floor.</summary>
    public float HoverHeight { get; }

    /// <summary>The body-center height the last <see cref="Fly"/> steered to (its goal under the floor rule,
    /// bob included), which a gliding flyer reads to decide when to beat back up.</summary>
    protected float FlightAimHeight { get; private set; }

    /// <summary>Height of the collision body, a champion's grown by its <see cref="Mob.BodyScale"/>;
    /// <see cref="Mob.Position"/> is its center.</summary>
    public float BodyHeight => BaseBodyHeight * BodyScale;

    /// <summary>Half the collision body's horizontal edge, a champion's grown by its <see cref="Mob.BodyScale"/>.</summary>
    public float BodyHalfWidth => BaseBodyHalfWidth * BodyScale;

    /// <summary>The kind's own body height, before a champion's scale.</summary>
    protected abstract float BaseBodyHeight { get; }

    /// <summary>The kind's own half width, before a champion's scale.</summary>
    protected abstract float BaseBodyHalfWidth { get; }

    /// <inheritdoc />
    /// <remarks>The body grew about its center, so it is lifted by half the growth to keep its feet on the ground (a
    /// flyer, which keeps no feet on anything, is left where it is).</remarks>
    protected override void OnBodyScaleChanged(float previousScale)
    {
        if (Flies) return;
        Position += new Vector3(0f, (BodyScale - previousScale) * BaseBodyHeight * 0.5f, 0f);
    }

    /// <summary>How far under a fluid's surface the feet of this body rest while it floats, in blocks
    /// (<see cref="FloatDepth.Of"/>). 0, on top of the water, for a kind at home on it (a flyer set down on a
    /// pond, a water strider) and for a dead swimmer drifting at the surface.</summary>
    protected virtual float RestingDepth => Flies ? 0f : FloatDepth.Of(BodyHeight);

    /// <summary>Whether the mob currently stands on the ground.</summary>
    public bool IsGrounded { get; protected set; }

    /// <summary>Where the rig roots: the body center less half its height.</summary>
    public Vector3 Feet => Position - new Vector3(0f, BodyHeight * 0.5f, 0f);

    /// <inheritdoc />
    public override float BodyHalfExtent => BodyHalfWidth;

    /// <inheritdoc />
    public override float BodyHalfHeight => BodyHeight * 0.5f;

    /// <inheritdoc />
    public override float HeadAboveCenter => BodyHeight * 0.5f;

    /// <inheritdoc />
    public override Vector3 Velocity => _velocity;

    /// <inheritdoc />
    protected override void SetVelocity(Vector3 velocity) => _velocity = velocity;

    /// <summary>Unit horizontal direction the mob faces (the model faces -Z at yaw 0).</summary>
    protected Vector3 Forward => new(-MathF.Sin(Facing), 0f, -MathF.Cos(Facing));

    // Unit horizontal direction to the mob's right
    protected Vector3 Right => new(MathF.Cos(Facing), 0f, -MathF.Sin(Facing));

    /// <summary>The collision body's half extents about <see cref="Mob.Position"/>.</summary>
    protected Vector3 HalfExtents => new(BodyHalfWidth, BodyHeight * 0.5f, BodyHalfWidth);

    /// <summary>The looping clip a dormant mob lies in (a dungeon's sleeper, <see cref="Doze"/>).</summary>
    public const string SleepClip = "sleep";

    private readonly float _walkReferenceSpeed;
    private bool _roused;

    /// <summary>Whether the mob lies dormant: it lies in its <see cref="SleepClip"/>, and its manager hands it no target
    /// and no wander goal until it is roused (<see cref="Rouse"/>; a hit rouses it too).</summary>
    public bool IsDormant { get; private set; }

    /// <summary>Whether the mob has ever lain dormant (<see cref="Doze"/>): a dungeon's sleeper, asleep or woken. Its bed,
    /// not the save, brings it back (<c>DungeonSleepers</c>), so it is never saved.</summary>
    public bool IsSleeper { get; private set; }

    /// <summary>Whether the kind's model authors a <see cref="SleepClip"/>, so it can lie dormant.</summary>
    public bool CanDoze => Animation.HasClip(SleepClip);

    /// <summary>Lays the mob down dormant (a sleeper spawned on its bed, or a client mirroring one); nothing for a kind
    /// with no sleep clip or a dying mob.</summary>
    public void Doze()
    {
        if (IsDormant || !CanDoze || IsDying) return;
        IsDormant = true;
        IsSleeper = true;
        Animation.SetGait(SleepClip, SleepClip, _walkReferenceSpeed, MobConfig.SleeperSettleSeconds);
    }

    /// <summary>Wakes a dormant mob: it gets up into its idle and walk; the next <see cref="TakeRoused"/> reports it once.
    /// Nothing for one awake.</summary>
    public void Rouse()
    {
        if (!IsDormant) return;
        IsDormant = false;
        _roused = true;
        Animation.SetGait(EntityAnimator.IdleClip, MoveClip, _walkReferenceSpeed, MobConfig.SleeperRiseSeconds);
    }

    /// <summary>True once after the mob was roused (by <see cref="Rouse"/> or a hit), for the sleeper tracker's alarm.</summary>
    public bool TakeRoused()
    {
        var roused = _roused;
        _roused = false;
        return roused;
    }

    /// <summary>A client mirrors the server's dormant flag: lies down or gets up as told, reporting nothing.</summary>
    public void MirrorDormant(bool dormant)
    {
        if (dormant) Doze();
        else if (IsDormant)
        {
            Rouse();
            _roused = false;
        }
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        var wasDying = IsDying;
        // An ambush: a blow on a dormant mob lands harder, and wakes it
        if (amount > 0 && IsDormant)
        {
            amount *= MobConfig.SleeperAmbushFactor;
            Rouse();
        }
        base.TakeDamage(amount);
        // A flinch on top of whatever is playing, so a hit never cancels an attack.
        if (amount > 0 && !wasDying) Animation.PlayOverlay(HurtClip);
    }

    /// <summary>A client's mob is driven by server snapshots, not by its update: this advances the
    /// clips from the mirrored velocity so it still walks (or flies, by its 3D speed) and idles, and a
    /// flyer keeps pitching and banking with it.</summary>
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        AdvancePose(deltaTime);
        if (Flies) LeanIntoFlight(deltaTime);
        PlayDeathOnce();
    }

    /// <summary>What the locomotion crossfade runs on: the horizontal speed of a walker, the 3D speed of a flyer
    /// (and of a climber, which overrides it).</summary>
    protected virtual float LocomotionSpeed =>
        Flies ? _velocity.Length() : MathF.Sqrt(_velocity.X * _velocity.X + _velocity.Z * _velocity.Z);

    /// <summary>
    /// Fills <paramref name="parts"/> (one per <see cref="RigSkeleton.Names"/>) with the world matrix of every rig part,
    /// before the <see cref="BodyEffect"/>: posed by the animator about the feet and turned by the facing. A kind that
    /// stands some other way (a spider on a wall, its legs solved against the blocks) overrides it.
    /// </summary>
    public virtual void PoseParts(RigSkeleton skeleton, Span<Matrix4x4> parts) =>
        PosePartsAt(skeleton, Matrix4x4.CreateRotationY(Facing) * Matrix4x4.CreateTranslation(Feet), parts);

    /// <summary>
    /// The rig's parts in the mob's pose, composed onto <paramref name="root"/> (where the model's origin stands and
    /// which way it faces): the animator's layers, which a kind that poses some bones itself on top of its clips (a sky
    /// jellyfish's bell wobbling under a landing) overrides. A model viewer that stands the mob somewhere else calls it
    /// with its own root.
    /// </summary>
    public virtual void PosePartsAt(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts) =>
        skeleton.Pose(Animation, root, parts);

    /// <summary>
    /// <see cref="PoseParts"/> once per <paramref name="frame"/>: the shadow, entity and mirror passes of one frame all
    /// read the first one's matrices, since nothing moves a mob between them.
    /// </summary>
    internal ReadOnlySpan<Matrix4x4> PoseFor(RigSkeleton skeleton, long frame)
    {
        if (_posedFrame == frame && _posed.Length == skeleton.Names.Length) return _posed;
        if (_posed.Length != skeleton.Names.Length) _posed = new Matrix4x4[skeleton.Names.Length];
        PoseParts(skeleton, _posed);
        _posedFrame = frame;
        return _posed;
    }

    /// <summary>The matrices <see cref="PoseFor"/> gave last, in the order of <see cref="RigSkeleton.Names"/>: the body as
    /// it was last drawn. Empty before.</summary>
    internal ReadOnlySpan<Matrix4x4> LastPose => _posed;

    private Matrix4x4[] _posed = [];
    private long _posedFrame = -1;

    /// <summary>Whether the rig part named <paramref name="part"/> is drawn now; every one is, but for a kind that passes
    /// for something else.</summary>
    public virtual bool ShowsPart(string part) => true;

    /// <summary>How far the rig part named <paramref name="part"/> has withered, is overgrown and has come apart; whole by
    /// default. What it holds and wears takes the same.</summary>
    public virtual BodyDecay DecayOf(string part) => default;

    /// <summary>
    /// The radius of a ball about <see cref="Mob.Position"/> that holds everything drawn of the mob, with its body effect
    /// or without (the shadow pass), whatever it plays. <paramref name="rigReach"/> is its rig's
    /// <see cref="RigSkeleton.Reach"/>.
    /// </summary>
    internal float DrawRadius(float rigReach)
    {
        // The root's origin and the body effect's pivot both stand on the body: under its center, or at it
        var pivot = MathF.Max(BodyHeight * 0.5f, BodyHalfWidth);
        return MathF.Max(1f, BodyScale) * PopOvershoot * (PoseReach(rigReach) + pivot) + pivot;
    }

    // The most MathUtils.EaseOutBack, the spawn pop's curve, passes 1 by
    private const float PopOvershoot = 1.1001f;

    /// <summary>How far from the root's origin the posed rig can reach: its clips' own reach, more for a kind that moves
    /// parts beyond them.</summary>
    protected virtual float PoseReach(float rigReach) => rigReach;

    /// <summary>
    /// The pose the clips cannot give: a forward lean into the walk (backward when backpedaling) or a
    /// flyer's climb pitch and bank, a flinch recoil while the hit spring rings, the fall backward and
    /// shrink of the death, and the spawn pop; about the feet for a walker, the body center for a flyer.
    /// Multiply it after the part matrix (row-vector order).
    /// </summary>
    public Matrix4x4 BodyEffect(Vector3 feet)
    {
        var shape = IsDying && ShedsBones ? Matrix4x4.Identity : ShapeEffect(feet);
        if (BodyScale == 1f) return shape;
        // A champion's whole rig grows about its feet (a flyer's about its center), so the bigger body still stands
        var pivot = Flies ? feet + new Vector3(0f, BodyHeight * 0.5f, 0f) : feet;
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateScale(BodyScale) * Matrix4x4.CreateTranslation(pivot)
               * shape;
    }

    /// <summary>The kind's own body language over its clips (<see cref="BodyEffect"/> before a champion's scale): the
    /// lean, the flyer's pitch and bank, the flinch, the death and the spawn pop. A body that moves differently (a
    /// crawler, a rolled-up ball) replaces it.</summary>
    protected virtual Matrix4x4 ShapeEffect(Vector3 feet)
    {
        var scale = MathUtils.EaseOutBack(SpawnProgress)
                    * (1f - MathUtils.EaseInCubic(MathUtils.InverseLerp(0.7f, 1f, DeathProgress)));
        var tilt = _lean + HitKick * HitLeanPerKick
                   + DeathFallRadians * MathUtils.EaseInCubic(MathUtils.InverseLerp(0f, 0.55f, DeathProgress));
        var pivot = Flies ? feet + new Vector3(0f, BodyHeight * 0.5f, 0f) : feet;
        // Positive about the right axis tips the head backward; the lean is stored as forward-positive.
        var effect = Matrix4x4.CreateTranslation(-pivot)
                     * Matrix4x4.CreateScale(MathF.Max(scale, 0.001f))
                     * Matrix4x4.CreateFromAxisAngle(Right, -tilt);
        // Positive about the forward axis dips the right side
        if (_bank != 0f) effect *= Matrix4x4.CreateFromAxisAngle(Forward, _bank);
        return effect * Matrix4x4.CreateTranslation(pivot);
    }

    /// <inheritdoc />
    public override bool IsMidAttack => !IsDying && Animation.IsActionPlaying && !Animation.IsPlaying(SpawnClip);

    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed)
    {
        if (!Flies) direction.Y = 0f;
        if (direction.LengthSquared() < 1e-6f) return;
        direction = Vector3.Normalize(direction);
        if (Flies)
        {
            _velocity = direction * speed;
            return;
        }
        _velocity.X = direction.X * speed;
        _velocity.Z = direction.Z * speed;
    }

    /// <summary>The start of a frame of the mob's own update: the life-cycle clocks, the hit flash
    /// fade and, once dying, the death clip (played once).</summary>
    protected void TickBody(float deltaTime)
    {
        TickLife(deltaTime);
        _hitFlash = MathF.Max(0f, _hitFlash - deltaTime / HitFlashSeconds);
        PlayDeathOnce();
    }

    /// <summary>Release the posed rig as individual pieces when death begins.</summary>
    public virtual bool ShedsBones => false;

    private void AdvancePose(float deltaTime)
    {
        if (!IsDying || !ShedsBones) Animation.Update(deltaTime, LocomotionSpeed);
    }

    private void PlayDeathOnce()
    {
        if (ShedsBones || !IsDying || _deathPlayed) return;
        _deathPlayed = true;
        Animation.PlayHeld(DeathClip);
    }

    /// <summary>Turns the facing toward <paramref name="yaw"/> over a few frames, or at once on the
    /// very first look. On a detour round harm the walk decides the facing instead.</summary>
    protected void FaceYaw(float yaw, float deltaTime)
    {
        if (IsOnDetour) return;
        if (_facingKnown) TurnToward(yaw, TurnRate, deltaTime);
        else Facing = yaw;
        _facingKnown = true;
    }

    /// <summary>The yaw that points the model's -Z front along the horizontal <paramref name="to"/>.</summary>
    protected static float YawOf(Vector3 to) => MathF.Atan2(-to.X, -to.Z);

    /// <summary>
    /// A stroll toward <paramref name="goal"/> (a wander point) at <see cref="MobConfig.MobWanderSpeedFactor"/>:
    /// the move to hand to <see cref="Walk"/>, zero once within <see cref="MobConfig.MobWanderArriveBlocks"/>
    /// or while an action plays.
    /// </summary>
    protected Vector3 WanderMove(Vector3 goal, float deltaTime)
    {
        if (IsDying || Animation.IsActionPlaying) return Vector3.Zero;
        var to = new Vector3(goal.X - Position.X, 0f, goal.Z - Position.Z);
        var dist = to.Length();
        if (dist <= MobConfig.MobWanderArriveBlocks) return Vector3.Zero;
        FaceYaw(YawOf(to), deltaTime);
        return to / dist * MobConfig.MobWanderSpeedFactor;
    }

    /// <summary>
    /// Moves the body for one frame: never off a ledge the fall would punish (unless
    /// <paramref name="targetEye"/> is down there) nor into what hurts it, but round it where a way leads
    /// (<see cref="HazardSteering"/>), the horizontal velocity eased toward
    /// <paramref name="move"/> times <paramref name="groundSpeed"/> on the ground or
    /// <paramref name="swimSpeed"/> afloat (friction toward a stop with no move), an auto-jump at
    /// <paramref name="jumpSpeed"/> over a step walked into last frame, then the physics, the
    /// clips and the lean.
    /// </summary>
    protected void Walk(Vector3 move, Vector3? targetEye, float groundSpeed, float swimSpeed, float jumpSpeed,
        float deltaTime, ChunkManager chunks)
    {
        // A body that goes nowhere by itself (dying, rooted, perched) is not steered either
        if (!IsDying && groundSpeed > 0f) move = SteerClear(move, targetEye, deltaTime, chunks);

        _mire = SinksInMire ? MireContact.Of(Position with { Y = Position.Y - HalfExtents.Y }, HalfExtents.X, BodyHeight, chunks) : null;
        // One that hunts and does not mind its feet struggles; one on its way out walks, and works itself up the bank
        _mireEffort = move == Vector3.Zero || IsDying ? MireEffort.Still
            : _hitWall ? MireEffort.Climb
            : targetEye != null && !IsOnDetour ? MireEffort.Struggle
            : MireEffort.Walk;
        if (IsGrounded || _inWater)
        {
            // A thick fluid at the feet (lava, oil) drags a wade and a swim alike, and a mire a walk
            var speed = (IsGrounded ? groundSpeed : swimSpeed) * _fluidSwim * (_mire?.Pace ?? 1f);
            var moving = move != Vector3.Zero;
            var rate = moving ? MoveAccel : IsGrounded ? BodyMotion.GroundFriction : 0f;
            if (rate > 0f)
            {
                _velocity.X = MathUtils.Damp(_velocity.X, move.X * speed, rate, deltaTime);
                _velocity.Z = MathUtils.Damp(_velocity.Z, move.Z * speed, rate, deltaTime);
            }
            if (!moving && IsGrounded)
            {
                if (MathF.Abs(_velocity.X) < 0.01f) _velocity.X = 0f;
                if (MathF.Abs(_velocity.Z) < 0.01f) _velocity.Z = 0f;
            }

            // Auto-jump a one-block step the mob walked into last frame.
            if (moving && _hitWall && _mire is not { Depth: > MireConfig.JumpDepth })
            {
                _velocity.Y = jumpSpeed;
                IsGrounded = false;
            }
        }

        // Rising from an auto-jump with a move intent, keep driving toward the goal: the jump left the
        // ground, and without this the mob would rise and fall in the same column against the step.
        else if (_velocity.Y > 0f && move != Vector3.Zero)
        {
            _velocity.X = MathUtils.Damp(_velocity.X, move.X * groundSpeed, MoveAccel, deltaTime);
            _velocity.Z = MathUtils.Damp(_velocity.Z, move.Z * groundSpeed, MoveAccel, deltaTime);
        }

        ApplyPhysics(deltaTime, chunks);
        if (IsGrounded && !_inWater)
            NoteWalked(MathF.Sqrt(_velocity.X * _velocity.X + _velocity.Z * _velocity.Z) * deltaTime);

        AdvancePose(deltaTime);

        // Lean into the movement along the facing; afloat it leans back a little as it paddles.
        var along = _velocity.X * Forward.X + _velocity.Z * Forward.Z;
        var leanTarget = Math.Clamp(along * LeanPerSpeed, -MaxLean, MaxLean) - (_inWater ? WaterLean : 0f);
        _lean = MathUtils.Damp(_lean, IsDying ? 0f : leanTarget, 8f, deltaTime);
        // A flyer set down on the ground levels out of whatever turn it banked into
        _bank = MathUtils.Damp(_bank, 0f, FlightLeanRate, deltaTime);
    }

    // The move with what would hurt the mob walked round, left or stopped at. On such a detour it faces the way it walks,
    // whatever it was about to look at (FaceYaw), and a stroll that got nowhere picks another goal.
    private Vector3 SteerClear(Vector3 move, Vector3? targetEye, float deltaTime, ChunkManager chunks)
    {
        _steering ??= new HazardSteering();
        var steered = _steering.Steer(Footprint, move, _velocity, targetEye, IsGrounded || _inWater, IsCommitted,
            deltaTime, chunks);
        if (IsOnDetour) TurnToward(YawOf(steered), TurnRate, deltaTime);
        if (_steering.GaveUp && targetEye == null) ForgetWanderGoal();
        return steered;
    }

    private HazardSteering? _steering;

    /// <inheritdoc />
    protected override bool SinksInMire => !Flies && !Type.MireProof;

    // The mire that holds the body this frame of its walk, and how it works in it
    private MireContact? _mire;
    private MireEffort _mireEffort;

    // Walking round harm with no attack playing, which would face its target
    private bool IsOnDetour => _steering is { OnDetour: true } && !Animation.IsActionPlaying;

    /// <summary>Whether the mob is in a rush it cannot bend (a charge): it stops short of harm, but goes round none.</summary>
    protected virtual bool IsCommitted => false;

    /// <summary>
    /// One frame of flight, for a kind built with a <see cref="FlightTuning"/>: no gravity, ground
    /// friction, auto-jump, ledge caution or fall damage. The velocity is steered on all three axes
    /// toward <paramref name="goal"/> (<see cref="FlightSteering"/>: a chased target's
    /// <see cref="FlightSteering.ChaseGoal"/>, a wander point, or null to hover where it is at
    /// <see cref="HoverHeight"/> over the floor), its height kept by the floor rule (the hover band
    /// while idle, the minimum clearance while <paramref name="chasing"/>) plus a gentle bob, slid along
    /// walls by the probe, at <paramref name="speedFactor"/> of the tuning. The body then sweeps through
    /// <see cref="BoxSweep"/> like any mob, so it never enters a solid cell. It faces its goal, plays the
    /// fly clip by its 3D speed and pitches and banks. A dying flyer drops out of the sky. A non-null
    /// <paramref name="glide"/> replaces the height steering: the flyer falls under its <c>Gravity</c> down to a
    /// steady descent at its <c>Sink</c> speed (a calm crow gliding, which flaps itself back up to
    /// <see cref="FlightAimHeight"/>, so a flap's lift is a hop that arcs over rather than a nudge the steering
    /// swallows); the wall probe's climb, the floor and the body sweep still apply. A swimmer
    /// (<see cref="Mob.Swims"/>) flies the same way through water: the seabed is its floor
    /// (<see cref="FlightSteering.GroundBelow"/>), its goal height and its climb stay under the surface
    /// (<see cref="FlightSteering.SwimCeiling"/>) and it never steers into a dry cell or into water shallower than
    /// its <see cref="MinSwimDepth"/> (<see cref="FlightSteering.AvoidDry"/>). With <paramref name="faceGoal"/> false it
    /// keeps the facing its owner gave it (a flyer circling a target it watches).
    /// </summary>
    protected void Fly(Vector3? goal, bool chasing, float speedFactor, float deltaTime, ChunkManager chunks,
        (float Sink, float Gravity)? glide = null, bool faceGoal = true)
    {
        if (Flight is not { } flight)
            throw new InvalidOperationException($"Entity '{Type.Name}' has no flight tuning and cannot fly.");

        _flightClock += deltaTime;
        if (IsDying)
        {
            _velocity.Y = BodyMotion.Fall(_velocity.Y, deltaTime);
            if (IsGrounded) BodyMotion.ScrubOnGround(ref _velocity, deltaTime);
        }
        else
        {
            var half = HalfExtents;
            var bottom = Position.Y - half.Y;
            float? groundTop = FlightSteering.GroundBelow(chunks, Position, bottom,
                MobConfig.MobFlightGroundProbeBlocks, fluidIsFloor: !Swims) is { } depth ? bottom - depth : null;
            var aim = goal ?? Position with { Y = groundTop is { } floor ? floor + half.Y + HoverHeight : Position.Y };
            aim.Y = FlightSteering.GoalHeight(aim.Y + FlightSteering.BobOffset(_flightClock, _bobPhase, flight),
                groundTop, half.Y, flight, overGround: !chasing);
            var ceiling = Swims ? FlightSteering.SwimCeiling(Position, half.Y, chunks) : float.PositiveInfinity;
            aim.Y = MathF.Min(aim.Y, ceiling);
            FlightAimHeight = aim.Y;

            var desired = FlightSteering.DesiredVelocity(Position, aim, flight, speedFactor);
            if (glide is { } g) desired.Y = -g.Sink;
            desired = FlightSteering.AvoidSolids(Position, half, desired, flight.VerticalSpeed * speedFactor, chunks);
            if (Swims)
            {
                desired.Y = FlightSteering.HoldUnderCeiling(desired.Y, Position.Y, ceiling);
                desired = FlightSteering.AvoidDry(Position, desired, MinSwimDepth, chunks);
            }
            desired = HarmProbe.AvoidInFlight(Footprint, desired, flight.VerticalSpeed * speedFactor, chunks);
            var steered = BodyMotion.Steer(_velocity, desired, flight.Acceleration, deltaTime);
            // Gliding with no wall to climb, it falls under its own weight until it sinks at the glide speed
            if (glide is { } fall && desired.Y <= -fall.Sink && _velocity.Y > -fall.Sink)
                steered.Y = MathF.Max(_velocity.Y - fall.Gravity * deltaTime, -fall.Sink);
            _velocity = StaysOutdoors(chasing) ? FlightSteering.KeepOutdoors(Position, steered) : steered;

            var toGoal = new Vector3(aim.X - Position.X, 0f, aim.Z - Position.Z);
            if (faceGoal && toGoal.LengthSquared() > MobConfig.MobFlightArriveBlocks * MobConfig.MobFlightArriveBlocks)
                FaceYaw(YawOf(toGoal), deltaTime);
        }

        SweepBody(deltaTime, chunks);
        AdvancePose(deltaTime);
        LeanIntoFlight(deltaTime);
    }

    /// <summary>One frame of a body at rest on something that is no block to its sweep (a bird on a wire or a thin branch): it
    /// eases onto <paramref name="feet"/> at <paramref name="rate"/> and stays exactly there, as if on the ground, with no
    /// gravity.</summary>
    protected void HoldAt(Vector3 feet, float rate, float deltaTime)
    {
        var center = feet + new Vector3(0f, BodyHeight * 0.5f, 0f);
        Position = Vector3.DistanceSquared(Position, center) < 1e-6f ? center : Position.Damp(center, rate, deltaTime);
        _velocity = Vector3.Zero;
        IsGrounded = true;
        _inWater = false;
        _hitWall = false;
        AdvancePose(deltaTime);
        _lean = MathUtils.Damp(_lean, 0f, 8f, deltaTime);
        _bank = MathUtils.Damp(_bank, 0f, FlightLeanRate, deltaTime);
    }

    /// <summary>The pose of a body its rider moves (<see cref="Player.Riding.MountMotion"/>): it takes the rider's
    /// <paramref name="center"/>, <paramref name="velocity"/>, <paramref name="facing"/> and footing as they are, with
    /// no AI and no sweep of its own; its clocks and clips advance in <see cref="TickCarried"/>.</summary>
    protected void TakeCarriedPose(Vector3 center, Vector3 velocity, float facing, bool grounded)
    {
        Position = center;
        _velocity = velocity;
        Facing = facing;
        _facingKnown = true;
        IsGrounded = grounded;
    }

    /// <summary>A frame of a carried body: its life clocks, clips and lean only.</summary>
    protected void TickCarried(float deltaTime)
    {
        TickBody(deltaTime);
        AdvancePose(deltaTime);
        if (Flies) LeanIntoFlight(deltaTime);
    }

    /// <summary>A flyer's frame flown at exactly <paramref name="velocity"/>, with no steering, floor rule or wall
    /// probe: a committed rush nothing bends (zero holds it where it is). The body still sweeps through
    /// <see cref="BoxSweep"/>, so it never enters a solid cell; it faces the way it flies and its clips and lean run.
    /// Returns whether a solid stopped it on any axis.</summary>
    protected bool Rush(Vector3 velocity, float deltaTime, ChunkManager chunks)
    {
        _velocity = velocity;
        _flightClock += deltaTime;
        var across = new Vector3(velocity.X, 0f, velocity.Z);
        if (across.LengthSquared() > 1e-4f) FaceYaw(YawOf(across), deltaTime);
        var stopped = SweepBody(deltaTime, chunks);
        AdvancePose(deltaTime);
        LeanIntoFlight(deltaTime);
        return stopped;
    }

    /// <summary>The water depth a swimmer (<see cref="Mob.Swims"/>) needs: <see cref="Fly"/> treats shallower water as
    /// a wall. 0, none, by default.</summary>
    protected virtual float MinSwimDepth => 0f;

    /// <summary>Whether <see cref="Fly"/> keeps this flyer from entering a Lost Garden's dungeon
    /// (<see cref="FlightSteering.KeepOutdoors"/>): any that only drifts about, by default; one that is
    /// <paramref name="chasing"/> follows its target in.</summary>
    protected virtual bool StaysOutdoors(bool chasing) => !chasing;

    /// <summary>Whether a flyer of this kind pitches into its climb and banks into its turn
    /// (<see cref="BodyEffect"/>). True by default; a body that stays level (a sky jellyfish, whose bell is stood
    /// on) answers false.</summary>
    protected virtual bool LeansIntoFlight => true;

    // A flyer's pitch (nose up in a climb, forward into its speed) and bank (into the turn)
    private void LeanIntoFlight(float deltaTime)
    {
        var along = Vector3.Dot(_velocity, Forward);
        var side = Vector3.Dot(_velocity, Right);
        var level = IsDying || !LeansIntoFlight;
        var pitch = Math.Clamp(along * LeanPerSpeed - _velocity.Y * ClimbPitchPerSpeed, -MaxFlightPitch, MaxFlightPitch);
        var bank = Math.Clamp(-side * BankPerSpeed, -MaxBank, MaxBank);
        _lean = MathUtils.Damp(_lean, level ? 0f : pitch, FlightLeanRate, deltaTime);
        _bank = MathUtils.Damp(_bank, level ? 0f : bank, FlightLeanRate, deltaTime);
    }

    /// <summary>
    /// Moves the body for one frame as a ball (a curled scorchback): on the ground its horizontal velocity eases
    /// toward <paramref name="drive"/> times <paramref name="driveSpeed"/> (friction toward a stop with no drive),
    /// it falls or floats like any body, and where the sweep stops it, it bounces back with
    /// <paramref name="restitution"/> of its speed on that axis instead of standing still
    /// (<see cref="BodyMotion.Rebound"/>; an impact under <see cref="BodyMotion.HeavyBounceThreshold"/> rests). A
    /// driven ball that rolled into a wall last frame hops at <paramref name="hopSpeed"/> and keeps pushing while
    /// it rises, so it clears a step the way a walker's auto-jump does. No ledge caution: a ball rolls off.
    /// Returns whether it bounced off anything this frame.
    /// </summary>
    protected bool Tumble(Vector3 drive, float driveSpeed, float restitution, float hopSpeed, float deltaTime,
        ChunkManager chunks)
    {
        var driven = drive != Vector3.Zero;
        var steering = driven && (IsGrounded || _inWater || _velocity.Y > 0f);
        if (steering)
        {
            _velocity.X = MathUtils.Damp(_velocity.X, drive.X * driveSpeed, MoveAccel, deltaTime);
            _velocity.Z = MathUtils.Damp(_velocity.Z, drive.Z * driveSpeed, MoveAccel, deltaTime);
        }
        else if (IsGrounded)
        {
            BodyMotion.ScrubOnGround(ref _velocity, deltaTime);
        }

        if (driven && (IsGrounded || _inWater) && _hitWall)
        {
            _velocity.Y = hopSpeed;
            IsGrounded = false;
        }

        FallOrFloat(deltaTime, chunks);

        var movement = _velocity * deltaTime;
        Position = BoxSweep.MoveBody(Position, movement, HalfExtents, chunks, out var hitX, out var hitZ, out var hitY);
        _hitWall = hitX || hitZ;

        var landed = hitY && movement.Y < 0f;
        if (landed && !IsGrounded) NoteLanding(-_velocity.Y, BodyMotion.Gravity, _inWater);

        // A driven ball rising over a step keeps pushing at the step's face instead of bouncing off it
        var climbing = driven && movement.Y > 0f;
        var before = _velocity;
        _velocity = BodyMotion.Rebound(_velocity, hitX && !climbing, hitY, hitZ && !climbing,
            _inWater ? 0f : restitution, BodyMotion.HeavyBounceThreshold);
        IsGrounded = landed && _velocity.Y == 0f;

        AdvancePose(deltaTime);
        _lean = MathUtils.Damp(_lean, 0f, 8f, deltaTime);

        // An axis that turned back (rather than coming to rest) is a bounce
        return (_velocity.X != before.X && _velocity.X != 0f) || (_velocity.Y != before.Y && _velocity.Y != 0f)
               || (_velocity.Z != before.Z && _velocity.Z != 0f);
    }

    private void ApplyPhysics(float deltaTime, ChunkManager chunks)
    {
        if (_mire is not { } mire)
        {
            FallOrFloat(deltaTime, chunks);
            SweepBody(deltaTime, chunks);
            return;
        }
        _inWater = false;
        _fluidSwim = 1f;
        _velocity.Y = MireRules.VerticalSpeed(mire, _mireEffort, BodyHeight, _velocity.Y, BodyMotion.Gravity, deltaTime);
        SweepBody(deltaTime, chunks);
        // It stands in the mire, but for a jump off its surface
        if (_velocity.Y <= 0f || !MireRules.CanJump(mire)) IsGrounded = true;
    }

    // Gravity, or the buoyancy of a body whose feet are under a fluid surface
    private void FallOrFloat(float deltaTime, ChunkManager chunks)
    {
        var feetY = Position.Y - BodyHeight * 0.5f;
        var feet = Position with { Y = feetY };
        var feetCell = FloatDepth.FeetCell(feet);
        var depth = RestingDepth;
        var surfaceY = FloatDepth.SurfaceOver(chunks, feet, depth);
        var floating = feetY < surfaceY;
        _inWater = floating;
        _fluidSwim = chunks.TryGetCell(feetCell.X, feetCell.Y, feetCell.Z, out var feetId, out _)
            ? BlockType.SwimSpeedOf(feetId)
            : 1f;

        // Buoyancy, the slime's and the item drops' numbers: a floating body eases toward the depth it rests at,
        // by a speed proportional to how far off it is, so it climbs, or sinks in off a beach, and lies there. Where the
        // water is shallower than that depth it sinks to the bottom and wades.
        if (floating)
        {
            _velocity.Y = BodyMotion.FloatTowardSurface(_velocity.Y, surfaceY, feetY + depth, deltaTime);
            BodyMotion.DragInWater(ref _velocity, deltaTime, _fluidSwim);
        }
        else
        {
            _velocity.Y = BodyMotion.Fall(_velocity.Y, deltaTime);
        }
    }

    // Moves the body by its velocity one axis at a time (X, Z, then Y), stopping each at a solid; returns whether
    // any axis was stopped
    private bool SweepBody(float deltaTime, ChunkManager chunks)
    {
        var movement = _velocity * deltaTime;
        var half = HalfExtents;

        Position = BoxSweep.MoveBody(Position, movement, half, chunks, out var hitX, out var hitZ, out var hitY, SinksInMire);

        // While rising the sideways speed survives a wall hit, so an auto-jump from flush against a
        // one-block step keeps pushing into the step's face until the body clears the top
        if (movement.Y <= 0f)
        {
            if (hitX) _velocity.X = 0f;
            if (hitZ) _velocity.Z = 0f;
        }
        _hitWall = hitX || hitZ;

        if (hitY)
        {
            // IsGrounded still holds last frame's answer here, so this is the landing frame
            if (movement.Y < 0f && !IsGrounded) NoteLanding(-_velocity.Y, BodyMotion.Gravity, _inWater);
            IsGrounded = movement.Y < 0f;
            _velocity.Y = 0f;
        }
        else
        {
            IsGrounded = false;
        }
        return hitX || hitZ || hitY;
    }
}
