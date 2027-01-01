using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>
/// The sky manta: a glider ten blocks across that goes round and round in the open air between the islands, in twos and
/// threes that share one circle (<see cref="Join"/>), a mate a little outside, over and behind the one before it. It
/// beats its wings for a while and then holds them out (<see cref="GlideClip"/>, told to mirrors by its
/// <see cref="Posture"/>), and now and then rolls over once (<see cref="RollClip"/>). It never attacks; hurt, it drifts off away from whoever is
/// nearest and circles anew where it ends up. Somebody holding its food calls it off its circle: it is wary of them first
/// (<see cref="HoldWary"/>), then comes for it (<see cref="ComeHungry"/>), and whoever rushes it meanwhile scares it off
/// (<see cref="Animal.FoodMood"/>). Tamed, it never lands either: it stays by hovering low in one place, follows by circling over
/// its owner, and comes down beside them when called (<see cref="Keep"/>). Its heading leads its body: it only ever turns its nose, at a limited rate, and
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

    private float _startledFor;
    private float _awayLeft;
    private Vector3 _away;

    // Whose food calls it, which mate of its group it is, and the places it hovers at: off somebody it is wary of, beside
    // somebody, and where it was told to stay
    private IMobTarget? _lurer;
    private int _mate;
    private Vector3? _wary;
    private Vector3? _beside;
    private float _besideRetry;
    private Vector3? _station;
    private bool _arrived;
    private float _weaveClock;

    // The owner it follows, how much longer it stays down beside them, and how much longer it waits after a ride
    private IMobTarget? _owner;
    private float _calledLeft;
    private float _waitLeft;

    // How fast its heading comes round (radians a second), its speed along it and its climb
    private float _turnRate;
    private float _speed;
    private float _climb;

    // What it shows of its turn: the facing of the last frame drawn, the bank and the climb's pitch eased from it
    private float? _shownFacing;
    private float _turnBank;
    private float _climbPitch;
    private bool _fastGait;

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

    /// <summary>Puts it on <paramref name="circle"/>, facing along it, as the <paramref name="mate"/>th of its
    /// group.</summary>
    public void Join(MantaCircle circle, int mate = 0)
    {
        _mate = mate;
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

    // Only whoever holds its food concerns it, and the one frame after a blow who is nearest, to leave the other way. The
    // shared notice rule never picks for it: it would skip a player nothing can hurt.
    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        _lurer = LurerAmong(targets);
        if (_startledFor <= 0f) return false;
        _lurer = null;
        _awayLeft = _startledFor;
        _startledFor = 0f;
        _circle = null;
        _away = AwayFromNearest(targets) ?? Forward;
        return false;
    }

    /// <inheritdoc />
    public override float LureRange => SkyMantaConfig.LureNoticeBlocks;

    // Rushed, it leaves as from a blow, but not as far: it may see the food again from there
    /// <inheritdoc />
    protected override void OnFoodMood(FoodMood mood)
    {
        if (mood == FoodMood.Spooked) _startledFor = SkyMantaConfig.SpookAwaySeconds;
    }

    private IMobTarget? LurerAmong(IReadOnlyList<IMobTarget> targets)
    {
        IMobTarget? lurer = null;
        var nearest = SkyMantaConfig.LureNoticeBlocks * SkyMantaConfig.LureNoticeBlocks;
        for (var i = 0; i < targets.Count; i++)
        {
            var squared = Vector3.DistanceSquared(targets[i].Eye, Position);
            if (squared > nearest || targets[i].IsDead || !IsLuredBy(targets[i])) continue;
            nearest = squared;
            lurer = targets[i];
        }
        return lurer;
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
        if (amount > 0 && !IsTamed) _startledFor = SkyMantaConfig.AwaySeconds;
    }

    /// <inheritdoc />
    protected override void OnTamed()
    {
        _startledFor = 0f;
        _awayLeft = 0f;
        _lurer = null;
        _circle = null;
        Settle();
    }

    /// <inheritdoc />
    public override void TeleportTo(Vector3 center)
    {
        base.TeleportTo(center);
        _speed = _climb = _turnRate = 0f;
        RideStart = null;
        Settle();
    }

    // Forgets every place it hovered at, so it takes new ones from where it is
    private void Settle()
    {
        _wary = _beside = _station = null;
        _besideRetry = 0f;
        _arrived = false;
    }

    /// <inheritdoc />
    protected override void OnCarried(bool grounded)
    {
        // It coasts on from its ride, and waits there for its rider
        _speed = MathF.Max(0f, Vector3.Dot(Velocity, Forward));
        _climb = Velocity.Y;
        _turnRate = 0f;
        _waitLeft = SkyMantaConfig.WaitSeconds;
        if (Animation.IsPlaying(RollClip)) Animation.CutAction();
        Settle();
    }

    /// <inheritdoc />
    public override Vector3? FollowGoal(IMobTarget? owner)
    {
        _owner = owner;
        return null;
    }

    /// <inheritdoc />
    public override Vector3? PlaceBeside(Vector3 feet, Vector3 toward, float distance, ChunkManager chunks) =>
        MantaHover.Find(feet, toward, MathF.Max(distance, SkyMantaConfig.HoverBesideBlocks), HalfExtents, chunks);

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _awayLeft = MathF.Max(0f, _awayLeft - scaledDelta);
        _besideRetry = MathF.Max(0f, _besideRetry - scaledDelta);
        _calledLeft = MathF.Max(0f, _calledLeft - scaledDelta);
        _waitLeft = MathF.Max(0f, _waitLeft - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <summary>Flies one frame round its circle, off away from a blow, to the food it is shown, or, tamed, where its owner
    /// wants it.</summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (IsDying)
        {
            Fly(null, chasing: false, 1f, deltaTime, chunks);
            return;
        }

        TickHabits(deltaTime);
        if (IsTamed)
        {
            Keep(deltaTime, chunks);
            return;
        }
        if (IsLeaving)
        {
            var goal = Position + _away * SkyMantaConfig.CircleRadiusMaxBlocks + Vector3.UnitY * SkyMantaConfig.AwayRiseBlocks;
            FlyAlongNose(goal, SkyMantaConfig.AwaySpeedFactor, deltaTime, chunks);
            return;
        }

        if (_lurer is { } holder)
        {
            _circle = null;
            if (FoodMood == FoodMood.Wary) HoldWary(holder, deltaTime, chunks);
            else ComeHungry(holder, deltaTime, chunks);
            return;
        }
        if (_wary != null || _beside != null)
        {
            // The food is gone: off on a fresh circle, higher up
            Settle();
            _circle = MantaCircle.Beside(Position + Vector3.UnitY * SkyMantaConfig.LeaveLureRiseBlocks, FacingDirection,
                Roll(SkyMantaConfig.CircleRadiusMinBlocks, SkyMantaConfig.CircleRadiusMaxBlocks));
        }

        var circle = _circle ??= MantaCircle.Beside(Position, FacingDirection,
            Roll(SkyMantaConfig.CircleRadiusMinBlocks, SkyMantaConfig.CircleRadiusMaxBlocks));
        _waveClock += deltaTime;
        var wave = SkyMantaConfig.CircleWaveBlocks * MathF.Sin(_waveClock * (MathF.Tau / SkyMantaConfig.CircleWaveSeconds));
        // Everybody of a group goes round at one rate, so an outer circle is flown faster
        var pace = _pace * circle.Radius / SkyMantaConfig.CircleRadiusMaxBlocks;
        FlyAlongNose(circle.Ahead(Position, SkyMantaConfig.CircleLeadRadians) + Vector3.UnitY * wave, pace, deltaTime, chunks);
    }

    /// <summary>Drawn by <paramref name="target"/>'s food but wary of them: it glides in slowly to a place well off them,
    /// hangs there with its nose weaving to either side of them, and shifts when they come too near or go.</summary>
    private void HoldWary(IMobTarget target, float deltaTime, ChunkManager chunks)
    {
        _beside = null;
        var feet = FeetOf(target);
        if (_wary is not { } spot
            || Across(spot - feet) is < SkyMantaConfig.WaryNearBlocks or > SkyMantaConfig.WaryFarBlocks)
        {
            spot = feet + DirectionFrom(feet) * SkyMantaConfig.WaryHoldBlocks + Vector3.UnitY * SkyMantaConfig.WaryRiseBlocks;
            // Up out of a hillside or a tree
            for (var n = 0; n < 4 && BoxSweep.IsColliding(spot, RoomFor(SkyMantaConfig.WingRoomBlocks), chunks); n++)
                spot.Y += SkyMantaConfig.WaryRiseBlocks;
            _wary = spot;
            _arrived = false;
        }
        _weaveClock += deltaTime;
        var weave = SkyMantaConfig.WaryWeaveRadians * MathF.Sin(_weaveClock * (MathF.Tau / SkyMantaConfig.WaryWeaveSeconds));
        GlideTo(spot, YawOf(target.Eye - Position) + weave, SkyMantaConfig.WaryPace, deltaTime, chunks);
    }

    /// <summary>Comes in to <paramref name="target"/> for the food and hovers low beside them, its nose to them, in reach to
    /// be fed (<see cref="MantaHover"/>).</summary>
    private void ComeHungry(IMobTarget target, float deltaTime, ChunkManager chunks)
    {
        _wary = null;
        HoverBeside(target, deltaTime, chunks);
    }

    private void HoverBeside(IMobTarget target, float deltaTime, ChunkManager chunks)
    {
        var feet = FeetOf(target);
        if ((_beside is not { } kept || !MantaHover.Serves(kept, feet)) && _besideRetry <= 0f)
        {
            _besideRetry = SkyMantaConfig.HoverRetrySeconds;
            var toward = Vector3.Transform(DirectionFrom(feet), Quaternion.CreateFromAxisAngle(Vector3.UnitY,
                _beside == null ? _mate * SkyMantaConfig.MateHoverRadians : 0f));
            // With no room beside them it waits over their head
            _beside = MantaHover.Find(feet, toward, SkyMantaConfig.HoverBesideBlocks, HalfExtents, chunks)
                      ?? feet + Vector3.UnitY * (SkyMantaConfig.HoverRiseBlocks + SkyMantaConfig.LeaveLureRiseBlocks);
            _arrived = false;
        }
        var spot = _beside ?? Position;
        if (Across(spot - Position) > SkyMantaConfig.ApproachBlocks) spot.Y += SkyMantaConfig.ApproachRiseBlocks;
        GlideTo(spot, YawOf(target.Eye - Position), SkyMantaConfig.HungryPace, deltaTime, chunks);
    }

    // A tamed one with nobody steering it: home from over the void, still where it stays or waits, down beside an owner who
    // calls it, or circling over them
    private void Keep(float deltaTime, ChunkManager chunks)
    {
        if (RideStart is { } start)
        {
            if (GroundUnder(TamingConfig.GlideDismountDropBlocks, chunks) != null || Vector3.Distance(Position, start.Center) < 1f)
                RideStart = null;
            else
            {
                GlideTo(start.Center, null, SkyMantaConfig.FollowMaxPace, deltaTime, chunks);
                return;
            }
        }

        if (Bond is not { Staying: false, Ridden: false } || _waitLeft > 0f || _owner is not { } owner)
        {
            HoldStation(deltaTime, chunks);
            return;
        }

        _station = null;
        if (Calls(owner)) _calledLeft = SkyMantaConfig.CalledSeconds;
        if (_calledLeft > 0f)
        {
            HoverBeside(owner, deltaTime, chunks);
            return;
        }
        _beside = null;
        CircleOver(owner, deltaTime, chunks);
    }

    private bool Calls(IMobTarget owner) => owner.IsSneaking || owner.HeldItem != 0
        && (Type.Tame?.Accepts(owner.HeldItem) == true || owner.HeldItem == ContentRegistry.RequireItem(MountItems.SaddleItem).Id);

    private void HoldStation(float deltaTime, ChunkManager chunks)
    {
        if (_station is not { } station)
        {
            // Where it comes to rest, not where it already is
            station = Position + Forward * (_speed * 0.7f);
            if (BoxSweep.IsColliding(station, RoomFor(SkyMantaConfig.TightRoomBlocks), chunks)) station = Position;
            _station = station;
            _arrived = false;
        }
        if (GroundUnder(SkyMantaConfig.StayGroundBlocks, chunks) is { } ground)
            station.Y = ground + SkyMantaConfig.HoverRiseBlocks;
        GlideTo(station, null, 1f, deltaTime, chunks);
    }

    private void CircleOver(IMobTarget owner, float deltaTime, ChunkManager chunks)
    {
        _arrived = false;
        var over = new MantaCircle(owner.Eye + Vector3.UnitY * SkyMantaConfig.FollowRiseBlocks, SkyMantaConfig.FollowRadiusBlocks);
        var away = Across(over.Center - Position);
        var goal = away > 2f * over.Radius ? over.Center : over.Ahead(Position, SkyMantaConfig.FollowLeadRadians);
        var pace = MathUtils.Lerp(1f, SkyMantaConfig.FollowMaxPace,
            MathUtils.Clamp01((away - over.Radius * 1.5f) / (SkyMantaConfig.FollowFarBlocks - over.Radius * 1.5f)));
        // Up over a slope or a cliff in its way
        if (GroundUnder(SkyMantaConfig.FollowClearanceBlocks, chunks) is { } ground)
            goal.Y = MathF.Max(goal.Y, ground + SkyMantaConfig.FollowClearanceBlocks + SkyMantaConfig.HoverRiseBlocks);
        if (ClearAhead(Facing, SkyMantaConfig.LookBlocks, SkyMantaConfig.WingRoomBlocks, chunks) < SkyMantaConfig.LookBlocks * 0.5f)
            goal.Y = MathF.Max(goal.Y, Position.Y + SkyMantaConfig.FollowClearanceBlocks);
        FlyAlongNose(goal, pace, deltaTime, chunks);
    }

    // One frame to a place to hover at, where it holds still with its nose coming round to a heading (null: as it is)
    private void GlideTo(Vector3 spot, float? watch, float pace, float deltaTime, ChunkManager chunks)
    {
        var to = spot - Position;
        if (to.Y > SkyMantaConfig.HoverClimbSpeed && IsRoofed(to.Y, chunks))
        {
            // Under an island: out from below it first
            var outward = Across(to) > 1f ? new Vector3(-to.X, 0f, -to.Z) / Across(to) : Forward;
            FlyAlongNose(Position + outward * SkyMantaConfig.CircleRadiusMinBlocks + Vector3.UnitY * to.Y, pace, deltaTime, chunks);
            return;
        }

        var distance = Across(to);
        _arrived = distance <= (_arrived ? SkyMantaConfig.DriftBlocks : SkyMantaConfig.ArriveBlocks);
        if (_arrived)
        {
            Turn(watch ?? Facing, deltaTime);
            Advance(0f, to.Y, SkyMantaConfig.HoverClimbSpeed, deltaTime, chunks);
            return;
        }

        var look = MathF.Min(SkyMantaConfig.LookBlocks, distance);
        var wings = distance > SkyMantaConfig.TightBlocks ? SkyMantaConfig.WingRoomBlocks : SkyMantaConfig.TightRoomBlocks;
        var yaw = ClearYaw(YawOf(to), look, wings, chunks)
                  ?? ClearYaw(YawOf(to), look, SkyMantaConfig.TightRoomBlocks, chunks) ?? YawOf(to);
        Turn(yaw, deltaTime);
        var room = MathF.Max(SkyMantaConfig.TightPace, ClearAhead(Facing, look, wings, chunks) / look);
        var ahead = MathF.Max(0f, MathF.Cos(yaw - Facing)) * MathF.Min(1f, distance / SkyMantaConfig.BrakeBlocks);
        // Right up against something it rises over it
        var rise = BoxSweep.IsColliding(Position + Forward * 0.5f, HalfExtents, chunks) ? SkyMantaConfig.ApproachRiseBlocks : to.Y;
        Advance(SkyMantaConfig.CruiseSpeed * pace * room * ahead, rise, SkyMantaConfig.HoverClimbSpeed, deltaTime, chunks);
    }

    private static Vector3 FeetOf(IMobTarget target) => target.Eye - Vector3.UnitY * Camera.EyeHeight;

    private static float Across(Vector3 way) => new Vector2(way.X, way.Z).Length();

    // The level direction from a point to it
    private Vector3 DirectionFrom(Vector3 point) => (Position - point).NormalizeHorizontalOr(-Forward);

    private Vector3 RoomFor(float wings) => HalfExtents + new Vector3(wings, 0f, wings);

    private float? GroundUnder(float within, ChunkManager chunks)
    {
        var bottom = Position.Y - HalfExtents.Y;
        return FlightSteering.GroundBelow(chunks, Position, bottom, within) is { } gap ? bottom - gap : null;
    }

    private bool IsRoofed(float rise, ChunkManager chunks)
    {
        for (var up = 1f; up <= rise; up += 1f)
            if (BoxSweep.IsColliding(Position + Vector3.UnitY * up, HalfExtents, chunks)) return true;
        return false;
    }

    // One frame toward a goal: the nose comes round to it at a limited rate, and the body goes where the nose points, never
    // sideways. The shared flight (RiggedMob.Fly) turns the nose and the velocity each on its own, which a body this long
    // shows as sliding.
    private void FlyAlongNose(Vector3 goal, float pace, float deltaTime, ChunkManager chunks)
    {
        const float look = SkyMantaConfig.LookBlocks, wings = SkyMantaConfig.WingRoomBlocks;
        var to = goal - Position;
        Turn(ClearYaw(YawOf(to), look, wings, chunks) ?? YawOf(to), deltaTime);
        // Slower the less room it has ahead
        Advance(SkyMantaConfig.CruiseSpeed * pace * ClearAhead(Facing, look, wings, chunks) / look, to.Y,
            SkyMantaConfig.VerticalSpeed * MathF.Max(1f, pace), deltaTime, chunks);
    }

    private void Turn(float yaw, float deltaTime)
    {
        var error = MathF.IEEERemainder(yaw - Facing, MathF.Tau);
        var turn = Math.Clamp(error * SkyMantaConfig.TurnGain, -SkyMantaConfig.MaxTurnRate, SkyMantaConfig.MaxTurnRate);
        _turnRate = MathUtils.Damp(_turnRate, turn, SkyMantaConfig.TurnEaseRate, deltaTime);
        Facing += _turnRate * MathF.Min(MoveFactor, 1f) * deltaTime;
    }

    // Along the nose at a speed, and up or down toward a height rise blocks off. With something solid right in front it stops
    // and turns on the spot.
    private void Advance(float speed, float rise, float climbSpeed, float deltaTime, ChunkManager chunks)
    {
        var climb = Math.Clamp(rise * MobConfig.MobFlightAltitudeGain, -climbSpeed, climbSpeed);
        _climb = MathUtils.Damp(_climb, climb * MoveFactor, SkyMantaConfig.Acceleration, deltaTime);
        _speed = MathUtils.Damp(_speed, speed * MoveFactor, SkyMantaConfig.Acceleration, deltaTime);
        if (BoxSweep.IsColliding(Position + Forward * MathF.Max(_speed * deltaTime, 0.1f), HalfExtents, chunks)) _speed = 0f;
        Rush(Forward * _speed + Vector3.UnitY * _climb, deltaTime, chunks);
    }

    // The wanted heading, or the nearest one to either side whose way is clear as far as it looks, or null
    private float? ClearYaw(float wanted, float look, float wings, ChunkManager chunks)
    {
        if (IsClear(wanted)) return wanted;
        // The side its nose is already on first, so it does not waver between the two
        var side = MathF.IEEERemainder(Facing - wanted, MathF.Tau) >= 0f ? 1f : -1f;
        for (var off = 1; off <= DetourSteps; off++)
        {
            var turned = off * (MathF.PI / DetourSteps);
            if (IsClear(wanted + side * turned)) return wanted + side * turned;
            if (IsClear(wanted - side * turned)) return wanted - side * turned;
        }
        return null;

        bool IsClear(float yaw) => ClearAhead(yaw, look, wings, chunks) >= look;
    }

    private const int DetourSteps = 8;

    // How far the way along a heading is free, up to look, with that much room for its wings
    private float ClearAhead(float yaw, float look, float wings, ChunkManager chunks)
    {
        var ahead = new Vector3(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        var room = RoomFor(wings);
        for (var at = SkyMantaConfig.LookStepBlocks; at <= look; at += SkyMantaConfig.LookStepBlocks)
            if (BoxSweep.IsColliding(Position + ahead * at, room, chunks))
                return at - SkyMantaConfig.LookStepBlocks;
        return look;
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
        // Never near somebody: only on its circle
        if (_rollIn > 0f || _circle == null || IsLeaving || Animation.IsActionPlaying) return;
        _rollIn = Roll(SkyMantaConfig.RollMinSeconds, SkyMantaConfig.RollMaxSeconds);
        StartAttack();
    }

    private void SetGliding(bool gliding)
    {
        if (gliding == _gliding) return;
        _gliding = gliding;
        ApplyGait();
    }

    private void ApplyGait() => Animation.SetGait(EntityAnimator.IdleClip, _gliding ? GlideClip : EntityAnimator.FlyClip,
        _fastGait ? SkyMantaConfig.FastGaitSpeed : SkyMantaConfig.CruiseSpeed, SkyMantaConfig.GaitBlendSeconds);

    /// <inheritdoc />
    public override byte Posture => _gliding ? GlidingBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture)
    {
        // Under a rider its wings go by how it flies, on every side alike (TickWings)
        if (!IsDriven) SetGliding((posture & GlidingBit) != 0);
    }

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
        var bank = IsDriven
            ? Math.Clamp(-turned / deltaTime * SkyMantaConfig.RideBankPerTurnRate, -SkyMantaConfig.MaxBankRadians, SkyMantaConfig.MaxBankRadians)
            : BankOf(turned / deltaTime);
        _turnBank = MathUtils.Damp(_turnBank, level ? 0f : bank, SkyMantaConfig.BankRate, deltaTime);
        // The nose points up its climb as it points along its way, and stays level when it rises on the spot
        var across = Across(Velocity);
        TickWings(across, deltaTime);
        var pitch = across > 0.5f
            ? Math.Clamp(MathF.Atan2(Velocity.Y, across) * MathF.Min(1f, across / SkyMantaConfig.CruiseSpeed),
                -SkyMantaConfig.MaxPitchRadians, SkyMantaConfig.MaxPitchRadians)
            : 0f;
        _climbPitch = MathUtils.Damp(_climbPitch, level ? 0f : pitch, SkyMantaConfig.BankRate, deltaTime);
    }

    // Its wingbeats keep their weight at a rider's speed, and under one it beats them to climb and gather speed and holds
    // them out in fast level flight. Read off its motion, so every side shows the same.
    private void TickWings(float across, float deltaTime)
    {
        var fast = across > (_fastGait ? SkyMantaConfig.FastGaitFall : SkyMantaConfig.FastGait);
        if (fast != _fastGait)
        {
            _fastGait = fast;
            ApplyGait();
        }
        if (!IsDriven || IsDying) return;
        _gaitLeft -= deltaTime;
        if (across < SkyMantaConfig.RideGlideSpeed || Velocity.Y > SkyMantaConfig.RideBeatClimb) SetGliding(false);
        else if (_gaitLeft <= 0f)
        {
            SetGliding(!_gliding);
            _gaitLeft = _gliding ? Roll(SkyMantaConfig.GlideMinSeconds, SkyMantaConfig.GlideMaxSeconds) : SkyMantaConfig.RideBeatSeconds;
        }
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
