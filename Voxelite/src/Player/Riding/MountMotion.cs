using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;

namespace VoxelEngine.Player.Riding;

/// <summary>What a rider asks of its mount this frame: the steer along and across its look (each -1..1), the look
/// itself (unit; a flyer follows its pitch), the up, down and jump keys, and a walker's sprint.</summary>
public readonly record struct RideInput(float Forward, float Strafe, Vector3 Look, bool Up, bool Down, bool Jump,
    bool Sprint = false);

/// <summary>
/// A ridden mount's motion, GL-free, the one rule the rider's own side runs (singleplayer, a client's prediction): the
/// mount and its rider move as one body, a box as wide as the mount (never narrower than the player) from the mount's
/// feet to the top of the rider's head, swept through the cells. A walker (<see cref="MountKind.Ground"/>) is steered
/// along the look, falls, jumps, steps up to <see cref="MountSpec.StepUp"/> and floats slowly with its back under the
/// surface; a flyer follows the look's pitch, climbs and dives on the keys, hovers when let go and sinks back under its
/// ceiling (<see cref="MountSpec.CeilingBlocks"/> over the ground below it). Its stamina (<see cref="MountStamina"/>)
/// pays for a walker's sprint (up to <see cref="MountSpec.Speed"/> from its <see cref="MountSpec.WalkSpeed"/>) and jumps
/// and a flyer's climb; an exhausted walker walks and never jumps, an exhausted flyer cannot rise and sinks gently
/// (<see cref="TamingConfig.ExhaustedSinkSpeed"/>) until it lands or recovers, its rider still in the saddle. A flyer that
/// glides (<see cref="MountSpec.Glides"/>) goes only where its nose points, which comes round to the look at a limited
/// rate, gathers and loses speed slowly, and never lands: it keeps a wing's room over the ground. The rider's eye is the seat's height over
/// the feet plus a seated player's eye over the hips (<see cref="EyeOverFeet"/>), so the server derives the mount from
/// the rider's reported eye (<see cref="MountMoveRules"/>). Main thread only.
/// </summary>
public sealed class MountMotion
{
    // A walker strafes and backs up slower than it goes forward
    private const float StrafeShare = 0.5f;
    private const float BackShare = 0.4f;
    // A flyer's hover lets the velocity bleed away this fast when no key is held
    private const float HoverDampRate = 3f;
    // How far down a flyer looks for the ground its ceiling stands on, beyond the ceiling itself
    private const float GroundScanExtraBlocks = 8f;
    // A flyer settles on the ground when it is let down within this of it
    private const float LandingBlocks = 0.08f;
    private const float FallCap = 40f;
    // The lift a wedged mount is freed in
    private const float UnwedgeStep = 0.05f;

    private readonly MountSpec _spec;
    private readonly float _halfWidth;
    private readonly float _bodyHeight;
    private Vector3 _velocity;
    // A glider's speed along its nose and how fast its nose comes round (radians a second)
    private float _glide;
    private float _turning;
    private float _rushLeft;

    /// <param name="spec">The mount's ridden numbers.</param>
    /// <param name="halfWidth">The mount's own half width, in blocks.</param>
    /// <param name="bodyHeight">The mount's own height, in blocks.</param>
    /// <param name="feet">Where its feet stand.</param>
    /// <param name="facing">Which way it faces (<see cref="Entities.Mob.Facing"/>).</param>
    public MountMotion(MountSpec spec, float halfWidth, float bodyHeight, Vector3 feet, float facing)
    {
        _spec = spec;
        _halfWidth = halfWidth;
        _bodyHeight = bodyHeight;
        Feet = feet;
        Facing = facing;
    }

    /// <summary>The mount's feet.</summary>
    public Vector3 Feet { get; private set; }

    /// <summary>The way the mount faces: toward its motion, kept while it stands.</summary>
    public float Facing { get; private set; }

    /// <summary>Its velocity, blocks a second.</summary>
    public Vector3 Velocity => _velocity;

    /// <summary>Whether it stands on the ground (a flyer only once it settled there).</summary>
    public bool Grounded { get; private set; } = true;

