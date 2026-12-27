using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>
/// The sky manta: a glider ten blocks across that goes round and round in the open air between the islands, in twos and
/// threes that share one circle (<see cref="Join"/>), a mate a little outside, over and behind the one before it. It
/// beats its wings for a while and then holds them out (<see cref="GlideClip"/>, told to mirrors by its
/// <see cref="Posture"/>), and now and then rolls over once (<see cref="RollClip"/>). It heeds nobody and never attacks; hurt, it drifts off away from whoever is
/// nearest and circles anew where it ends up. Its heading leads its body: it only ever turns its nose, at a limited rate, and
/// flies along it (<see cref="FlyAlongNose"/>), and it banks by that turn, on a client as on the server. Main thread only.
/// </summary>
public sealed class SkyManta : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/sky_manta.json</c>).</summary>
    public const string EntityName = "sky_manta";

    /// <summary>The loop of held-out wings, the other half of its flight beside the wingbeats of <c>fly</c>.</summary>
    public const string GlideClip = "glide";

    /// <summary>One turn about its own length, played now and then.</summary>
    public const string RollClip = "roll";

    private const byte GlidingBit = 0x01;

    private static readonly string[] Parts =
        ["Torso", "WingR", "WingL", "WingMidR", "WingMidL", "WingTipR", "WingTipL", "Tail", "Tail2", "Tail3", "Tail4"];

    /// <summary>How the manta flies. Its rise and fall along the circle is its own, so it has no bob.</summary>
    public static readonly FlightTuning Tuning = new(
        SkyMantaConfig.CruiseSpeed, SkyMantaConfig.VerticalSpeed, SkyMantaConfig.Acceleration,
        SkyMantaConfig.HoverMinBlocks, SkyMantaConfig.HoverMaxBlocks, SkyMantaConfig.MinClearanceBlocks, 0f, 0f);

    // Its own pace among its mates, and how far into the wave of its height it is
    private readonly float _pace = 1f + Roll(-SkyMantaConfig.SpeedSpread, SkyMantaConfig.SpeedSpread);
    private float _waveClock = Roll(0f, SkyMantaConfig.CircleWaveSeconds);
    private float _gaitLeft = Roll(SkyMantaConfig.BeatMinSeconds, SkyMantaConfig.BeatMaxSeconds);
    private float _rollIn = Roll(SkyMantaConfig.RollMinSeconds, SkyMantaConfig.RollMaxSeconds);
    private bool _gliding;
    private MantaCircle? _circle;

    private bool _startled;
    private float _awayLeft;
    private Vector3 _away;

    // How fast its heading comes round (radians a second), its speed along it and its climb
    private float _turnRate;
    private float _speed;
    private float _climb;

    // What it shows of its turn: the facing of the last frame drawn, the bank and the climb's pitch eased from it
    private float? _shownFacing;
    private float _turnBank;
    private float _climbPitch;

    public SkyManta(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, SkyMantaConfig.CruiseSpeed, spawnIn, Tuning)
    {
    }

    /// <summary>The circle it flies, null until its first frame gave it one (<see cref="MantaCircle.Beside"/>).</summary>
    public MantaCircle? Circle => _circle;

    /// <summary>Whether it drifts away from somebody who hurt it.</summary>
    public bool IsLeaving => _awayLeft > 0f;

    /// <summary>Whether it holds its wings out rather than beating them.</summary>
    public bool IsGliding => _gliding;

    /// <summary>How far it leans into its turn, in radians, right wing down positive. For show only.</summary>
    public float TurnBank => _turnBank;

    /// <summary>Puts it on <paramref name="circle"/>, facing along it.</summary>
    public void Join(MantaCircle circle)
    {
        _circle = circle;
        Facing = YawOf(circle.HeadingAt(Position));
        _speed = SkyMantaConfig.CruiseSpeed;
    }

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.SkyManta;

    /// <inheritdoc />
    protected override float BaseBodyHeight => SkyMantaConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => SkyMantaConfig.HalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => SkyMantaConfig.ShoveSpeed;

    // A flyer's walk slots only fill the walker's contract: it never walks anywhere
    /// <inheritdoc />
    protected override float WalkSpeed => SkyMantaConfig.CruiseSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    // The stroll of the others would turn its nose to wander points it never flies to
    /// <inheritdoc />
    protected override bool Wanders => false;

    /// <inheritdoc />
    public override string AttackClip => RollClip;

    // The shared lean reads the sideways drift, which a body this long hardly has: it leans by its turn instead
    /// <inheritdoc />
    protected override bool LeansIntoFlight => false;

    /// <inheritdoc />
    public override float DeathSeconds => 1.6f;

    /// <summary>Throws, naming the model file, unless the model has the jointed wings and tail and the clips of its
    /// flight.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireParts(type, "SkyManta", Parts);
        foreach (var clip in (string[])[EntityAnimator.IdleClip, EntityAnimator.FlyClip, GlideClip, RollClip])
            EntityContract.RequireClip(type, "SkyManta", clip);
    }

    // Nobody concerns it. Only the one frame after a blow it looks who is nearest, to leave the other way
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (!_startled) return false;
        _startled = false;
        _awayLeft = SkyMantaConfig.AwaySeconds;
        _circle = null;
        _away = AwayFromNearest(targets) ?? Forward;
        return false;
    }

    private Vector3? AwayFromNearest(IReadOnlyList<IMobTarget> targets)
    {
        Vector3? away = null;
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var from = Position - targets[i].Eye;
            from.Y = 0f;
            var squared = from.LengthSquared();
            if (squared >= nearest || squared < 1e-4f) continue;
            nearest = squared;
            away = from / MathF.Sqrt(squared);
        }
        return away;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _startled = true;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) => _awayLeft = MathF.Max(0f, _awayLeft - scaledDelta);

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <summary>Flies one frame round its circle, or off away from a blow.</summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (IsDying)
        {
            Fly(null, chasing: false, 1f, deltaTime, chunks);
            return;
        }

        TickHabits(deltaTime);
        if (IsLeaving)
        {
            var goal = Position + _away * SkyMantaConfig.CircleRadiusMaxBlocks + Vector3.UnitY * SkyMantaConfig.AwayRiseBlocks;
            FlyAlongNose(goal, SkyMantaConfig.AwaySpeedFactor, deltaTime, chunks);
            return;
        }

        var circle = _circle ??= MantaCircle.Beside(Position, FacingDirection,
            Roll(SkyMantaConfig.CircleRadiusMinBlocks, SkyMantaConfig.CircleRadiusMaxBlocks));
        _waveClock += deltaTime;
        var wave = SkyMantaConfig.CircleWaveBlocks * MathF.Sin(_waveClock * (MathF.Tau / SkyMantaConfig.CircleWaveSeconds));
        // Everybody of a group goes round at one rate, so an outer circle is flown faster
        var pace = _pace * circle.Radius / SkyMantaConfig.CircleRadiusMaxBlocks;
        FlyAlongNose(circle.Ahead(Position, SkyMantaConfig.CircleLeadRadians) + Vector3.UnitY * wave, pace, deltaTime, chunks);
    }

    // One frame toward a goal: the nose comes round to it at a limited rate, and the body goes where the nose points, never
    // sideways. The shared flight (RiggedMob.Fly) turns the nose and the velocity each on its own, which a body this long
    // shows as sliding. With something solid right in front it stops and turns on the spot.
    private void FlyAlongNose(Vector3 goal, float pace, float deltaTime, ChunkManager chunks)
    {
        var to = goal - Position;
        var error = MathF.IEEERemainder(ClearYaw(YawOf(to), chunks) - Facing, MathF.Tau);
        var turn = Math.Clamp(error * SkyMantaConfig.TurnGain, -SkyMantaConfig.MaxTurnRate, SkyMantaConfig.MaxTurnRate);
        _turnRate = MathUtils.Damp(_turnRate, turn, SkyMantaConfig.TurnEaseRate, deltaTime);
        Facing += _turnRate * MathF.Min(MoveFactor, 1f) * deltaTime;

        var climb = Math.Clamp(to.Y * MobConfig.MobFlightAltitudeGain, -SkyMantaConfig.VerticalSpeed, SkyMantaConfig.VerticalSpeed);
        _climb = MathUtils.Damp(_climb, climb * MoveFactor, SkyMantaConfig.Acceleration, deltaTime);
        // Slower the less room it has ahead
        var room = MathF.Min(1f, ClearAhead(Facing, chunks) / SkyMantaConfig.LookBlocks);
        _speed = MathUtils.Damp(_speed, SkyMantaConfig.CruiseSpeed * pace * MoveFactor * room, SkyMantaConfig.Acceleration, deltaTime);
        if (BoxSweep.IsColliding(Position + Forward * MathF.Max(_speed * deltaTime, 0.1f), HalfExtents, chunks)) _speed = 0f;
        Rush(Forward * _speed + Vector3.UnitY * _climb, deltaTime, chunks);
    }

    // The wanted heading, or the nearest one to either side whose way is clear
    private float ClearYaw(float wanted, ChunkManager chunks)
    {
        if (IsClear(wanted, chunks)) return wanted;
        // The side its nose is already on first, so it does not waver between the two
        var side = MathF.IEEERemainder(Facing - wanted, MathF.Tau) >= 0f ? 1f : -1f;
        for (var off = 1; off <= DetourSteps; off++)
        {
            var turned = off * (MathF.PI / DetourSteps);
            if (IsClear(wanted + side * turned, chunks)) return wanted + side * turned;
            if (IsClear(wanted - side * turned, chunks)) return wanted - side * turned;
        }
        return wanted;
    }

    private const int DetourSteps = 8;

    private bool IsClear(float yaw, ChunkManager chunks) => ClearAhead(yaw, chunks) >= SkyMantaConfig.LookBlocks;

    // How far the way along a heading is free, up to LookBlocks
    private float ClearAhead(float yaw, ChunkManager chunks)
    {
        var ahead = new Vector3(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        var room = HalfExtents + new Vector3(SkyMantaConfig.WingRoomBlocks, 0f, SkyMantaConfig.WingRoomBlocks);
        for (var at = SkyMantaConfig.LookStepBlocks; at <= SkyMantaConfig.LookBlocks; at += SkyMantaConfig.LookStepBlocks)
            if (BoxSweep.IsColliding(Position + ahead * at, room, chunks))
                return at - SkyMantaConfig.LookStepBlocks;
        return SkyMantaConfig.LookBlocks;
    }

    // Too big to be thrown or jostled: either would carry it another way than it points
    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed)
    {
    }

    /// <inheritdoc />
    internal override void Nudge(Vector3 delta, ChunkManager chunks)
    {
    }

    // Beating and gliding by turns, and a roll now and then
    private void TickHabits(float deltaTime)
    {
        _gaitLeft -= deltaTime;
        if (_gaitLeft <= 0f || (_gliding && IsLeaving))
        {
            SetGliding(!_gliding);
            _gaitLeft = _gliding
                ? Roll(SkyMantaConfig.GlideMinSeconds, SkyMantaConfig.GlideMaxSeconds)
                : Roll(SkyMantaConfig.BeatMinSeconds, SkyMantaConfig.BeatMaxSeconds);
        }

        _rollIn -= deltaTime;
        if (_rollIn > 0f || IsLeaving || Animation.IsActionPlaying) return;
        _rollIn = Roll(SkyMantaConfig.RollMinSeconds, SkyMantaConfig.RollMaxSeconds);
        StartAttack();
    }

    private void SetGliding(bool gliding)
    {
        if (gliding == _gliding) return;
        _gliding = gliding;
        Animation.SetGait(EntityAnimator.IdleClip, gliding ? GlideClip : EntityAnimator.FlyClip,
            SkyMantaConfig.CruiseSpeed, SkyMantaConfig.GaitBlendSeconds);
    }

    /// <inheritdoc />
    public override byte Posture => _gliding ? GlidingBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) => SetGliding((posture & GlidingBit) != 0);

    /// <inheritdoc />
    public override byte PostureShowing(string clip) => clip == GlideClip ? GlidingBit : (byte)0;

    /// <summary>The bank into a turn of <paramref name="turnRate"/> radians a second (left positive, as
    /// <see cref="Mob.Facing"/> grows), in radians with the right wing down positive: into the turn, and never past
    /// <see cref="SkyMantaConfig.MaxBankRadians"/>.</summary>
    public static float BankOf(float turnRate) => Math.Clamp(-turnRate * SkyMantaConfig.BankPerTurnRate,
        -SkyMantaConfig.MaxBankRadians, SkyMantaConfig.MaxBankRadians);

    /// <inheritdoc />
    public override void AnimateCosmetics(float deltaTime, ChunkManager? chunks)
    {
        if (deltaTime <= 0f) return;
        var turned = _shownFacing is { } before ? MathF.IEEERemainder(Facing - before, MathF.Tau) : 0f;
        _shownFacing = Facing;
        var level = IsDying;
        _turnBank = MathUtils.Damp(_turnBank, level ? 0f : BankOf(turned / deltaTime), SkyMantaConfig.BankRate, deltaTime);
        // The nose points up its climb as it points along its way
        var across = new Vector2(Velocity.X, Velocity.Z).Length();
        var pitch = across > 0.5f ? MathF.Atan2(Velocity.Y, across) : 0f;
        _climbPitch = MathUtils.Damp(_climbPitch, level ? 0f : pitch, SkyMantaConfig.BankRate, deltaTime);
    }

    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet)
    {
        var shape = base.ShapeEffect(feet);
        if (_turnBank == 0f && _climbPitch == 0f) return shape;
        var pivot = feet + new Vector3(0f, BodyHeight * 0.5f, 0f);
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromAxisAngle(Right, _climbPitch)
               * Matrix4x4.CreateFromAxisAngle(Forward, _turnBank) * Matrix4x4.CreateTranslation(pivot) * shape;
    }
}
