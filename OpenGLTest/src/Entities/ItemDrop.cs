using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Particles;

namespace VoxelEngine.Entities;

/// <summary>
    /// A collectable left behind by mining: usually a block, sometimes a pure item (see
    /// <see cref="Item"/>). A drop pops out where the block was, falls under
/// gravity and rests on the terrain, spinning and breathing in scale, until the player comes
/// close enough — then it accelerates toward them and is collected on contact. Once latched
/// onto the player it flies straight and ignores terrain.
/// </summary>
public class ItemDrop
{
    /// <summary>Edge length of the floating cube, in blocks.</summary>
    public const float Size = 0.35f / 1.5f;

    /// <summary>Item sprites render larger than block cubes so they read at a distance.</summary>
    private const float ItemSizeMultiplier = 1.5f;

    /// <summary>Half the edge length; the drop collides as a cube this far from its center.</summary>
    internal const float HalfExtent = Size * 0.5f;

    private const float SpinRadiansPerSecond = 1.5f;

    // Gentle breathing, as a fraction of Size, over PulsePeriod seconds
    private const float PulseAmount = 0.08f;
    private const float PulsePeriod = 1.4f;

    // Speeds in blocks/s. The drop eases from a drift into a fast whip, so
    // being pulled in reads as deliberate rather than instant.
    private const float DriftSpeed = 2f;
    private const float SuckSpeed = 18f;
    private const float RampSeconds = 0.175f;

    // Close enough to count as collected, so a drop never hovers just short of the target
    private const float CollectDistance = 0.2f;

    // Idle physics (before the drop latches onto the player): gravity, ground friction and a
    // landing bounce so drops hop once or twice instead of stopping dead
    // A landing at or above BounceMinImpact hops back up at BounceDamping of the impact; each hop
    // is smaller, so a drop dies off under the minimum after one or two and settles
    private const float BounceDamping = 0.5f;
    private const float BounceMinImpact = 1f;

    // How hard a flow accelerates a floating drop, in blocks/s^2; against BodyMotion.WaterFriction the
    // drift settles at roughly FlowPushAccel / BodyMotion.WaterFriction blocks/s
    private const float FlowPushAccel = 4f;

    // A drop chasing a player faster than SuckSpeed is collected anyway rather than trailing
    // them forever
    private const float MaxAttractSeconds = 1.5f;

    // Grace period before a fresh drop can be pulled in. Without it a block mined at arm's
    // length is collected the same instant it appears and its spin is never seen.
    private const float PickupDelaySeconds = 0.4f;

    /// <summary>Block or item id this drop collects as (see <see cref="ItemRegistry.IsItem"/>).</summary>
    public ushort BlockId { get; private set; }

    /// <summary>The inventory a player threw this drop out of, or null: whom <see cref="Simulation.HotMetalQuench"/> credits.</summary>
    internal UI.InventoryPanel.Inventory? ThrownFrom { get; set; }

    /// <summary>Water took the heat out of this hot metal: the whole pile is <paramref name="coldId"/> from here on, where it
    /// lies and as it moves.</summary>
    internal void CoolInto(ushort coldId) => BlockId = coldId;

    /// <summary>
    /// How many of <see cref="BlockId"/> this one drop carries: a pile. A throw or a spill of several of one item spawns
    /// one pile, nearby drops of the same id merge into one (<see cref="Simulation.DropManager.MergeAndExpire"/>), and it
    /// collects as that many. Always 1 for a drop with an <see cref="Instance"/>.
    /// </summary>
    public int Count { get; internal set; } = 1;

    // The pile sizes at which a drop shows one more copy: a single, a pair, a few, a handful, a heap (never more)
    private static readonly int[] PileCopySteps = [1, 2, 3, 8, 32];

    /// <summary>How many copies a pile of <paramref name="count"/> draws: more the more it holds, at most a handful,
    /// and the same every frame for one count.</summary>
    public static int PileCopies(int count)
    {
        var copies = 1;
        while (copies < PileCopySteps.Length && count >= PileCopySteps[copies]) copies++;
        return copies;
    }

    /// <summary>Whether this drop may take part in a merge: a plain stackable lying loose, not one with its own
    /// instance data, stuck in something or already flying to a collector.</summary>
    internal bool CanMerge => Instance == null && !IsStuck && Host == null && !_attracted;

    /// <summary>Whether this drop and <paramref name="other"/> may become one pile: both <see cref="CanMerge"/>, of one
    /// id, and both lying or both in the air, so a pile flying past never snatches up one at rest.</summary>
    internal bool MergesWith(ItemDrop other) =>
        CanMerge && other.CanMerge && BlockId == other.BlockId && IsGrounded == other.IsGrounded;

