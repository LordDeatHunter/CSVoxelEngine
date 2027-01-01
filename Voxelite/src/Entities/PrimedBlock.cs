using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Juice;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.Simulation.Explosives;

namespace VoxelEngine.Entities;

/// <summary>
/// An explosive block with its fuse lit (a barrel of black powder): it stands where it stood, falls under gravity and collides
/// with blocks axis by axis like the player and the item drops, ticking down its fuse until <see cref="ExplosionManager"/>
/// sets off its <see cref="Charge"/>. While it burns it flashes white, faster as the fuse runs out, and throws sparks where
/// the fuse is burning (<see cref="Spark"/>). Its charge and its fuse tell how a barrel looks: how full of powder it is and
/// how much of its rope is left.
/// </summary>
public sealed class PrimedBlock
{
    // Slightly inside a full block so a cube spawned where a block just was rests in the freed
    // cell instead of clipping its solid neighbors
    internal const float HalfExtent = 0.49f;

    private Vector3 _velocity;

    /// <summary>What goes off when the fuse has run out (<see cref="ExplosionManager.ChargeAt"/>).</summary>
    public ExplosiveProfile Charge { get; }

    /// <summary>The player whose kills its blast's are, or null. Authoritative only.</summary>
    internal PlayerHealth? Owner { get; }

    /// <summary>Seconds from priming to the blast, set by whatever lit it.</summary>
    public float FuseDuration { get; }

    /// <summary>Seconds left on the fuse.</summary>
    public float FuseRemaining { get; private set; }

    /// <summary>Whether the fuse has run out and this should go off.</summary>
    public bool IsDue => FuseRemaining <= 0f;

    /// <summary>The cube's water-splash memory, stepped by the world from its bottom each frame
    /// (<see cref="WaterSplash.Track"/>); a client's mirror keeps its own across snapshots.</summary>
    internal WaterSplashTracker Splash { get; } = new();

    public Vector3 Position { get; private set; }

    /// <summary>Current velocity in blocks per second.</summary>
    public Vector3 Velocity => _velocity;

    /// <summary>The block that primed, which the cube is drawn as.</summary>
    public ushort BlockId { get; }

    /// <summary>How white it flashes, 0 for a normal textured draw.</summary>
    public float WhiteFlash => ExplosionConfig.PrimedFlash * Blink;

    // A blink that fades, 1..0: a slow one while the fuse is long, faster and faster through its last seconds
    private float Blink
    {
        get
        {
            // The blinks still to come: PrimedBlinksPerSecond of them, and the rush at the end on top
            var left = MathF.Max(0f, FuseRemaining);
            var blinks = left * ExplosionConfig.PrimedBlinksPerSecond
                         + ExplosionConfig.PrimedRushBlinks * (1f - MathF.Exp(-left / ExplosionConfig.PrimedRushSeconds));
            return MathF.Max(0f, 2f * (blinks - MathF.Floor(blinks)) - 1f);
        }
    }

    /// <summary>Current edge length; the block swells slightly with each flash as the blast nears.</summary>
    public float Scale => 1f + 0.1f * Blink * (1f - MathUtils.Clamp01(FuseRemaining / FuseDuration));

    /// <summary>How full of powder a barrel is, 0..1 (<see cref="BarrelRules.PowderShare"/>).</summary>
    public float PowderShare => BlockType.ById[BlockId]?.Barrel is { } barrel ? BarrelRules.PowderShare(barrel, Charge.Radius) : 0f;

    /// <summary>How many pieces of rope a barrel's fuse has left.</summary>
    public float FuseLeft => BlockType.ById[BlockId]?.Barrel?.Fuse is { } fuse ? FuseRemaining / fuse.FuseSeconds : 0f;

    /// <summary>Where the fuse is burning: at the end of a barrel's (<see cref="BarrelFuse"/>), on top of any other block.</summary>
    public Vector3 Spark => Position + (BlockType.ById[BlockId]?.Barrel is { Fuse: not null } barrel
        ? BarrelFuse.EndOf(barrel, PowderShare, FuseLeft) - new Vector3(0.5f)
        : new Vector3(0f, 0.5f, 0f));

