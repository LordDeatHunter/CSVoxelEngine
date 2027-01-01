using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.VisualTest;

/// <summary>
/// The railway's scenario ops, so a track scene is built exactly rather than by aiming clicks: <c>track</c> lays a span by
/// the player's rules from a ground point (or the track end there) leaving along a yaw to another point, and fails the
/// run with the rule's reason when they refuse it; <c>cart</c> sets a cart on the span nearest a point; <c>ride</c> seats
/// the player in the nearest cart; <c>cartspeed</c> sets the nearest cart rolling.
/// </summary>
internal static class ScenarioRails
{
    /// <summary>
    /// Lays a span from <paramref name="from"/> (yaw in degrees, 0 = +X) to <paramref name="to"/>; with
    /// <paramref name="embankment"/> a block, the ground under the span is first built up with it, a cell under the bed
    /// all along, so a climbing span runs up a hill of its own.
    /// </summary>
    public static string Track(World world, Vector3 from, float yawDegrees, Vector3 to, bool old, string? embankment)
    {
        var rail = world.Railway;
        var start = TrackPlanner.StartAt(rail.Graph, from, MathUtils.ToRadians(yawDegrees));
        var chunks = world.GetChunkManager();
        var plan = TrackPlanner.Plan(rail.Graph, start, to, TrackTerrain.Of(chunks), TrackLimits.Current);
        if (embankment != null)
        {
            Embank(chunks, plan.Curve, ContentRegistry.Require(embankment));
            plan = TrackPlanner.Plan(rail.Graph, start, to, TrackTerrain.Of(chunks), TrackLimits.Current);
        }
        if (!plan.Ok) throw new InvalidOperationException($"track {from} -> {to}: {plan.Reason}");
        var span = TrackPlanner.Lay(rail.Graph, plan, old ? TrackLook.Old : TrackLook.New)
                   ?? throw new InvalidOperationException($"track {from} -> {to}: its ends are gone");
        return $"span {span.Id}, {span.Length:0.0} blocks, {plan.Rails} rails";
    }

    // Fills every column under the curve (and one cell to each side) from under the bed's clearance down to the ground
    private static void Embank(ChunkManager chunks, TrackCurve curve, ushort block)
    {
        var terrain = TrackTerrain.Of(chunks);
        // A side cell under one sample may be a cell the bed itself passes lower down a turning climb: leave those free
        var bed = new HashSet<(int, int, int)>();
        for (var i = 0; i <= curve.Segments; i++)
        {
            var (x, y, z) = (curve.Sample(i) + new Vector3(0f, TrackRules.ClearanceLift, 0f)).BlockCell();
            bed.Add((x, y, z));
            bed.Add((x, y + 1, z));
            bed.Add((x, y + 2, z));
        }
        for (var i = 0; i <= curve.Segments; i++)
        {
            var point = curve.Sample(i);
            var direction = curve.DirectionAt(curve.Length * i / curve.Segments);
            var side = Vector3.Normalize(new Vector3(-direction.Z, 0f, direction.X));
            foreach (var offset in (ReadOnlySpan<float>)[-1f, 0f, 1f])
            {
                // The highest cell the bed leaves free (TrackRules keeps clear from TrackRules.ClearanceLift up)
                var (x, top, z) = (point + side * offset + new Vector3(0f, TrackRules.ClearanceLift - 1f, 0f)).BlockCell();
                for (var y = top; y > top - 24 && terrain.Solid(x, y, z) == false; y--)
                    if (!bed.Contains((x, y, z)))
                        chunks.ChunkAt(x, y, z)?.PlaceBlockAt(new Vector3(x, y, z), block, chunks);
            }
        }
    }

    /// <summary>Sets a cart on the span nearest <paramref name="near"/>.</summary>
    public static Cart PlaceCart(World world, Vector3 near, CartKind kind)
    {
        var rail = world.Railway;
        var (span, along) = Nearest(rail.Graph, near);
        var cart = rail.Carts.Add(kind, rail.Graph, span, along) ?? throw new InvalidOperationException("no room for a cart");
        if (kind == CartKind.Chest) cart.Chest = new Simulation.Chests.ChestState(RailConfig.ChestCartSlots);
        return cart;
    }

    /// <summary>Seats the player in the cart nearest it.</summary>
    public static void Ride(World world)
    {
        var cart = NearestCart(world) ?? throw new InvalidOperationException("ride: no cart");
        if (!world.Railway.Riding.Seat(cart, Cart.LocalRider))
            throw new InvalidOperationException("ride: the player cannot sit now");
    }

    /// <summary>Sets the cart nearest the player rolling at <paramref name="speed"/> (signed, toward its span's B).</summary>
    public static void Speed(World world, float speed)
    {
        var cart = NearestCart(world) ?? throw new InvalidOperationException("cartspeed: no cart");
        cart.Speed = speed;
    }

    private static Cart? NearestCart(World world) =>
        world.Railway.Carts.Carts.MinBy(c => Vector3.DistanceSquared(c.Position, world.Camera.Position));

    private static (TrackSpan Span, float Along) Nearest(TrackGraph graph, Vector3 near)
    {
        TrackSpan? best = null;
        var bestAlong = 0f;
        var bestDistance = float.MaxValue;
        foreach (var span in graph.Spans.Values)
            for (var i = 0; i <= span.Curve.Segments; i++)
            {
                var distance = Vector3.DistanceSquared(span.Curve.Sample(i), near);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = span;
                bestAlong = span.Length * i / span.Curve.Segments;
            }
        return (best ?? throw new InvalidOperationException("cart: no track"), bestAlong);
    }
}