    /// <summary>Takes <paramref name="other"/>'s items into this drop. The pile keeps the age of its youngest member, so
    /// merging never brings a fresh drop's expiry forward, and the longer of the two pickup waits still ahead, so a stack
    /// just thrown onto a pile is not pulled straight back.</summary>
    internal void Absorb(ItemDrop other)
    {
        var wait = MathF.Max(_pickupDelay - _age, other._pickupDelay - other._age);
        Count += other.Count;
        LaidDown |= other.LaidDown;
        ThrownFrom ??= other.ThrownFrom;
        _age = MathF.Min(_age, other._age);
        _pickupDelay = _age + MathF.Max(0f, wait);
    }

    /// <summary>Owned instance payload; never simulated while dropped.</summary>
    public UI.InventoryPanel.ItemStack? Instance { get; internal set; }
    public Vector3 Position { get; private set; }

    private Vector3 _velocity;
    private float _age;
    private float _pickupDelay;
    private float _attractElapsed;
    private bool _attracted;

    /// <summary>What a stuck drop is stuck in (<see cref="DropStick.None"/> for a loose one).</summary>
    public DropStick Stick { get; private set; }

    /// <summary>Whether the drop is a thrown item stuck where it landed: no spin, no physics, tip along <see cref="StuckHeading"/>.</summary>
    public bool IsStuck => Stick is DropStick.Terrain or DropStick.Body;

    /// <summary>Whether a pet carries it to its owner (<see cref="CarryBy"/>).</summary>
    public bool IsCarried => Stick == DropStick.Carried;

    /// <summary>Whether somebody left it here on purpose: thrown out of a pack, laid at an owner's feet by a pet, or left
    /// over from a full pack. A pet never fetches one, so nothing is carried back and forth. Saved; kept through a merge.</summary>
    public bool LaidDown { get; internal set; }

    /// <summary>The unit direction a stuck drop's tip points (the flight's heading when it hit).</summary>
    public Vector3 StuckHeading { get; private set; }

    /// <summary>
    /// The way a stuck drop's tip shows pointing <paramref name="age"/> seconds after it stuck: its
    /// <see cref="StuckHeading"/> swung about the buried tip by a ring-down
    /// (<see cref="MathUtils.DampedWobble"/>, <see cref="PlayerConfig.ThrowStuckQuiverDegrees"/> at first, still after
    /// <see cref="PlayerConfig.ThrowStuckQuiverSeconds"/>), in the vertical plane through the heading (a heading
    /// straight down swings about x). Cosmetic: the drop itself never moves.
    /// </summary>
    public static Vector3 QuiverHeading(Vector3 heading, float age)
    {
        var swing = MathUtils.DampedWobble(age / PlayerConfig.ThrowStuckQuiverSeconds, PlayerConfig.ThrowStuckQuiverCycles);
        if (swing == 0f) return heading;
        var axis = Vector3.Cross(heading, Vector3.UnitY);
        axis = axis.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(axis);
        var angle = swing * PlayerConfig.ThrowStuckQuiverDegrees * (MathF.PI / 180f);
        return Vector3.Normalize(Vector3.Transform(heading, Quaternion.CreateFromAxisAngle(axis, angle)));
    }

    /// <summary>Where this stuck drop's tip shows pointing now (<see cref="QuiverHeading"/> at its age).</summary>
    public Vector3 ShownHeading => QuiverHeading(StuckHeading, _age);

    /// <summary>The mob a <see cref="DropStick.Body"/> drop rides; null for a client's mirror of one, which only stays put.</summary>
    public Mob? Host { get; private set; }

    // A hosted drop's center and heading in its host's frame (about the body center, before the facing yaw)
    private Vector3 _hostOffset;
    private Vector3 _hostHeading;

    /// <summary>Sticks the drop in the terrain at its position, tip along the unit <paramref name="heading"/>: it stays
    /// until a collector comes in range (it then flies in like any drop) or the block it hit is gone.</summary>
    internal void StickInTerrain(Vector3 heading)
    {
        Stick = DropStick.Terrain;
        StuckHeading = heading;
        Host = null;
        _velocity = Vector3.Zero;
        IsGrounded = false;
    }