    /// <summary>Whether a walker swims.</summary>
    public bool InWater { get; private set; }

    /// <summary>Whether a walker sprinted this frame (its stamina paying for it).</summary>
    public bool Sprinting { get; private set; }

    /// <summary>The center of the mount's own body, where the mob stands.</summary>
    public Vector3 BodyCenter => Feet + new Vector3(0f, _bodyHeight * 0.5f, 0f);

    /// <summary>The rider's eye.</summary>
    public Vector3 Eye => Feet + new Vector3(0f, EyeOverFeet(_spec), 0f);

    /// <summary>How high a rider's eye sits over the feet of a mount of <paramref name="spec"/>: the seat, then a
    /// player's eye over its hips.</summary>
    public static float EyeOverFeet(MountSpec spec) => spec.Seat.Y + Camera.EyeHeight - PlayerRig.HipY;

    /// <summary>
    /// The eye of the rider of <paramref name="seat"/> on a mount of <paramref name="spec"/> standing at
    /// <paramref name="feet"/> and facing <paramref name="facing"/>: the front rider's eye is straight over the feet
    /// (<see cref="EyeOverFeet"/>, which the ride and the server's judge share), and each seat behind sits where its saddle
    /// is from the front one, turned with the mount.
    /// </summary>
    public static Vector3 SeatEye(MountSpec spec, int seat, Vector3 feet, float facing)
    {
        var eye = feet + new Vector3(0f, EyeOverFeet(spec), 0f);
        if (seat <= 0 || seat >= spec.SeatCount) return eye;
        var offset = spec.Seats[seat] - spec.Seat;
        return eye + new Vector3(0f, offset.Y, 0f)
               + Vector3.Transform(offset with { Y = 0f }, Matrix4x4.CreateRotationY(facing));
    }

    /// <summary>The swept box's half extents, for a mount of <paramref name="halfWidth"/> and <paramref name="spec"/>.</summary>
    public static Vector3 HalfExtentsOf(MountSpec spec, float halfWidth)
    {
        var half = MathF.Max(halfWidth, PlayerPhysics.PlayerRadius);
        return new Vector3(half, (spec.Seat.Y + TamingConfig.RiderAboveSeat) * 0.5f, half);
    }

    /// <summary>The swept box's center for feet at <paramref name="feet"/>.</summary>
    public static Vector3 BoxCenterOf(MountSpec spec, Vector3 feet) =>
        feet + new Vector3(0f, (spec.Seat.Y + TamingConfig.RiderAboveSeat) * 0.5f, 0f);

    /// <summary>Puts the mount at <paramref name="feet"/> (a server's correction of its rider), at rest.</summary>
    public void Place(Vector3 feet)
    {
        Feet = feet;
        _velocity = Vector3.Zero;
        _glide = _turning = 0f;
    }

    /// <summary>
    /// Where a mount of <paramref name="spec"/> with the box <paramref name="half"/> stands free: its
    /// <paramref name="feet"/> when the ridden box is clear there, else the lowest height up to
    /// <see cref="TamingConfig.UnwedgeBlocks"/> above them where it is (a camel that stood beside a ledge its own body
    /// cleared but its rider's does not) or, for a flyer, the highest as far below them, else <paramref name="feet"/> again. The ride and the server's judge share it.
    /// </summary>
    public static Vector3 Unwedged(MountSpec spec, Vector3 half, Vector3 feet, ChunkManager chunks)
    {
        if (!BoxSweep.IsColliding(BoxCenterOf(spec, feet), half, chunks)) return feet;
        for (var lift = UnwedgeStep; lift <= TamingConfig.UnwedgeBlocks; lift += UnwedgeStep)
        {
            var up = feet + new Vector3(0f, lift, 0f);
            if (!BoxSweep.IsColliding(BoxCenterOf(spec, up), half, chunks)) return up;
        }
        // A flyer under a branch or an overhang ducks out below it
        for (var drop = UnwedgeStep; spec.Flies && drop <= TamingConfig.UnwedgeBlocks; drop += UnwedgeStep)
        {
            var down = feet - new Vector3(0f, drop, 0f);
            if (!BoxSweep.IsColliding(BoxCenterOf(spec, down), half, chunks)) return down;
        }
        return feet;
    }

