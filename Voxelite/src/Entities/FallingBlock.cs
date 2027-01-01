using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using VoxelEngine.Simulation;

namespace VoxelEngine.Entities;

/// <summary>
/// A gravity-affected block (sand, gravel) in flight: a full-size cube that falls under
/// gravity and collides with blocks axis by axis like the player, the item drops and primed
/// blocks, sinking slowly through water instead of floating. Once it rests it reports
/// <see cref="IsSettled"/>, and its owner writes it back as a block.
/// </summary>
public class FallingBlock
{
    // Slightly inside a full block so a cube spawned where a block just was rests in the freed
    // cell instead of clipping its solid neighbors
    public const float HalfExtent = 0.49f;

    // Seconds at rest before turning back into a block, so a cube still rolling off an edge
    // is not cemented mid-slide
    private const float SettleSeconds = 0.25f;

    // Seconds a motionless-but-unsettled cube is tolerated before it counts as wedged;
    // healthy cubes settle within a second of stopping.
    private const float StuckSeconds = 5f;

    // Horizontal shove a landing roll gives the cube, in blocks/s: enough to cross a whole
    // block top, so it walks off the pillar it landed on and keeps falling beside it
    private const float SlideNudgeSpeed = 2.5f;

    private static readonly (int X, int Z)[] SlideDirs =
        [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    public Vector3 Position { get; private set; }

    /// <summary>The block that toppled, so the cube renders as itself.</summary>
    public ushort BlockId { get; }

    /// <summary>Set when the cube toppled as part of a multi-cube column collapse (see
    /// <see cref="FallingBlockManager.TryTopple"/>): chain cubes stack on sand instead of
    /// sliding, so the column rebuilds bottom-up with nothing lost. A lone grain keeps the
    /// default and slumps off sand like stone.</summary>
    public bool ChainCollapse { get; set; }

    /// <summary>Whether the cube has rested long enough to be written back as a block.</summary>
    public bool IsSettled => _restTime >= SettleSeconds;

    /// <summary>Whether the cube has sat essentially motionless long enough to count as
    /// wedged: it will never settle on its own, so its owner should break it into drops.</summary>
    public bool IsStuck => _stillTime >= StuckSeconds;

    private Vector3 _velocity;
    private float _restTime;
    private bool _sliding;
    private bool _wasAirborne = true;

    /// <summary>Slide direction this cube committed to; a later landing keeps going straight
    /// while the way stays clear instead of wandering off on a fresh roll.</summary>
    private (int X, int Z)? _slideDir;

    private Vector3 _lastPosition;
    private float _stillTime;

    // The highest the center has been, so a settle knows how far the cube fell
    private float _peakY;

    // Where this fall began (a landing starts the next one), where the last step left from, and who it hit already
    private float _dropFromY;
    private float _stepFromY;
    private bool _touchedDown;
    private HashSet<object>? _struck;

    /// <summary>How far the cube has dropped from the highest point it reached, in blocks; what its
    /// settling dust is sized by (<see cref="LandingDust.FallingBlockCount"/>).</summary>
    public float FallBlocks => MathF.Max(0f, _peakY - Position.Y);

    /// <summary>How far the cube has come down in this fall, since it last touched down: what a body under it is hit
    /// by.</summary>
    public float DropBlocks => MathF.Max(0f, _dropFromY - Position.Y);

    /// <summary>Whether the cube's center was under a fluid surface on its last physics step.</summary>
    public bool IsSubmerged { get; private set; }

    /// <summary>The cube's water-splash memory, stepped by the world from its bottom each frame
    /// (<see cref="WaterSplash.Track"/>).</summary>
    internal WaterSplashTracker Splash { get; } = new();

    public FallingBlock(Vector3 position, ushort blockId)
    {
        Position = position;
        BlockId = blockId;
        _lastPosition = position;
        _peakY = position.Y;
        _dropFromY = position.Y;
        _stepFromY = position.Y;
    }

    /// <summary>
    /// Whether the last step brought the cube down through the air onto the box <paramref name="min"/>..<paramref name="max"/>,
    /// and how far it had fallen when it met the box's top. A <paramref name="victim"/> it hit already in this fall is
    /// passed over.
    /// </summary>
    public bool TryStrike(object victim, Vector3 min, Vector3 max, out float dropBlocks)
    {
        dropBlocks = 0f;
        if (IsSubmerged || Position.Y >= _stepFromY) return false;
        if (Position.X - HalfExtent >= max.X || Position.X + HalfExtent <= min.X) return false;
        if (Position.Z - HalfExtent >= max.Z || Position.Z + HalfExtent <= min.Z) return false;
        if (Position.Y - HalfExtent >= max.Y || _stepFromY + HalfExtent <= min.Y) return false;
        _struck ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (!_struck.Add(victim)) return false;
        dropBlocks = MathF.Max(0f, _dropFromY - MathF.Max(Position.Y, max.Y + HalfExtent));
        return true;
    }

    /// <summary>Current velocity in blocks per second.</summary>
    public Vector3 Velocity => _velocity;

    /// <summary>A client's mirror takes a server snapshot's position and velocity; between snapshots it moves on by
    /// <see cref="Update"/>'s physics (it never lands: the server writes the block back).</summary>
    internal void MirrorSetState(Vector3 position, Vector3 velocity)
    {
        Position = position;
        _velocity = velocity;
    }

    /// <summary>Puts the cube exactly where its block now is, the cell with the min corner <paramref name="cell"/>, to stand
    /// in for it until the chunk's mesh shows it.</summary>
    internal void RestIn(Vector3 cell)
    {
        Position = cell + new Vector3(0.5f);
        _velocity = Vector3.Zero;
    }

    /// <summary>
    /// Adds <paramref name="impulse"/> (blocks per second) to the velocity: a blast's shove
    /// (<see cref="BlastImpulse"/>). The cube counts as airborne again, so it neither settles mid-flight
    /// nor keeps a slide it was committed to.
    /// </summary>
    public void Push(Vector3 impulse)
    {
        _velocity += impulse;
        _restTime = 0f;
        _sliding = false;
        _slideDir = null;
        _wasAirborne = true;
    }

    /// <summary>Advances the physics. Main thread only.</summary>
    public void Update(float deltaTime, ChunkManager chunks)
    {
        if (_touchedDown)
        {
            _touchedDown = false;
            _dropFromY = Position.Y;
            _struck?.Clear();
        }
        _stepFromY = Position.Y;
        ApplyPhysics(deltaTime, chunks);
        _peakY = MathF.Max(_peakY, Position.Y);
        _dropFromY = MathF.Max(_dropFromY, Position.Y);

        if (Vector3.DistanceSquared(Position, _lastPosition) < 1e-6f)
            _stillTime += deltaTime;
        else
        {
            _stillTime = 0f;
            _lastPosition = Position;
        }
    }

    /// <summary>Whether the cube's body touches the world cell (x, y, z).</summary>
    public bool OverlapsCell(int x, int y, int z)
    {
        return Position.X - HalfExtent < x + 1f && Position.X + HalfExtent > x
            && Position.Y - HalfExtent < y + 1f && Position.Y + HalfExtent > y
            && Position.Z - HalfExtent < z + 1f && Position.Z + HalfExtent > z;
    }

    /// <summary>
    /// Falls under gravity and slides along blocks, axis by axis like the player, so the cube
    /// lands on top of the terrain instead of sinking through it.
    /// </summary>
    private void ApplyPhysics(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f || chunks == null) return;

        var (fluidX, fluidY, fluidZ) = Position.BlockCell();
        var submerged = Position.Y < chunks.GetFluidSurfaceGlobal(fluidX, fluidY, fluidZ);
        IsSubmerged = submerged;

        // A falling cube is heavier than an item drop: it does not float, it just sinks slowly
        _velocity.Y = BodyMotion.SinkOrFall(_velocity.Y, submerged, deltaTime);

        var movement = _velocity * deltaTime;
        var half = new Vector3(HalfExtent);

        // Whole cells: the cube turns back into a block where it comes to rest, so it may never settle inside
        // the cell of an open door
        Position = BoxSweep.MoveOnAxis(Position, movement.X, 0, half, chunks, out var hitX, wholeCells: true);
        Position = BoxSweep.MoveOnAxis(Position, movement.Z, 2, half, chunks, out var hitZ, wholeCells: true);
        Position = BoxSweep.MoveOnAxis(Position, movement.Y, 1, half, chunks, out var hitY, wholeCells: true);

        // Walls just stop that axis; a downward impact rolls the sand-sim slide below
        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;

        var landed = false;
        if (hitY)
        {
            if (_velocity.Y < 0f)
            {
                // Gravity reapplies every frame, so a resting cube micro-impacts forever:
                // only airtime followed by impact counts as a landing, or the slide would
                // re-roll every frame and the cube would wander instead of sliding straight
                landed = _wasAirborne;
                _velocity.Y = 0f;
            }
            else if (_velocity.Y > 0f)
            {
                _velocity.Y = 0f;
            }
        }

        if (landed)
        {
            _touchedDown = true;
            _sliding = false;
            RollSlide(chunks);

            // A calm landing converts at once: the cube below is already a block again by the
            // time the next one arrives, so a collapsing tower rebuilds bottom-up instead of
            // the cubes piling into each other's cells while a settle timer runs down
            if (!_sliding && _velocity.X == 0f && _velocity.Z == 0f)
                _restTime = SettleSeconds;
        }

        // A sliding cube keeps its shove while crossing the block top; friction would kill a
        // 2.5 blocks/s nudge within centimeters, so it is skipped until the cube lands again
        if (hitY && _velocity.Y == 0f && !_sliding)
        {
            BodyMotion.ScrubOnGround(ref _velocity, deltaTime);

            if (_velocity.X == 0f && _velocity.Z == 0f)
                _restTime += deltaTime;
            else
                _restTime = 0f;
        }
        else
        {
            _restTime = 0f;
        }

        // A slide that walks off its pillar drops straight into the cell beside it instead
        // of sailing on: the shove only ever crosses one block top, so anything left in the
        // air past the edge is overshoot, not momentum. hitY only fires on real Y motion, so
        // a coasting cube tests the support under its center instead.
        if (_sliding && !hitY)
        {
            var (cx, cy, cz) = Position.BlockCell();
            if (!chunks.TryGetCell(cx, cy - 1, cz, out var under, out _)
                || !BlockType.IsSolid(under))
            {
                _velocity.X = 0f;
                _velocity.Z = 0f;
                _sliding = false;
            }
        }

        // A slide that ran into a wall stops dead but never leaves the pillar, so it settles
        // instead of hovering in sliding state forever
        if (_sliding && _velocity.X == 0f && _velocity.Z == 0f)
            _sliding = false;

        _wasAirborne = !hitY;
    }