    /// <summary>
    /// A block burning a fuse of <paramref name="fuseDuration"/> with <paramref name="fuseRemaining"/> of it left: one just
    /// lit, one a save held (<see cref="Saves.InFlightSaves"/>), or a multiplayer client's display-only copy of a server's
    /// (<see cref="NetEntityKind.PrimedBlock"/>), which never goes off since the server alone runs the fuse and the blast:
    /// <see cref="MirrorSetState"/> applies each snapshot and <see cref="AnimateMirror"/> keeps the flash and the motion
    /// running between them.
    /// </summary>
    public PrimedBlock(Vector3 position, ushort blockId, ExplosiveProfile charge, float fuseDuration, float fuseRemaining,
        PlayerHealth? owner = null)
    {
        Position = position;
        BlockId = blockId;
        Charge = charge;
        FuseDuration = MathF.Max(fuseDuration, 1e-3f);
        FuseRemaining = fuseRemaining;
        Owner = owner;
    }

    /// <summary>Takes a server snapshot's position, fuse and velocity.</summary>
    internal void MirrorSetState(Vector3 position, float fuseRemaining, Vector3 velocity = default)
    {
        Position = position;
        FuseRemaining = fuseRemaining;
        _velocity = velocity;
    }

    /// <summary>Burns a mirror's fuse down by <paramref name="deltaTime"/>, never below zero, so the flash keeps
    /// ticking between snapshots, and moves it on by the same physics as the server's cube (a blast's shove, the fall),
    /// so it glides instead of stepping at the snapshot rate; the next snapshot puts it right. Never goes off.</summary>
    internal void AnimateMirror(float deltaTime, ChunkManager? chunks)
    {
        FuseRemaining = MathF.Max(0f, FuseRemaining - deltaTime);
        // Over an unloaded chunk the mirror holds where the server put it rather than falling through the void
        var (x, y, z) = Position.BlockCell();
        if (chunks?.ChunkAt(x, y, z) != null) ApplyPhysics(deltaTime, chunks);
    }

    /// <summary>Adds <paramref name="impulse"/> (blocks per second) to the velocity: a blast's
    /// shove (<see cref="BlastImpulse"/>), which gravity and the collisions then play out.</summary>
    public void Push(Vector3 impulse) => _velocity += impulse;

    /// <summary>Another blast caught it: shoved by <paramref name="impulse"/> and burning no longer than
    /// <paramref name="fuseSeconds"/> more.</summary>
    internal void Hurry(float fuseSeconds, Vector3 impulse)
    {
        Push(impulse);
        FuseRemaining = MathF.Min(FuseRemaining, fuseSeconds);
    }

    /// <summary>Advances the fuse and the physics. Main thread only.</summary>
    public void Update(float deltaTime, ChunkManager chunks)
    {
        FuseRemaining -= deltaTime;
        ApplyPhysics(deltaTime, chunks);
    }

    /// <summary>
    /// Falls under gravity and slides along blocks, axis by axis like the player, so a primed block
    /// lands on top of the terrain instead of sinking through it.
    /// </summary>
    private void ApplyPhysics(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f || chunks == null) return;

        var (fluidX, fluidY, fluidZ) = Position.BlockCell();
        var submerged = Position.Y < chunks.GetFluidSurfaceGlobal(fluidX, fluidY, fluidZ);

        // A primed cube is heavier than an item drop: it does not float, it just sinks slowly
        _velocity.Y = BodyMotion.SinkOrFall(_velocity.Y, submerged, deltaTime);

        var movement = _velocity * deltaTime;
        var half = new Vector3(HalfExtent);

        Position = BoxSweep.MoveOnAxis(Position, movement.X, 0, half, chunks, out var hitX);
        Position = BoxSweep.MoveOnAxis(Position, movement.Z, 2, half, chunks, out var hitZ);
        Position = BoxSweep.MoveOnAxis(Position, movement.Y, 1, half, chunks, out var hitY);

        // Walls just stop that axis; the floor bounces light impacts and rests on hard ones
        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;

        if (hitY)
        {
            if (_velocity.Y < 0f)
            {
                // Underwater the impact is absorbed instead of bouncing
                var impact = -_velocity.Y;
                _velocity.Y = BodyMotion.Bounce(impact, submerged, BodyMotion.HeavyBounceThreshold, BodyMotion.HeavyBounceDamping);
            }
            else
            {
                _velocity.Y = 0f;
            }
        }

        // Scrub horizontal speed once settled so it doesn't slide forever on flat ground
        if (hitY && _velocity.Y == 0f)
        {
            BodyMotion.ScrubOnGround(ref _velocity, deltaTime);
        }
    }
}