    /// <summary>Sends a walker straight ahead at its <see cref="MountSpec.Speed"/> for <paramref name="seconds"/>, whatever
    /// its rider steers: a ram. False, and nothing, in the air or in water.</summary>
    public bool Rush(float seconds)
    {
        if (!Grounded || InWater || _spec.Flies) return false;
        _rushLeft = seconds;
        return true;
    }

    /// <summary>One frame of the ride, paid from <paramref name="stamina"/> (null: a mount that never tires).</summary>
    public void Step(in RideInput input, float deltaTime, ChunkManager chunks, MountStamina? stamina = null)
    {
        if (deltaTime <= 0f) return;
        Feet = Unwedged(_spec, HalfExtentsOf(_spec, _halfWidth), Feet, chunks);
        _rushLeft = MathF.Max(0f, _rushLeft - deltaTime);
        var effort = _spec.Glides ? StepGlide(input, deltaTime, chunks, stamina)
            : _spec.Flies ? StepFlight(input, deltaTime, chunks, stamina)
            : StepGround(input, deltaTime, chunks, stamina);
        stamina?.Tick(deltaTime, effort);
        // A glider's nose leads its way, never the other way round
        if (!_spec.Glides) Facing = FacingAfter(Facing, new Vector2(_velocity.X, _velocity.Z),
            input.Forward < 0f && _rushLeft <= 0f);
    }

    /// <summary>
    /// The way a mount faces after a frame of moving at <paramref name="horizontal"/> velocity: along its motion while
    /// it moves (away from it when <paramref name="backing"/>), otherwise as it was.
    /// </summary>
    public static float FacingAfter(float facing, Vector2 horizontal, bool backing)
    {
        if (horizontal.LengthSquared() < 0.25f) return facing;
        var heading = backing ? -horizontal : horizontal;
        return MathF.Atan2(-heading.X, -heading.Y);
    }

    private MountEffort StepGround(in RideInput input, float deltaTime, ChunkManager chunks, MountStamina? stamina)
    {
        var half = HalfExtentsOf(_spec, _halfWidth);
        InWater = Submersion(chunks) > FloatDepth.Of(_bodyHeight) * 0.5f;
        // In a ram it goes where its nose points
        var rushing = _rushLeft > 0f && !InWater;
        var backing = input.Forward < 0f && !rushing;
        var wish = rushing ? Nose : Steer(input, flat: true);
        // A sprint runs forward on dry ground, on a mount that has a pace above its walk and the breath for it
        Sprinting = rushing || (input.Sprint && input.Forward > 0f && !InWater && _spec.WalkSpeed < _spec.Speed
                    && stamina?.CanSprint != false);
        var pace = Sprinting ? _spec.Speed : _spec.WalkSpeed;
        // A thick fluid (lava, oil: flow.swimSpeed) drags a mount as it drags a body on foot, wading or swimming
        var speed = pace * (backing ? BackShare : 1f) * (InWater ? _spec.SwimFactor : 1f) * FluidDrag(chunks);
        var target = wish * speed;
        var rate = TamingConfig.GroundAccelRate * deltaTime;
        _velocity.X = MathUtils.Lerp(_velocity.X, target.X, MathF.Min(1f, rate));
        _velocity.Z = MathUtils.Lerp(_velocity.Z, target.Z, MathF.Min(1f, rate));

        if (InWater)
        {
            // Afloat its belly is in the water: it drifts toward the float depth, a little up with Space
            var depth = Submersion(chunks);
            var want = Math.Clamp((depth - FloatDepth.Of(_bodyHeight)) * 3f,
                -TamingConfig.SwimDriftSpeed, TamingConfig.SwimDriftSpeed);
            if (input.Jump) want = MathF.Max(want, TamingConfig.SwimDriftSpeed * 0.5f);
            _velocity.Y = MathUtils.Damp(_velocity.Y, want, 4f, deltaTime);
        }
        else if (Grounded && input.Jump && _spec.JumpSpeed > 0f && stamina?.TryJump() != false)
            _velocity.Y = _spec.JumpSpeed;
        else
            _velocity.Y = MathF.Max(-FallCap, _velocity.Y - TamingConfig.Gravity * deltaTime);

        var start = BoxCenterOf(_spec, Feet);
        var movement = _velocity * deltaTime;
        var end = BoxSweep.MoveBody(start, movement, half, chunks, out var hitX, out var hitZ, out var hitY);
        // A wall in the way: try the same step from up to a step higher, and keep it if it got further
        if ((hitX || hitZ) && (Grounded || InWater) && _spec.StepUp > 0f)
        {
            var lifted = BoxSweep.MoveOnAxis(start, _spec.StepUp, 1, half, chunks, out _);
            var stepped = BoxSweep.MoveBody(lifted, movement with { Y = 0f }, half, chunks, out var sx, out var sz, out _);
            if (Horizontal(stepped - start) > Horizontal(end - start) + 1e-3f)
            {
                end = stepped;
                hitX = sx;
                hitZ = sz;
                hitY = false;
                _velocity.Y = MathF.Max(_velocity.Y, 0f);
            }
        }
        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;
        Grounded = hitY && movement.Y <= 0f;
        if (hitY) _velocity.Y = 0f;
        Feet = end - new Vector3(0f, half.Y, 0f);
        if (Sprinting) return MountEffort.Sprinting;
        return Grounded && !InWater ? MountEffort.Resting : MountEffort.Moving;
    }