    /// <summary>Sticks the drop in <paramref name="host"/>'s body at its position, tip along the unit
    /// <paramref name="heading"/>: it rides the mob, turning with it, and nobody can take it until <see cref="Unstick"/>
    /// (the mob died or left). A null host is a client's mirror of the server's.</summary>
    internal void StickInBody(Vector3 heading, Mob? host)
    {
        Stick = DropStick.Body;
        StuckHeading = heading;
        Host = host;
        _velocity = Vector3.Zero;
        IsGrounded = false;
        if (host == null) return;
        var toHost = Matrix4x4.CreateRotationY(-host.Facing);
        _hostOffset = Vector3.Transform(Position - host.Position, toHost);
        _hostHeading = Vector3.TransformNormal(heading, toHost);
    }

    /// <summary>A pet takes the drop up whole, its instance data and all, and carries it at <paramref name="mouth"/> until
    /// it is laid down (<see cref="Unstick"/>) or the pet is gone (<see cref="Simulation.DropManager.ReleaseOrphans"/>).</summary>
    internal void CarryBy(Mob pet, Vector3 mouth)
    {
        Position = mouth;
        StickInBody(pet.FacingDirection, pet);
        Stick = DropStick.Carried;
    }

    /// <summary>Lets a stuck or carried drop go: it falls and behaves as a loose drop from here on.</summary>
    internal void Unstick()
    {
        Stick = DropStick.None;
        Host = null;
        _velocity = Vector3.Zero;
    }

    // A stuck drop's frame: rides its host, or checks that the terrain it is in still stands. True while it stays stuck
    // and out of reach; false once it is loose (the caller then runs the ordinary drop frame).
    private bool StayStuck(bool inRange, ChunkManager chunks)
    {
        if (Stick == DropStick.Body)
        {
            RideHost();
            return true;
        }

        var impact = ThrownProjectile.StuckImpact(BlockId, Position, StuckHeading);
        var held = chunks == null
                   || BoxSweep.IsColliding(impact, new Vector3(ThrownProjectile.HalfExtent + StuckHoldMargin), chunks);
        if (held && (!inRange || _age < _pickupDelay)) return true;
        Unstick();
        return false;
    }

    // Takes the drop along with its host, turning with it; a client's hostless mirror only stays put
    private void RideHost()
    {
        if (Host == null) return;
        var fromHost = Matrix4x4.CreateRotationY(Host.Facing);
        Position = Host.Position + Vector3.Transform(_hostOffset, fromHost);
        StuckHeading = Vector3.TransformNormal(_hostHeading, fromHost);
    }

    // How far past the projectile's box the terrain holding a stuck drop may be (the sweep stops a step short of it)
    private const float StuckHoldMargin = 0.2f;

    /// <summary>Whether the drop has landed and is resting on the terrain.</summary>
    public bool IsGrounded { get; private set; }

    /// <summary>Whether the drop has committed to flying at the player.</summary>
    public bool IsAttracted => _attracted;

    /// <summary>Continuous spin about the Y axis, in radians.</summary>
    public float Spin => _age * SpinRadiansPerSecond;

    /// <summary>Current edge length, including the idle pulse; items render 1.5x.</summary>
    public float Scale => VisualSize * (1f + PulseAmount * MathUtils.Oscillate(_age, PulsePeriod));

    // Collision stays at the shared Size: the item boost is visual only
    private float VisualSize => Size * (ItemRegistry.IsItem(BlockId) ? ItemSizeMultiplier : 1f);

    /// <param name="pickupDelaySeconds">How long the drop waits before it can be collected; null keeps the
    /// short default grace (see <see cref="PickupDelaySeconds"/>).</param>
    public ItemDrop(ushort blockId, Vector3 position, Vector3? toss = null, float? pickupDelaySeconds = null)
    {
        BlockId = blockId;
        Position = position;
        _pickupDelay = pickupDelaySeconds ?? PickupDelaySeconds;

        // Small random pop so the drop visibly ejects instead of appearing dead still, with an
        // upward bias so a surface-mined block lands back on top rather than inside the floor.
        // A throw adds its own velocity on top.
        var angle = Random.Shared.NextSingle() * MathF.Tau;
        var horizontalSpeed = 0.5f + Random.Shared.NextSingle();
        _velocity = new Vector3(
            MathF.Cos(angle) * horizontalSpeed,
            2f + Random.Shared.NextSingle() * 1.5f,
            MathF.Sin(angle) * horizontalSpeed);
        if (toss.HasValue)
            _velocity += toss.Value;
    }

    /// <summary>
    /// The save-restore path: a drop put back exactly as a save recorded it, with its velocity,
    /// age and pickup delay, and no random pop (the public constructor keeps the pop).
    /// </summary>
    internal ItemDrop(ushort blockId, Vector3 position, Vector3 velocity, float age, float? pickupDelaySeconds = null)
    {
        BlockId = blockId;
        Position = position;
        _velocity = velocity;
        _age = age;
        _pickupDelay = pickupDelaySeconds ?? PickupDelaySeconds;
    }