    /// <summary>
    /// Sand-simulator slide: a cube landing on a support with exposed sides may keep going.
    /// The chance scales with how alone the support is — solid neighbors of the support
    /// around its own level, diagonals included, each remove an eighth: a buried support
    /// never slides, a lone pillar always does. The target side may be orthogonal or diagonal;
    /// once a direction is chosen it is kept across landings while it stays clear.
    /// </summary>
    private void RollSlide(ChunkManager chunks)
    {
        var (rx, ry, rz) = Position.BlockCell();
        var sy = ry - 1;

        if (!chunks.TryGetCell(rx, sy, rz, out var support, out _) || !BlockType.IsSolid(support))
        {
            _slideDir = null;
            return;
        }

        // Chain cubes stack on sand so the column rebuilds; a lone grain slumps instead
        // of growing a tower wherever it lands.
        if (ChainCollapse && BlockType.IsFalling(support))
        {
            _slideDir = null;
            return;
        }

        var dir = PickSlideDirection(rx, ry, rz, _slideDir,
            (x, y, z) => !chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.IsSolid(id),
            Random.Shared);
        _slideDir = dir;
        if (!dir.HasValue) return;

        // Diagonal shoves are normalized so every slide crosses one block top at the same pace
        var (ex, ez) = dir.Value;
        var speed = SlideNudgeSpeed / MathF.Sqrt(ex * ex + ez * ez);
        _velocity.X = ex * speed;
        _velocity.Z = ez * speed;
        _sliding = true;
    }