    private MountEffort StepFlight(in RideInput input, float deltaTime, ChunkManager chunks, MountStamina? stamina)
    {
        Sprinting = false;
        var half = HalfExtentsOf(_spec, _halfWidth);
        var wish = Steer(input, flat: false) * _spec.Speed;
        if (input.Up) wish.Y += _spec.ClimbSpeed;
        if (input.Down) wish.Y -= _spec.ClimbSpeed;
        wish.Y = Math.Clamp(wish.Y, -_spec.ClimbSpeed, _spec.ClimbSpeed);
        var winded = stamina?.CanSprint == false;
        // Settled on the ground it stays there until it is asked along, or up while it has the breath to rise
        if (Grounded && (!input.Up || winded) && (wish with { Y = MathF.Max(0f, wish.Y) }).LengthSquared() < 1e-4f)
        {
            _velocity = Vector3.Zero;
            return MountEffort.Resting;
        }

        // Out of breath it cannot rise and sinks gently, faster only when its rider dives
        if (winded) wish.Y = MathF.Min(wish.Y, -TamingConfig.ExhaustedSinkSpeed);
        var climbing = wish.Y > 1e-3f;
        // Over its ceiling it may not climb, and it sinks back down
        if (IsOverCeiling(_spec, Feet, 0f, chunks))
            wish.Y = MathF.Min(wish.Y, -TamingConfig.CeilingSinkSpeed);
        var rate = MathF.Min(1f, (wish.LengthSquared() > 1e-4f ? TamingConfig.FlightAccelRate : HoverDampRate) * deltaTime);
        _velocity = Vector3.Lerp(_velocity, wish, rate);
        // Out of breath its climb stalls at once: it never coasts upward
        if (winded) _velocity.Y = MathF.Min(_velocity.Y, 0f);

        var start = BoxCenterOf(_spec, Feet);
        var end = BoxSweep.MoveBody(start, _velocity * deltaTime, half, chunks, out var hitX, out var hitZ, out var hitY);
        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;
        var landed = hitY && _velocity.Y <= 0f;
        if (hitY) _velocity.Y = 0f;
        Feet = end - new Vector3(0f, half.Y, 0f);
        Grounded = landed || ((input.Down || winded) && HeightOverGround(chunks) <= LandingBlocks);
        if (Grounded) return MountEffort.Resting;
        return climbing && wish.Y > 1e-3f ? MountEffort.Climbing : MountEffort.Moving;
    }