    /// <summary>Current velocity in blocks per second (what an entity save records).</summary>
    public Vector3 Velocity => _velocity;

    // A client mirror's last server position, and how long ago it came (see AnimateMirror)
    private Vector3 _mirrorTarget;
    private float _mirrorAge;
    private bool _mirrorSynced;

    /// <summary>Takes a server snapshot of a client's mirrored drop: where it is and how fast it moves, which
    /// <see cref="AnimateMirror"/> glides toward instead of jumping there.</summary>
    internal void MirrorSetState(Vector3 position, Vector3 velocity)
    {
        _mirrorTarget = position;
        _velocity = velocity;
        _mirrorAge = 0f;
        _mirrorSynced = true;
    }

    /// <summary>
    /// Advances a client's mirrored drop between snapshots: its spin and pulse keep their clock, and a loose drop
    /// eases toward the server's position carried on along its velocity (as <see cref="Mob"/> mirrors do).
    /// </summary>
    internal void AnimateMirror(float deltaTime)
    {
        _age += deltaTime;
        if (!_mirrorSynced || IsStuck) return;
        _mirrorAge += deltaTime;
        var predicted = _mirrorTarget + _velocity * MathF.Min(_mirrorAge, NetworkConfig.NetMirrorExtrapolateSeconds);
        Position = Vector3.DistanceSquared(predicted, Position) > NetworkConfig.NetMirrorSnapBlocks * NetworkConfig.NetMirrorSnapBlocks
            ? predicted
            : Vector3.Lerp(predicted, Position, MathF.Exp(-NetworkConfig.NetMirrorSmoothRate * deltaTime));
    }

    /// <summary>Seconds since the drop appeared; drives the spin, pulse and elapsed pickup grace.</summary>
    internal float Age => _age;

    /// <summary>The per-drop wait before a nearby collector can attract it.</summary>
    internal float PickupDelay => _pickupDelay;

    /// <summary>Whether a collector in reach could take the drop now: its pickup wait is over and it is not stuck in a
    /// body or a pet's mouth.</summary>
    internal bool IsTakeable => _age >= _pickupDelay && Stick is (DropStick.None or DropStick.Terrain);

    /// <summary>The drop's water-splash memory, stepped by the world from its bottom each frame
    /// (<see cref="WaterSplash.Track"/>).</summary>
    internal WaterSplashTracker Splash { get; } = new();

    /// <summary>Slides the drop horizontally by <paramref name="delta"/> through the shared block sweep, so the
    /// door that arrives on it can never push it into a solid cell.</summary>
    internal void Nudge(Vector3 delta, ChunkManager chunks)
    {
        if (IsStuck || IsCarried) return;
        var half = new Vector3(HalfExtent);
        Position = BoxSweep.MoveOnAxis(Position, delta.X, 0, half, chunks, out _);
        Position = BoxSweep.MoveOnAxis(Position, delta.Z, 2, half, chunks, out _);
    }

    /// <summary>Adds <paramref name="impulse"/> (blocks per second) to an idle drop's velocity: a blast's
    /// shove (<see cref="BlastImpulse"/>). A drop already flying at a player ignores it.</summary>
    internal void Push(Vector3 impulse)
    {
        if (_attracted || Host != null) return;
        // A blast shakes a javelin out of the ground
        if (IsStuck) Unstick();
        _velocity += impulse;
    }

    /// <summary>
    /// Lets go of the player the drop was flying at, so it falls back to the ground under its idle
    /// physics: a multiplayer server calls it when no player can take the drop any more (the one
    /// it latched onto left, or every pool filled).
    /// </summary>
    internal void Release()
    {
        _attracted = false;
        _attractElapsed = 0f;
    }

    /// <summary>Keeps the drop where it is for at least <paramref name="seconds"/> more: nobody can collect it until then,
    /// not even whoever it was flying at.</summary>
    internal void HoldBack(float seconds)
    {
        _pickupDelay = MathF.Max(_pickupDelay, _age + seconds);
        Release();
    }

    /// <summary>How hard the drop shakes where it is shown, 0 to 1 (a petrified thing in restoring water). Cosmetic, set anew
    /// every frame by whoever shakes it.</summary>
    internal float Tremble { get; set; }

    /// <summary>Where the drop is drawn: its position, or beside it while it shakes.</summary>
    internal Vector3 ShownPosition => Tremble <= 0f ? Position
        : Position + new Vector3(MathF.Sin(_age * 71f), 0.4f * MathF.Sin(_age * 97f), MathF.Cos(_age * 83f)) * (Tremble * TrembleBlocks);

