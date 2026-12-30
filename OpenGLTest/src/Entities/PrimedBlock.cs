using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Juice;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Explosives;

namespace VoxelEngine.Entities;

/// <summary>
/// An explosive block with its fuse lit: a full-size cube that falls under gravity and collides with blocks axis
/// by axis like the player and the item drops, ticking down its fuse until <see cref="ExplosionManager"/>
/// sets off its <see cref="Charge"/>. While it burns it flashes white, faster as the fuse runs out.
/// </summary>
public sealed class PrimedBlock
{
    // Slightly inside a full block so a cube spawned where a block just was rests in the freed
    // cell instead of clipping its solid neighbors
    internal const float HalfExtent = 0.49f;

    private Vector3 _velocity;
    private float _age;

    /// <summary>What goes off when the fuse has run out: usually the block's own (<see cref="BlockType.Explosive"/>).</summary>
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

    /// <summary>0 for a normal textured draw, 1 for full white (square-wave strobe).</summary>
    public float WhiteFlash
    {
        get
        {
            // Blink rate ramps from 4 to ~16 Hz as the fuse burns down
            var progress = 1f - MathUtils.Clamp01(FuseRemaining / FuseDuration);
            var rate = MathUtils.Lerp(4f, 16f, progress);
            return ((int)(_age * rate) & 1) == 0 ? 1f : 0f;
        }
    }

    /// <summary>Current edge length; the cube swells slightly as the blast nears.</summary>
    public float Scale
    {
        get
        {
            var progress = 1f - MathUtils.Clamp01(FuseRemaining / FuseDuration);
            return 1f + 0.1f * progress * (WhiteFlash == 1f ? 1f : 0f);
        }
    }

    public PrimedBlock(Vector3 position, ushort blockId, ExplosiveProfile charge, float fuseSeconds, PlayerHealth? owner = null)
        : this(position, blockId, charge, fuseSeconds, fuseSeconds)
    {
        Owner = owner;

        // Small random pop so the cube visibly ejects instead of appearing dead still, with an
        // upward bias so one primed on the surface lands back on top rather than inside the floor
        var angle = Random.Shared.NextSingle() * MathF.Tau;
        var horizontalSpeed = 0.5f + Random.Shared.NextSingle();
        _velocity = new Vector3(
            MathF.Cos(angle) * horizontalSpeed,
            2f + Random.Shared.NextSingle() * 1.5f,
            MathF.Sin(angle) * horizontalSpeed);
    }

    // No ejection pop, and the age a cube that has burnt this long would have, so the
    // strobe picks up where the other one's was
    private PrimedBlock(Vector3 position, ushort blockId, ExplosiveProfile charge, float fuseDuration, float fuseRemaining)
    {
        Position = position;
        BlockId = blockId;
        Charge = charge;
        FuseDuration = MathF.Max(fuseDuration, 1e-3f);
        FuseRemaining = fuseRemaining;
        _age = fuseDuration - fuseRemaining;
    }

    /// <summary>
    /// A cube resumed at a fuse already burning, with no ejection pop: a multiplayer client's display-only copy of a
    /// server cube (<see cref="NetEntityKind.PrimedBlock"/>), which never goes off since the server alone runs the fuse
    /// and the blast, or a cube a save held (<see cref="Saves.InFlightSaves"/>). <see cref="MirrorSetState"/> applies each
    /// snapshot and <see cref="AnimateMirror"/> keeps the strobe and the motion running between them.
    /// </summary>
    internal static PrimedBlock Mirror(Vector3 position, ushort blockId, ExplosiveProfile charge, float fuseDuration,
        float fuseRemaining) => new(position, blockId, charge, fuseDuration, fuseRemaining);

    /// <summary>Takes a server snapshot's position, fuse and velocity; the strobe clock keeps running.</summary>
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
        _age += deltaTime;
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
        _age += deltaTime;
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
