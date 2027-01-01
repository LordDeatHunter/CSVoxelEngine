using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Hazards;

/// <summary>
/// Keeps one mob out of what hurts it, whatever it is after: a chase, a flight, a stroll or a follow all hand their move
/// in and get the one to make back (<see cref="Steer"/>). An open way ahead (one <see cref="HarmProbe.IsClosed"/> a
/// step) leaves the move as it is. A closed one is walked round by a short planned way (<see cref="HazardSearch"/>, out of
/// the world's shared <see cref="HazardBudget"/>) that is kept until it ends; with no way round it stops at the edge, and
/// one that runs from somebody turns aside along it. A body that stands in harm heads for the nearest good ground, even
/// with no move of its own. A hopper asks where to land instead (<see cref="Landing"/>). Authoritative simulation only,
/// main thread; nothing random.
/// </summary>
internal sealed class HazardSteering
{
    // The turns a cornered runner tries, the least first
    private static readonly float[] SlideTurns = [MathF.PI / 4f, -MathF.PI / 4f, MathF.PI / 2f, -MathF.PI / 2f, MathF.PI * 0.75f, -MathF.PI * 0.75f];

    // How many cells of the way a body may be found past the one it was sent to
    private const int LookAhead = 2;

    // How near the middle of its last cell a body coming down there stops steering
    private const float ArrivedBlocks = 0.1f;

    private readonly List<Vector3> _path = [];
    private int _next;
    private float _pathAge;
    private float _pathIdle;
    private bool _escaping;
    private bool _inHarm;
    private float _harmCheck;
    private bool _held;
    private float _cooldown;
    private int _failures;
    private Vector3 _slide;
    private float _slideLeft;

    /// <summary>Whether the last move led round harm or out of it instead of where the mob wants to go: it then faces the
    /// way it walks.</summary>
    public bool OnDetour { get; private set; }

    /// <summary>Whether the last step found the way closed and no way round: a stroll picks another goal.</summary>
    public bool GaveUp { get; private set; }

    /// <summary>
    /// The move to make in place of <paramref name="move"/> (a horizontal vector, its length the share of the walk speed).
    /// <paramref name="velocity"/> is the body's own, <paramref name="targetEye"/> the eye of whoever it reacts to.
    /// A body that is not <paramref name="footed"/> (in the air) is not steered by what lies ahead, and a
    /// <paramref name="committed"/> one (a charge) only stops, never bends.
    /// </summary>
    public Vector3 Steer(in HazardBody body, Vector3 move, Vector3 velocity, Vector3? targetEye, bool footed, bool committed,
        float deltaTime, ChunkManager chunks)
    {
        Tick(deltaTime);
        if (StandsInHarm(body, chunks) || _escaping)
        {
            if (TryLeaveHarm(body, footed, chunks, out var way)) return Detour(way);
            return move;
        }

        move.Y = 0f;
        var strength = move.Length();
        if (strength < 1e-4f) return Vector3.Zero;
        var direction = move / strength;
        var speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        // A runner slows down on its way round, or it would slide wide at the corners
        var pace = strength * HazardConfig.DetourSpeed / MathF.Max(speed, HazardConfig.DetourSpeed);
        if (!committed && TryFollow(body, direction, HazardConfig.WaypointReachBlocks, chunks, out var along))
            return Detour(along * pace);
        if (!footed) return move;

        var look = body.HalfWidth + MobConfig.MobLedgeProbeBlocks
                   + (_held ? HazardConfig.HoldExtraBlocks : MathF.Min(speed * HazardConfig.BrakeSeconds, HazardConfig.HoldExtraBlocks));
        var toTarget = targetEye is { } eye ? new Vector3(eye.X - body.Feet.X, 0f, eye.Z - body.Feet.Z) : Vector3.Zero;
        var fleeing = !committed && Vector3.Dot(toTarget, direction) < 0f;
        if (!(fleeing && _slideLeft > 0f) && !HarmProbe.IsClosed(body, direction, look, chunks, targetEye))
        {
            _held = false;
            return move;
        }

        _held = true;
        if (committed) return Vector3.Zero;
        if (fleeing)
            return TrySlide(body, direction, look, chunks, out var aside) ? Detour(aside * strength) : Vector3.Zero;

        // Toward the target no farther than it stands: past it there is nothing to go round for
        var distance = targetEye != null ? toTarget.Length() : HazardConfig.SearchRadiusBlocks;
        if (TryPlan(body, direction, distance, chunks)
            && TryFollow(body, direction, HazardConfig.WaypointReachBlocks, chunks, out along))
            return Detour(along * pace);
        return Vector3.Zero;
    }

