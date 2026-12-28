using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// An animal that flies but also comes down to rest (<see cref="Crow"/>, <see cref="Dragonfly"/>). In the air
/// it steers like any flyer (<see cref="FlyToward"/>); every so often, with nobody to react to and solid
/// ground under it, it lands (its <c>land</c> clip) and from then on is a walker standing still, held down by
/// gravity, playing its ground clips. It takes off again (its <c>takeoff</c> clip, with a kick upward) when
/// its rest is over, when it is hurt, or when it heeds somebody, unless its species would rather stay down
/// for that target (<see cref="StaysPerchedNear"/>). The locomotion clips follow the state
/// (<see cref="EntityAnimator.SetGait"/>), and since a client cannot tell a hovering body from a sitting one,
/// the state rides the animal's <see cref="Posture"/> to its mirror. Drowsy at night
/// (<see cref="Animal.IsDrowsy"/>) it comes down at once and stays down, asleep on its perch. Main thread only.
/// </summary>
public abstract class FlyingAnimal : Animal
{
    private const byte PerchedBit = 1;
    private const byte ChasingBit = 2;

    private bool _perched;
    private bool _chasing;
    private float _postureTimer;
    private Vector3? _perchSpot;
    private bool _perchSearched;

    protected FlyingAnimal(EntityType type, Vector3 position, FlightTuning flight, bool spawnIn)
        : base(type, position, flight.CruiseSpeed, spawnIn, flight)
    {
        _postureTimer = Roll(AirSeconds.Min, AirSeconds.Max);
        ApplyGait();
    }

    /// <summary>How long it stays up between two rests, shortest and longest:
    /// <see cref="WildlifeConfig.FlyerAirMinSeconds"/>..<c>Max</c> by default; a soarer stays up far longer.</summary>
    protected virtual (float Min, float Max) AirSeconds =>
        (WildlifeConfig.FlyerAirMinSeconds, WildlifeConfig.FlyerAirMaxSeconds);

    /// <summary>Whether its air time is up and it wants down (a soarer then leaves its height for the ground).</summary>
    protected bool WantsDown => Perches && !_perched && _postureTimer <= 0f;

    /// <summary>Ends its air time within <paramref name="seconds"/> at the latest (carrion to come down to).</summary>
    protected void CutAirTime(float seconds) => _postureTimer = MathF.Min(_postureTimer, seconds);

    /// <summary>Keeps it aloft for <paramref name="seconds"/> more before it looks for a perch again (one that found
    /// none).</summary>
    protected void StayUp(float seconds)
    {
        _postureTimer = seconds;
        _perchSpot = null;
        _perchSearched = false;
    }

    /// <summary>Whether it stays down past its rest's end (a scavenger at its meal). False by default.</summary>
    protected virtual bool KeepsPerch => false;

    /// <summary>The way it moves while down, given the stroll toward its wander point (<paramref name="wanderMove"/>):
    /// that stroll by default; a scavenger hops to its meal instead. Only read while <see cref="PerchedSpeed"/> is above 0.</summary>
    protected virtual Vector3 PerchedMove(Vector3 wanderMove, float deltaTime) => wanderMove;

    /// <summary>Takes off from the ground at once (somebody came too close); nothing in the air or mid-clip.</summary>
    protected void LeavePerch()
    {
        if (_perched && !Animation.IsActionPlaying && !IsDying) TakeOff();
    }

    /// <summary>Whether it sits on the ground rather than flies.</summary>
    public bool IsPerched => _perched;

    /// <summary>Whether it is after somebody; a mirror knows it too (<see cref="Posture"/>).</summary>
    public bool IsChasing => _chasing;

    /// <summary>The idle and moving clips it plays on the ground.</summary>
    protected abstract (string Idle, string Move) GroundClips { get; }

    /// <summary>The idle and moving clips it plays in the air, <paramref name="chasing"/> somebody or not.</summary>
    protected abstract (string Idle, string Move) AirClips(bool chasing);

    /// <summary>The counted action (<see cref="RealmMob.StartAttack(int)"/>) that plays its take-off clip.</summary>
    protected abstract int TakeoffAction { get; }

    /// <summary>The counted action that plays its landing clip.</summary>
    protected abstract int LandAction { get; }