    private const float TrembleBlocks = 0.05f;

    /// <summary>
    /// Advances the drop, returning true once it reaches <paramref name="target"/> and should be
    /// collected. While idle the drop falls under gravity and collides with blocks;
    /// <paramref name="inRange"/> latches attraction on, so a drop already being
    /// pulled keeps coming even if the player backs away.
    /// </summary>
    public bool Update(float deltaTime, Vector3 target, bool inRange, ChunkManager chunks)
    {
        _age += deltaTime;
        if (IsCarried)
        {
            RideHost();
            return false;
        }
        if (IsStuck && StayStuck(inRange, chunks)) return false;

        if (!_attracted)
        {
            ApplyPhysics(deltaTime, chunks);
            if (!inRange || _age < _pickupDelay) return false;
            _attracted = true;
        }

        _attractElapsed += deltaTime;
        if (_attractElapsed >= MaxAttractSeconds) return true;

        var toTarget = target - Position;
        var distance = toTarget.Length();
        if (distance <= CollectDistance) return true;

        var speed = MathUtils.Lerp(DriftSpeed, SuckSpeed,
            MathUtils.EaseInCubic(_attractElapsed / RampSeconds));
        var step = speed * deltaTime;

        // Collect rather than overshoot, so a fast drop never orbits the player
        if (step >= distance) return true;

        Position += toTarget / distance * step;
        return false;
    }

    /// <summary>
    /// Falls under gravity and slides along blocks, axis by axis like the player, so drops land
    /// on top of the terrain instead of sinking through it.
    /// </summary>
    private void ApplyPhysics(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f || chunks == null) return;

        // The bottom of the cube decides: a drop resting on the sea floor with its top out of
        // the water should not still be pushed up
        var bottomY = Position.Y - HalfExtent;
        var bottomCell = new Vector3(Position.X, bottomY, Position.Z).BlockCell();
        var surfaceY = chunks.GetFluidSurfaceGlobal(bottomCell.X, bottomCell.Y, bottomCell.Z);
        var floating = bottomY < surfaceY;

        if (floating)
        {
            _velocity.Y = BodyMotion.FloatTowardSurface(_velocity.Y, surfaceY, bottomY, deltaTime);

            // Flowing water carries the drop downstream. Applied before the damping below, which
            // then caps the drift instead of letting it build up indefinitely.
            var flow = chunks.GetFluidFlowGlobal(bottomCell.X, bottomCell.Y, bottomCell.Z);
            _velocity.X += flow.X * FlowPushAccel * deltaTime;
            _velocity.Z += flow.Z * FlowPushAccel * deltaTime;

            // Water also kills the sideways pop, so a drop thrown into a pond stops drifting
            BodyMotion.DragInWater(ref _velocity, deltaTime);
        }
        else if (BlockType.MireOf(chunks.GetBlockGlobal(bottomCell.X, bottomCell.Y, bottomCell.Z)) != null)
        {
            // Quicksand and deep mud take it in slowly, down to their bottom; it can still be picked up from there
            _velocity = new Vector3(0f, -MireConfig.DropSinkSpeed, 0f);
        }
        else
        {
            _velocity.Y = BodyMotion.Fall(_velocity.Y, deltaTime);
        }

        var movement = _velocity * deltaTime;
        var half = new Vector3(HalfExtent);

        Position = BoxSweep.MoveOnAxis(Position, movement.X, 0, half, chunks, out var hitX, sinks: true);
        Position = BoxSweep.MoveOnAxis(Position, movement.Z, 2, half, chunks, out var hitZ, sinks: true);
        Position = BoxSweep.MoveOnAxis(Position, movement.Y, 1, half, chunks, out var hitY, sinks: true);

        // Walls just stop that axis; the floor hops a real landing back up and rests a gentle one
        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;

        if (hitY)
        {
            if (_velocity.Y < 0f)
            {
                // Water absorbs the impact: a sinking drop settles on the bottom rather than
                // bouncing back up through the surface
                var impact = -_velocity.Y;
                _velocity.Y = BodyMotion.Bounce(impact, floating, BounceMinImpact, BounceDamping);
                IsGrounded = _velocity.Y == 0f;
            }
            else
            {
                _velocity.Y = 0f;
            }
        }
        else
        {
            IsGrounded = false;
        }

        // Scrub horizontal speed once settled so drops don't slide forever on flat ground
        if (IsGrounded)
        {
            BodyMotion.ScrubOnGround(ref _velocity, deltaTime);
        }
    }
}
