using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Electricity;

namespace VoxelEngine.Entities.Wildlife.Perching;

/// <summary>
/// What a bird looking for a rest asks of its world: a free seat on a wire near it, whether another bird of the
/// <paramref name="flock"/> already has a place, and whether a wire hangs near one. Asked about once a rest, and only of
/// the wires in the coarse blocks of space around it (<see cref="WireGraph.Near"/>). Authoritative side, main thread only.
/// </summary>
internal sealed class PerchFinder(WireGraph graph, IReadOnlyList<Animal> flock)
{
    private readonly HashSet<int> _near = [];

    /// <summary>
    /// A seat on a wire within <see cref="WildlifeConfig.FlyerPerchSearchRadiusBlocks"/> of <paramref name="bird"/>: clear of
    /// blocks, of the wire's ends and of the seats other birds sit on or fly to, and rather beside another bird than alone.
    /// Null when there is none. Nothing tells the bird whether the wire is live.
    /// </summary>
    public WireFoothold? Wire(FlyingAnimal bird, ChunkManager chunks)
    {
        if (graph.Spans.Count == 0) return null;
        const float reach = WildlifeConfig.FlyerPerchSearchRadiusBlocks;
        _near.Clear();
        graph.Near(bird.Position, new Vector3(reach), 0f, _near);

        WireFoothold? best = null;
        var bestScore = float.PositiveInfinity;
        foreach (var id in _near)
        {
            var span = graph.Spans[id];
            var curve = span.Curve;
            var flat = new Vector2(curve.To.X - curve.From.X, curve.To.Z - curve.From.Z).Length();
            for (var at = WildlifeConfig.WireSeatEndBlocks; at <= flat - WildlifeConfig.WireSeatEndBlocks; at += WildlifeConfig.WireSeatStepBlocks)
            {
                var point = curve.PointAt(at / flat) + new Vector3(0f, span.Thickness * 0.5f, 0f);
                var distance = Vector3.Distance(point, bird.Position);
                if (distance > reach || MathF.Abs(SlopeAt(curve, at / flat, flat)) > WildlifeConfig.WireSeatMaxSlope) continue;
                if (RoomBeside(bird, point) is not { } company) continue;
                var score = distance * 0.3f + Random.Shared.NextSingle() * 4f
                            - (company < WildlifeConfig.WireCompanyBlocks ? WildlifeConfig.WireCompanyBonus : 0f);
                if (score >= bestScore || !HasRoom(bird, point, chunks)) continue;
                bestScore = score;
                best = new WireFoothold(graph, span, point, FacingAcross(curve));
            }
        }
        return best;
    }

    /// <summary>Whether another bird sits on, or flies to, a place too near <paramref name="point"/> for
    /// <paramref name="bird"/> to have it too.</summary>
    public bool IsTaken(FlyingAnimal bird, Vector3 point) => RoomBeside(bird, point) == null;

    /// <summary>Whether a wire, of any kind, hangs within <see cref="WildlifeConfig.WireShyBlocks"/> of
    /// <paramref name="point"/>: too near for a bird that learned what one does.</summary>
    public bool IsNearWire(Vector3 point)
    {
        _near.Clear();
        graph.Near(point, Vector3.Zero, WildlifeConfig.WireShyBlocks, _near);
        foreach (var id in _near)
            if (graph.Spans[id].Curve.ComesWithin(WildlifeConfig.WireShyBlocks, point, Vector3.Zero))
                return true;
        return false;
    }

    // How far the nearest other bird's place is, or null when it leaves no room
    private float? RoomBeside(FlyingAnimal bird, Vector3 point)
    {
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < flock.Count; i++)
        {
            if (flock[i] is not FlyingAnimal { IsDying: false, RestingPoint: { } taken } other || ReferenceEquals(other, bird)) continue;
            var apart = Vector3.Distance(taken, point);
            if (apart < (other.BodyHalfWidth + bird.BodyHalfWidth) * WildlifeConfig.PerchSpacingShare) return null;
            nearest = MathF.Min(nearest, apart);
        }
        return nearest;
    }

    private static bool HasRoom(FlyingAnimal bird, Vector3 point, ChunkManager chunks)
    {
        var (x, y, z) = point.BlockCell();
        var half = new Vector3(bird.BodyHalfWidth, bird.BodyHalfHeight, bird.BodyHalfWidth);
        return chunks.ChunkAt(x, y, z) != null
               && !BoxSweep.IsColliding(point + new Vector3(0f, half.Y + 0.01f, 0f), half, chunks);
    }

    // How steeply the line climbs where it is a share t along, in blocks a block
    private static float SlopeAt(WireCurve curve, float t, float flat) =>
        (curve.To.Y - curve.From.Y - 4f * curve.Sag * (1f - 2f * t)) / flat;

    // Across the wire, one way or the other, and never quite squarely
    private static float FacingAcross(WireCurve curve)
    {
        var along = curve.To - curve.From;
        var side = Random.Shared.Next(2) == 0 ? 1f : -1f;
        return MathF.Atan2(along.Z * side, -along.X * side) + (Random.Shared.NextSingle() - 0.5f) * WildlifeConfig.WireSeatTurnRadians;
    }
}