    /// <summary>How long it sits before it takes off again by itself.</summary>
    protected virtual (float Min, float Max) PerchSeconds =>
        (WildlifeConfig.FlyerPerchMinSeconds, WildlifeConfig.FlyerPerchMaxSeconds);

    /// <summary>Whether it ever comes down to rest. False keeps it in the air for good (a bat, which hangs instead,
    /// a hummingbird, a drifting seed).</summary>
    protected virtual bool Perches => true;

    /// <summary>Whether it also comes down on water, to float there (a duck). False by default: only solid ground.</summary>
    protected virtual bool LandsOnWater => false;

    /// <summary>How fast it moves about while down (a duck paddling), 0 for one that sits still.</summary>
    protected virtual float PerchedSpeed => 0f;

    /// <summary>Where it would rather land than on whatever ground lies below (a tree top), or null for any
    /// ground. Asked once per rest; a spot it cannot reach in time is given up.</summary>
    protected virtual Vector3? ChoosePerchSpot(ChunkManager chunks) => null;

    /// <summary>Somewhere it must fly to instead of resting or wandering (a thief's prize), or null.</summary>
    protected virtual Vector3? Errand => null;

    /// <summary>Whether, sitting on the ground, it stays there for <paramref name="target"/> instead of taking
    /// off (a crow pecking at the ankles beside it). False by default.</summary>
    protected virtual bool StaysPerchedNear(IMobTarget target) => false;

    // It sleeps only sitting down
    /// <inheritdoc />
    protected override bool RestsEasy => base.RestsEasy && _perched;

    /// <inheritdoc />
    protected override void ApplyAwakeGait(float blendSeconds) => ApplyGait(blendSeconds);

    // A flyer's walk slots only fill the walker's contract: it never walks anywhere
    /// <inheritdoc />
    protected override float WalkSpeed => Flight!.Value.CruiseSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <inheritdoc />
    public override byte Posture => (byte)((_perched ? PerchedBit : 0) | (_chasing ? ChasingBit : 0));

