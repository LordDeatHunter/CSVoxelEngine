using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A point that runs over the ground along a flat heading, GL-free: what frost's spikes and growth's vines follow. It
/// climbs a step of <see cref="FormFlightConfig.RunStepUpBlocks"/>, drops up to
/// <see cref="FormFlightConfig.RunDropBlocks"/>, runs over water as over ground and crosses a gap up to
/// <see cref="FormFlightConfig.RunMaxGapBlocks"/> wide; a wall, a wider gap or an unloaded cell ends it.
/// </summary>
internal sealed class GroundRun
{
    private const float SubStep = 0.25f;

    private readonly ChunkManager _chunks;
    private float _x;
    private float _z;
    private int _floor;
    private float _gap;
    private float _lastX;
    private float _lastZ;

    private GroundRun(ChunkManager chunks, Vector3 heading, float x, int floor, float z)
    {
        _chunks = chunks;
        Heading = heading;
        _x = x;
        _floor = floor;
        _z = z;
    }

    /// <summary>The flat unit direction it runs along.</summary>
    public Vector3 Heading { get; }

    /// <summary>Where it is: on top of the ground (or level over a gap it is crossing).</summary>
    public Vector3 Position => new(_x, _floor, _z);

    /// <summary>Whether there is ground right under it.</summary>
    public bool OnGround => _gap <= 0f;

    /// <summary>Whether a wall, a wide gap or the edge of the loaded world ended it.</summary>
    public bool Ended { get; private set; }

    /// <summary>The flat unit normal of the wall that ended it, zero when it was not a wall (a gap, the edge of the
    /// loaded world, or still running).</summary>
    public Vector3 WallNormal { get; private set; }

    /// <summary>
    /// A run that starts on the ground at or just under <paramref name="feet"/> along the flat part of
    /// <paramref name="heading"/>; null when there is no ground there to start on.
    /// </summary>
    public static GroundRun? From(Vector3 feet, Vector3 heading, ChunkManager chunks)
    {
        var flat = new Vector3(heading.X, 0f, heading.Z);
        if (flat.LengthSquared() < 1e-6f) return null;
        var run = new GroundRun(chunks, Vector3.Normalize(flat), feet.X, MathUtils.FloorToInt(feet.Y + 0.5f), feet.Z);
        var x = MathUtils.FloorToInt(feet.X);
        var z = MathUtils.FloorToInt(feet.Z);
        // Feet sunk in a low block start on top of it
        if (run.Blocks(x, run._floor, z)) run._floor++;
        for (var down = 0; down <= FormFlightConfig.RunDropBlocks; down++)
        {
            if (run.Blocks(x, run._floor - down, z)) return null;
            if (!run.Carries(x, run._floor - down - 1, z)) continue;
            run._floor -= down;
            return run;
        }
        return null;
    }

    /// <summary>A second run from where this one is, along <paramref name="heading"/> (a vine's branch).</summary>
    public GroundRun? Fork(Vector3 heading) => Ended || !OnGround ? null : From(Position, heading, _chunks);

    /// <summary>A run that glances off the wall that ended this one (its heading mirrored off the wall), from the last
    /// spot before the wall; null when no wall ended it or there is no ground to go on.</summary>
    public GroundRun? Rebounded()
    {
        if (WallNormal == Vector3.Zero) return null;
        var heading = Heading - 2f * Vector3.Dot(Heading, WallNormal) * WallNormal;
        if (heading.LengthSquared() < 1e-6f) heading = -Heading;
        return From(new Vector3(_lastX, _floor, _lastZ), heading, _chunks);
    }

    /// <summary>A run that goes on along the same heading on the far side of the wall that ended this one, if that
    /// wall is at most <paramref name="thickness"/> blocks thick and there is ground beyond it; null otherwise.</summary>
    public GroundRun? Beyond(int thickness)
    {
        if (WallNormal == Vector3.Zero) return null;
        for (var through = 1; through <= thickness + 1; through++)
        {
            var at = new Vector3(_lastX, _floor, _lastZ) + Heading * through;
            if (Blocks(MathUtils.FloorToInt(at.X), _floor, MathUtils.FloorToInt(at.Z))) continue;
            return From(at, Heading, _chunks);
        }
        return null;
    }