    // A glider's frame: the look turns its nose, the nose carries the body, and the keys and the look's pitch lift it
    private MountEffort StepGlide(in RideInput input, float deltaTime, ChunkManager chunks, MountStamina? stamina)
    {
        Sprinting = false;
        Grounded = false;
        // S only slows it down: it cannot fly backward
        var steer = Steer(input with { Forward = MathF.Max(0f, input.Forward) }, flat: true);
        var thrust = steer.Length();
        var off = thrust > 0.01f ? MathF.IEEERemainder(MathF.Atan2(-steer.X, -steer.Z) - Facing, MathF.Tau) : 0f;
        _turning = MathUtils.Damp(_turning, Math.Clamp(off * TamingConfig.GlideTurnGain, -_spec.TurnRate, _spec.TurnRate),
            TamingConfig.GlideTurnEaseRate, deltaTime);
        Facing += _turning * deltaTime;

        var level = new Vector2(input.Look.X, input.Look.Z).Length();
        var pace = _spec.Speed * thrust * level
                   * MathUtils.Lerp(TamingConfig.GlideTurnPace, 1f, MathF.Max(0f, MathF.Cos(off)));
        _glide = MathUtils.Damp(_glide, pace, input.Forward < 0f ? TamingConfig.GlideBrakeRate
            : pace > _glide ? TamingConfig.GlideAccelRate : TamingConfig.GlideCoastRate, deltaTime);

        var climb = input.Forward > 0f && MathF.Abs(input.Look.Y) > TamingConfig.GlideLevelLook ? input.Look.Y * _spec.Speed : 0f;
        if (input.Up) climb += _spec.ClimbSpeed;
        if (input.Down) climb -= _spec.ClimbSpeed;
        climb = Math.Clamp(climb, -_spec.ClimbSpeed, _spec.ClimbSpeed);
        var winded = stamina?.CanSprint == false;
        if (winded) climb = MathF.Min(climb, -TamingConfig.ExhaustedSinkSpeed);
        if (IsOverCeiling(_spec, Feet, 0f, chunks)) climb = MathF.Min(climb, -TamingConfig.CeilingSinkSpeed);
        var climbing = climb > 1e-3f;
        var lift = GroundLift(chunks);
        _velocity.Y = MathUtils.Damp(_velocity.Y, lift > 0f ? MathF.Max(climb, lift) : climb, TamingConfig.GlideClimbRate, deltaTime);
        if (winded && lift <= 0f) _velocity.Y = MathF.Min(_velocity.Y, 0f);

        var nose = Nose;
        _velocity = new Vector3(nose.X * _glide, _velocity.Y, nose.Z * _glide);
        var half = HalfExtentsOf(_spec, _halfWidth);
        var end = BoxSweep.MoveBody(BoxCenterOf(_spec, Feet), _velocity * deltaTime, half, chunks, out var hitX, out var hitZ, out var hitY);
        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;
        if (hitY) _velocity.Y = 0f;
        // Against a cliff it scrapes along instead of ramming it, and picks up speed again once it is past
        if (hitX || hitZ) _glide = MathF.Min(_glide, TamingConfig.GlideScrapeSpeed);
        Feet = end - new Vector3(0f, half.Y, 0f);
        if (climbing) return MountEffort.Climbing;
        return _glide < TamingConfig.GlideRestSpeed ? MountEffort.Resting : MountEffort.Moving;
    }

    private Vector3 Nose => new(-MathF.Sin(Facing), 0f, -MathF.Cos(Facing));

    // How fast a glider rises to keep its room over the ground under it and just ahead (0: it has it). A wall ahead is no
    // ground: that it has to climb by itself.
    private float GroundLift(ChunkManager chunks)
    {
        const float step = 1.5f;
        var room = HeightOverGround(Feet, 0f, chunks);
        var ahead = HeightOverGround(Feet + Nose * TamingConfig.GlideLookAheadBlocks + new Vector3(0f, step, 0f), 0f, chunks) - step;
        if (ahead > -step) room = MathF.Min(room, ahead);
        return room < TamingConfig.GlideClearanceBlocks
            ? MathF.Min((TamingConfig.GlideClearanceBlocks - room) * 3f, _spec.ClimbSpeed)
            : 0f;
    }