    // Its ground loops and its sleep show only on one that sits; the fly clip is its chase
    /// <inheritdoc />
    public override byte PostureShowing(string clip) =>
        Perches && (clip == GroundClips.Idle || clip == GroundClips.Move || clip == SleepClip) ? PerchedBit
        : clip == EntityAnimator.FlyClip ? ChasingBit
        : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture)
    {
        var perched = (posture & PerchedBit) != 0;
        var chasing = (posture & ChasingBit) != 0;
        if (perched == _perched && chasing == _chasing) return;
        _perched = perched;
        _chasing = chasing;
        ApplyGait();
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0 && _perched && !IsDying) TakeOff();
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (!IsDying)
        {
            if (target == null && !IsAsleep) IdleTick(deltaTime);
            TickPosture(target, deltaTime, chunks);
            if (target != null != _chasing)
            {
                _chasing = target != null;
                ApplyGait();
            }
        }

        if (_perched && !IsDying)
        {
            // Down it is a walker: gravity settles it there and holds it (afloat, when it came down on water), and
            // it stands still unless its species moves about down there
            var speed = PerchedSpeed * MoveFactor;
            Walk(speed > 0f ? PerchedMove(move, deltaTime) : Vector3.Zero, null, speed, speed, 0f, deltaTime, chunks);
            return;
        }

        FlyToward(target, Errand ?? _perchSpot ?? wander, deltaTime, chunks);
    }

    /// <summary>Whether its air time is up and it is flying to the perch it chose
    /// (<see cref="ChoosePerchSpot"/>), the goal <see cref="FlyToward"/> is then given.</summary>
    protected bool HeadsForPerch => _perchSpot != null;

    /// <summary>One frame of flight: toward its place over <paramref name="target"/> (or at it, mid-attack),
    /// to <paramref name="wander"/>, or hovering where it is.</summary>
    protected abstract void FlyToward(IMobTarget? target, Vector3? goal, float deltaTime, ChunkManager chunks);

    // Lands when its time in the air is up and there is ground to land on; takes off when its rest is over or
    // somebody it will not sit still for comes near. Never in the middle of a clip. Drowsy, its air time is up
    // at once and its rest lasts the night.
    private void TickPosture(IMobTarget? target, float deltaTime, ChunkManager chunks)
    {
        _postureTimer -= deltaTime;
        if (IsDrowsy && !_perched) _postureTimer = MathF.Min(_postureTimer, 0f);
        if (Animation.IsActionPlaying || IsAsleep) return;

        if (_perched)
        {
            if (HoldsPerch) return;
            if (KeepsPerch && target == null && !IsDrowsy) return;
            if (target != null ? !StaysPerchedNear(target) : (_postureTimer <= 0f && !IsDrowsy) || Errand != null)
                TakeOff();
            return;
        }

        if (!Perches || target != null || (_postureTimer > 0f && !HoldsPerch) || Errand != null) return;

        // Its air time is up: head for a high perch if it likes one, else (or once that has taken too long) any ground
        if (_perchSpot == null && _postureTimer > -WildlifeConfig.FlyerPerchSeekSeconds && !_perchSearched)
        {
            _perchSearched = true;
            _perchSpot = ChoosePerchSpot(chunks);
        }

        if (_perchSpot is { } spot)
        {
            if (_postureTimer < -WildlifeConfig.FlyerPerchSeekSeconds) _perchSpot = null;
            else if (Vector2.DistanceSquared(new Vector2(Position.X, Position.Z), new Vector2(spot.X, spot.Z)) > 0.5f)
                return;
        }

        if (GroundToLandOn(chunks)) Land();
    }

    // Its perch is the pose it stays in
    /// <inheritdoc />
    protected override string? StayPose => null;

    // A tamed flyer told to stay comes down at once and sits until told otherwise
    private bool HoldsPerch => Bond is { Staying: true };

    /// <inheritdoc />
    protected override void OnCarried(bool grounded)
    {
        if (grounded == _perched || Animation.IsActionPlaying) return;
        if (grounded)
        {
            Land();
            return;
        }

        // Lifted by its rider: the take-off clip without the kick, the rider's motion already rises
        var velocity = Velocity;
        TakeOff();
        SetVelocity(velocity);
    }

    // Whether solid ground lies within the landing drop below; water, which the probe also stops at, only for a
    // species that floats (never a burning fluid)
    private bool GroundToLandOn(ChunkManager chunks)
    {
        var bottom = Position.Y - BodyHeight * 0.5f;
        if (FlightSteering.GroundBelow(chunks, Position, bottom, WildlifeConfig.FlyerLandDropBlocks) is not { } depth)
            return false;
        var (x, y, z) = new Vector3(Position.X, bottom - depth - 0.5f, Position.Z).BlockCell();
        var id = chunks.GetBlockGlobal(x, y, z);
        return BlockType.IsSolid(id) || (LandsOnWater && PerchSearch.IsCalmWater(id));
    }

    private void Land()
    {
        _perched = true;
        // On a ledge or a branch it must not slide on over the edge
        if (_perchSpot != null) SetVelocity(new Vector3(0f, Velocity.Y, 0f));
        _perchSpot = null;
        _perchSearched = false;
        _postureTimer = Roll(PerchSeconds.Min, PerchSeconds.Max);
        StartAttack(LandAction);
        ApplyGait();
    }

    private void TakeOff()
    {
        _perched = false;
        _perchSpot = null;
        _perchSearched = false;
        _postureTimer = Roll(AirSeconds.Min, AirSeconds.Max);
        StartAttack(TakeoffAction);
        SetVelocity(Velocity with { Y = Flight!.Value.VerticalSpeed });
        ApplyGait();
    }

    /// <summary>Puts the clips of its state on again, for a species whose <see cref="AirClips"/> change with a state
    /// of its own (a bat hanging).</summary>
    protected void RefreshGait() => ApplyGait();

    // Asleep the sleep clip is its pair; the state's own comes back when it wakes (ApplyAwakeGait)
    private void ApplyGait(float blendSeconds = EntityAnimator.GaitBlendSeconds)
    {
        if (IsAsleep) return;
        var (idle, move) = _perched ? GroundClips : AirClips(_chasing);
        Animation.SetGait(idle, move, Flight!.Value.CruiseSpeed, blendSeconds);
    }
}