    /// <summary>
    /// Where a hopper that wants to get to <paramref name="target"/> lands next: the target itself while a hop of
    /// <paramref name="reach"/> blocks toward it comes down on good ground, else a cell of the way round (or out of the
    /// harm it sits in), at most a hop away. Null to sit this hop out. The owner runs the clocks (<see cref="Tick"/>).
    /// </summary>
    public Vector3? Landing(in HazardBody body, Vector3 target, float reach, ChunkManager chunks)
    {
        if (StandsInHarm(body, chunks) || _escaping)
            return TryLeaveHarm(body, footed: true, chunks, out _) ? HopAlong(body, reach) : target;

        var to = new Vector3(target.X - body.Feet.X, 0f, target.Z - body.Feet.Z);
        var distance = to.Length();
        if (distance < 1e-3f) return null;
        var direction = to / distance;
        if (TryFollow(body, direction, HazardConfig.HopReachBlocks, chunks, out _)) return HopAlong(body, reach);
        if (!HarmProbe.IsClosed(body, direction, reach + body.HalfWidth, chunks, target)) return target;
        return TryPlan(body, direction, distance, chunks) ? HopAlong(body, reach) : null;
    }

    /// <summary>Whether the body stood in harm at the last check, one every <see cref="HazardConfig.HarmCheckSeconds"/>.</summary>
    public bool StandsInHarm(in HazardBody body, ChunkManager chunks)
    {
        if (_harmCheck > 0f) return _inHarm;
        _harmCheck = HazardConfig.HarmCheckSeconds;
        _inHarm = HarmProbe.Hurts(body, body.Feet, chunks);
        return _inHarm;
    }

    /// <summary>Advances the clocks by one frame; <see cref="Steer"/> does it itself, a hopper's owner calls it.</summary>
    public void Tick(float deltaTime)
    {
        OnDetour = false;
        GaveUp = false;
        _harmCheck -= deltaTime;
        _cooldown -= deltaTime;
        _slideLeft -= deltaTime;
        _pathAge += deltaTime;
        _pathIdle += deltaTime;
    }

    private Vector3 Detour(Vector3 move)
    {
        OnDetour = true;
        return move;
    }

    // The way out of harm, planned when there is none yet and kept to its end, a cell of good ground, so the body does
    // not stop with its heels in the fire. A body that climbed out has not arrived while it is still in the air: it keeps to
    // the last cell until it lands, or a chase would turn it round over the edge and drop it back in. False when none is
    // known: it then goes where it likes.
    private bool TryLeaveHarm(in HazardBody body, bool footed, ChunkManager chunks, out Vector3 way)
    {
        if (!_escaping) Drop();
        if (_pathIdle <= HazardConfig.PathStallSeconds)
        {
            if (TryAdvance(body, HazardConfig.WaypointReachBlocks, out way)) return true;
            if (_escaping && !footed)
            {
                var left = Flat(_path[^1] - body.Feet);
                way = left.Length() > ArrivedBlocks ? Vector3.Normalize(left) : Vector3.Zero;
                return true;
            }
        }
        way = Vector3.Zero;
        Drop();
        if (!_inHarm || _cooldown > 0f || !TakeSearch(chunks)) return false;
        if (!HazardSearch.Shared.TryEscape(body, chunks, _path))
        {
            Failed();
            return false;
        }
        Begin(escaping: true);
        return TryAdvance(body, HazardConfig.WaypointReachBlocks, out way);
    }