    /// <summary>
    /// Picks where a cube resting at (rx, ry, rz) on solid support slides, or null when it
    /// stays. <paramref name="solidOrMissing"/> reports whether a cell is solid (unloaded
    /// counts as solid: it must dam the slide, not invite it off the world edge).
    /// A committed <paramref name="previous"/> direction is kept while its way stays clear;
    /// otherwise the (8 - neighbors) / 8 chance rolls and the pick is uniform over every
    /// clear side, corners included.
    /// </summary>
    public static (int X, int Z)? PickSlideDirection(int rx, int ry, int rz,
        (int X, int Z)? previous, Func<int, int, int, bool> solidOrMissing, Random random)
    {
        if (previous.HasValue && IsSlideTarget(rx, ry, rz, previous.Value, solidOrMissing))
            return previous;

        var sy = ry - 1;
        var neighbors = 0;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (dx == 0 && dz == 0) continue;
            if (solidOrMissing(rx + dx, sy, rz + dz)) neighbors++;
        }

        if (neighbors >= 8) return null;
        if (random.NextSingle() >= (8 - neighbors) / 8f) return null;

        Span<(int X, int Z)> eligible = stackalloc (int X, int Z)[8];
        var count = 0;
        foreach (var (dx, dz) in SlideDirs)
        {
            if (IsSlideTarget(rx, ry, rz, (dx, dz), solidOrMissing))
                eligible[count++] = (dx, dz);
        }
        if (count == 0) return null;

        return eligible[random.Next(count)];
    }

    /// <summary>
    /// Whether the cube fits through the side cell at rest level and has room to drop into
    /// below it. A diagonal also needs its two neighboring sides and the three cells above
    /// the move clear, so the cube never clips a corner it slides toward.
    /// </summary>
    private static bool IsSlideTarget(int rx, int ry, int rz, (int X, int Z) dir,
        Func<int, int, int, bool> solidOrMissing)
    {
        var (dx, dz) = dir;
        var sy = ry - 1;

        if (solidOrMissing(rx + dx, ry, rz + dz)
            || solidOrMissing(rx + dx, sy, rz + dz))
            return false;

        if (dx != 0 && dz != 0)
        {
            if (solidOrMissing(rx + dx, ry, rz)
                || solidOrMissing(rx, ry, rz + dz))
                return false;
            if (solidOrMissing(rx + dx, ry + 1, rz + dz)
                || solidOrMissing(rx + dx, ry + 1, rz)
                || solidOrMissing(rx, ry + 1, rz + dz))
                return false;
        }

        return true;
    }
}