    // The steer in the world: along the look (flattened for a walker) and across it
    private static Vector3 Steer(in RideInput input, bool flat)
    {
        var look = flat ? new Vector3(input.Look.X, 0f, input.Look.Z) : input.Look;
        if (look.LengthSquared() < 1e-6f) return Vector3.Zero;
        look = Vector3.Normalize(look);
        var flatLook = new Vector3(input.Look.X, 0f, input.Look.Z);
        var right = flatLook.LengthSquared() > 1e-6f
            ? Vector3.Normalize(Vector3.Cross(Vector3.Normalize(flatLook), Vector3.UnitY))
            : Vector3.UnitX;
        var wish = look * input.Forward + right * input.Strafe * StrafeShare;
        return wish.LengthSquared() > 1f ? Vector3.Normalize(wish) : wish;
    }

    // How deep the mount's feet are under the highest fluid surface over its middle, in blocks (0 dry)
    private float Submersion(ChunkManager chunks)
    {
        var (x, y, z) = Feet.BlockCell();
        var top = float.NegativeInfinity;
        for (var dy = 0; dy <= (int)MathF.Ceiling(_bodyHeight); dy++)
            top = MathF.Max(top, chunks.GetFluidSurfaceGlobal(x, y + dy, z));
        return MathF.Max(0f, top - Feet.Y);
    }

    // The slowest swim speed of the fluids the mount's middle column stands in (BlockType.SwimSpeedOf), 1 out of any
    private float FluidDrag(ChunkManager chunks)
    {
        var (x, y, z) = Feet.BlockCell();
        var drag = 1f;
        for (var dy = 0; dy <= (int)MathF.Ceiling(_bodyHeight); dy++)
            if (chunks.TryGetCell(x, y + dy, z, out var id, out _))
                drag = MathF.Min(drag, BlockType.SwimSpeedOf(id));
        return drag;
    }

    /// <summary>How high <paramref name="feet"/> stand over the first solid or fluid cell below them (a flyer's ceiling
    /// stands on water too), in blocks, looking down past <paramref name="ceiling"/>; infinity when none is found that far
    /// (open sky, an unloaded column). Without <paramref name="clouds"/> the soft cloud blocks are no ground.</summary>
    private static float HeightOverGround(Vector3 feet, float ceiling, ChunkManager chunks, bool clouds = true)
    {
        var (x, y, z) = feet.BlockCell();
        var reach = (int)MathF.Ceiling(ceiling + GroundScanExtraBlocks);
        for (var dy = 0; dy <= reach; dy++)
        {
            if (!chunks.TryGetCell(x, y - dy, z, out var id, out _)) return float.PositiveInfinity;
            if ((BlockType.IsSolid(id) || BlockType.IsFluid(id)) && (clouds || !BlockType.SoftLandingAt(id))) return feet.Y - (y - dy + 1);
        }
        return float.PositiveInfinity;
    }

    private float HeightOverGround(ChunkManager chunks) => HeightOverGround(Feet, _spec.CeilingBlocks, chunks);

    /// <summary>Whether a flyer of <paramref name="spec"/> with its feet at <paramref name="feet"/> is more than
    /// <paramref name="slack"/> over its ceiling. One with an open sky (<see cref="MountSpec.OpenSky"/>) has none from
    /// <see cref="TamingConfig.OpenSkyY"/> up, and under that the clouds are no ground to start over from.</summary>
    public static bool IsOverCeiling(MountSpec spec, Vector3 feet, float slack, ChunkManager chunks) =>
        !(spec.OpenSky && feet.Y >= TamingConfig.OpenSkyY)
        && HeightOverGround(feet, spec.CeilingBlocks, chunks, clouds: !spec.OpenSky) > spec.CeilingBlocks + slack;

    private static float Horizontal(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
}