    // The next step of the way being followed; false (the way dropped) once it ended, went stale or its next cell turned bad
    private bool TryFollow(in HazardBody body, Vector3 direction, float reach, ChunkManager chunks, out Vector3 along)
    {
        along = Vector3.Zero;
        if (_path.Count == 0) return false;
        if (TryAdvance(body, reach, out along) && !IsStale(body, direction)
            && !HarmProbe.Hurts(body, _path[_next], chunks))
            return true;
        Drop();
        return false;
    }

    // Too old, stuck on the way to its next cell, or leading where the mob no longer wants to go
    private bool IsStale(in HazardBody body, Vector3 direction)
    {
        if (_pathAge > HazardConfig.PathMaxSeconds || _pathIdle > HazardConfig.PathStallSeconds) return true;
        var toEnd = Flat(_path[^1] - body.Feet);
        return toEnd.LengthSquared() > 1f
               && Vector3.Dot(Vector3.Normalize(toEnd), direction) < HazardConfig.StaleCosine;
    }

    // Moves past the cells already reached and answers the horizontal unit direction to the next one
    private bool TryAdvance(in HazardBody body, float reach, out Vector3 along)
    {
        along = Vector3.Zero;
        for (var i = Math.Min(_path.Count - 1, _next + LookAhead); i >= _next; i--)
        {
            if (Flat(_path[i] - body.Feet).LengthSquared() > reach * reach) continue;
            _next = i + 1;
            _pathIdle = 0f;
            break;
        }
        if (_next >= _path.Count) return false;
        along = Vector3.Normalize(Flat(_path[_next] - body.Feet));
        return true;
    }

    private bool TryPlan(in HazardBody body, Vector3 direction, float distance, ChunkManager chunks)
    {
        if (_cooldown > 0f || !TakeSearch(chunks)) return false;
        if (!HazardSearch.Shared.TryRound(body, direction, distance, chunks, _path))
        {
            Failed();
            return false;
        }
        Begin(escaping: false);
        return true;
    }

    // Aside from the way it runs, the side that was open first kept for a while so it does not dither at the edge
    private bool TrySlide(in HazardBody body, Vector3 direction, float look, ChunkManager chunks, out Vector3 aside)
    {
        aside = _slide;
        if (_slideLeft > 0f && !HarmProbe.IsClosed(body, _slide, look, chunks, null)) return true;
        _slideLeft = 0f;
        foreach (var turn in SlideTurns)
        {
            var (sin, cos) = MathF.SinCos(turn);
            aside = new Vector3(direction.X * cos - direction.Z * sin, 0f, direction.X * sin + direction.Z * cos);
            if (HarmProbe.IsClosed(body, aside, look, chunks, null)) continue;
            _slide = aside;
            _slideLeft = HazardConfig.SlideSeconds;
            return true;
        }
        return false;
    }

    // The farthest of the next cells of the way within a hop, so a big slime skips some
    private Vector3 HopAlong(in HazardBody body, float reach)
    {
        for (var i = _path.Count - 1; i > _next; i--)
            if (Flat(_path[i] - body.Feet).LengthSquared() <= reach * reach)
                return _path[i];
        return _path[_next];
    }

    private static bool TakeSearch(ChunkManager chunks) => chunks.HazardSearches?.TryTake() ?? true;

    private void Begin(bool escaping)
    {
        _next = 0;
        _pathAge = 0f;
        _pathIdle = 0f;
        _failures = 0;
        _escaping = escaping;
    }

    private void Failed()
    {
        GaveUp = true;
        _cooldown = HazardConfig.RetrySeconds * (1 << Math.Min(_failures++, HazardConfig.RetryDoublings));
    }

    private void Drop()
    {
        _path.Clear();
        _next = 0;
        _escaping = false;
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
}