    /// <summary>Runs <paramref name="distance"/> blocks on; false once it has ended.</summary>
    public bool Advance(float distance)
    {
        var left = MathF.Max(0f, distance);
        while (left > 0f && !Ended)
        {
            var step = MathF.Min(left, SubStep);
            left -= step;
            Step(step);
        }
        return !Ended;
    }

    private void Step(float step)
    {
        var fromX = MathUtils.FloorToInt(_x);
        var fromZ = MathUtils.FloorToInt(_z);
        _lastX = _x;
        _lastZ = _z;
        _x += Heading.X * step;
        _z += Heading.Z * step;
        var x = MathUtils.FloorToInt(_x);
        var z = MathUtils.FloorToInt(_z);
        if (!_chunks.TryGetCell(x, _floor, z, out _, out _))
        {
            Ended = true;
            return;
        }

        if (Blocks(x, _floor, z))
        {
            // One step up, with headroom on both sides of it; anything taller is a wall
            var climbs = FormFlightConfig.RunStepUpBlocks >= 1 && !Blocks(x, _floor + 1, z) && !Blocks(fromX, _floor + 1, fromZ);
            if (!climbs)
            {
                Ended = true;
                WallNormal = WallNormalOf(fromX, fromZ, x, z);
                return;
            }
            _floor++;
            _gap = 0f;
            return;
        }

        for (var down = 0; down <= FormFlightConfig.RunDropBlocks; down++)
        {
            if (!Carries(x, _floor - down - 1, z)) continue;
            _floor -= down;
            _gap = 0f;
            return;
        }
        _gap += step;
        if (_gap > FormFlightConfig.RunMaxGapBlocks) Ended = true;
    }

    // The face of the wall a step from (fromX, fromZ) into (x, z) ran into: the one axis whose move alone is blocked,
    // or straight back at a corner, where both or neither are
    private Vector3 WallNormalOf(int fromX, int fromZ, int x, int z)
    {
        var xWall = x != fromX && Blocks(x, _floor, fromZ);
        var zWall = z != fromZ && Blocks(fromX, _floor, z);
        if (xWall == zWall) return -Heading;
        return xWall ? new Vector3(-MathF.Sign(Heading.X), 0f, 0f) : new Vector3(0f, 0f, -MathF.Sign(Heading.Z));
    }

    // A cell a run cannot enter
    private bool Blocks(int x, int y, int z) => _chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsSolid(id);

    // A cell a run goes over: solid ground, or the surface of a fluid
    private bool Carries(int x, int y, int z) =>
        _chunks.TryGetCell(x, y, z, out var id, out _) && (BlockType.IsSolid(id) || BlockType.IsFluid(id));

    /// <summary>Where a ground form starts for a caster whose eye is at <paramref name="eye"/>: its feet, moved
    /// <see cref="FormFlightConfig.RunStartBlocks"/> along the flat <paramref name="heading"/>.</summary>
    public static Vector3 StartOf(Vector3 eye, Vector3 heading) =>
        eye - Vector3.UnitY * Player.Camera.EyeHeight + heading * FormFlightConfig.RunStartBlocks;

    /// <summary>The flat unit heading from <paramref name="eye"/> toward <paramref name="target"/>, else along
    /// <paramref name="look"/>; zero when both point straight up or down.</summary>
    public static Vector3 HeadingOf(Vector3 eye, Vector3 target, Vector3 look)
    {
        var to = new Vector3(target.X - eye.X, 0f, target.Z - eye.Z);
        if (to.LengthSquared() > 0.25f) return Vector3.Normalize(to);
        var flat = new Vector3(look.X, 0f, look.Z);
        return flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
    }
}
