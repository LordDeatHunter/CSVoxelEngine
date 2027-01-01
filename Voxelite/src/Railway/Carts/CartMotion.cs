using System;
using System.Numerics;

namespace VoxelEngine.Railway.Carts;

/// <summary>
/// One fixed step of a cart on the track graph (<see cref="RailConfig.StepsPerSecond"/>), the same on the server and
/// every client: a slope pulls it down (gravity times the slope's sine, so a hill trades height for speed and back),
/// rolling friction and drag slow it, a track drive beside it pushes it to the drive's speed or, unpowered, brakes it,
/// and its rider pushes slowly (W) or brakes (S). No cart goes faster than <see cref="RailConfig.MaxSpeed"/>. It rolls
/// over the end of a span onto the next span of the node's far side: a switch sends it the way it is set, or the way its
/// rider steers. At the end of track it stops (bouncing back off a buffer stop); too fast without one, it tips its rider
/// off (<see cref="Cart.Tipped"/>). Its lean follows the turn it rolls through. A cart in unloaded chunks waits.
/// GL-free.
/// </summary>
public static class CartMotion
{
    /// <summary>One step of <paramref name="dt"/> seconds. False when the cart's span is gone (the caller derails it).</summary>
    public static bool Step(Cart cart, TrackGraph graph, ICartWorld world, float dt)
    {
        if (graph.Span(cart.SpanId) is not { } span) return false;
        cart.Previous = (cart.Position, cart.Forward, cart.Lean);
        if (!world.IsLoaded(cart.Position)) return true;

        var along = span.Curve.DirectionAt(cart.Distance);
        var speed = cart.Speed;
        speed += -RailConfig.Gravity * along.Y * dt;
        speed = ApplyDrive(speed, world.DriveAt(cart.Position, along), dt);
        speed = ApplyRider(cart, speed, along, dt);
        speed = Slow(speed, dt);
        cart.Speed = Math.Clamp(speed, -RailConfig.MaxSpeed, RailConfig.MaxSpeed);

        var yawBefore = TrackHeading.YawOf(cart.Forward);
        Advance(cart, graph, world, cart.Speed * dt);
        Pose(cart, graph);
        var yawRate = TrackHeading.Turn(yawBefore, TrackHeading.YawOf(cart.Forward)) / dt;
        // The pull out of the curve, in the frame of a cart facing its span's B: speed times turn rate
        var lateral = MathF.Abs(cart.Speed) * yawRate * MathF.Sign(cart.Speed == 0f ? 1f : cart.Speed);
        var target = Math.Clamp(MathF.Atan2(lateral, RailConfig.Gravity) * RailConfig.LeanShare, -RailConfig.MaxLean,
            RailConfig.MaxLean);
        cart.Lean += (target - cart.Lean) * Math.Min(1f, RailConfig.LeanRate * dt);
        return true;
    }

    /// <summary>Sets a cart on a span at a distance from its node A, standing still.</summary>
    public static void Place(Cart cart, TrackGraph graph, TrackSpan span, float distance)
    {
        cart.SpanId = span.Id;
        cart.Distance = Math.Clamp(distance, 0f, span.Length);
        cart.Speed = 0f;
        Pose(cart, graph);
        cart.SettlePose();
    }

    /// <summary>Recomputes a cart's position and direction from its span and distance.</summary>
    public static void Pose(Cart cart, TrackGraph graph)
    {
        if (graph.Span(cart.SpanId) is not { } span) return;
        cart.Position = span.Curve.PointAt(cart.Distance);
        cart.Forward = span.Curve.DirectionAt(cart.Distance);
    }

    /// <summary>
    /// Moves a cart <paramref name="blocks"/> along the track (signed, + toward its span's B), over node after node; it
    /// stops at the end of track. Its speed's sign follows each span it rolls onto.
    /// </summary>
    public static void Advance(Cart cart, TrackGraph graph, ICartWorld world, float blocks)
    {
        if (graph.Span(cart.SpanId) is not { } span) return;
        var distance = cart.Distance + blocks;
        // A long step crosses a few short spans at most; the bound stops a loop of zero-length spans
        for (var hop = 0; hop < 16 && (distance > span.Length || distance < 0f); hop++)
        {
            var atB = distance > span.Length;
            var over = atB ? distance - span.Length : -distance;
            var (nodeId, sign) = span.EndOf(atB);
            var arriving = (atB ? 1f : -1f) * span.Curve.DirectionAt(atB ? span.Length : 0f);
            if (graph.Node(nodeId) is not { } node || NextSpan(graph, node, -sign, arriving, cart.Input.Steer) is not { } next)
            {
                distance = atB ? span.Length : 0f;
                EndOfTrack(cart, world, atB ? span.Curve.End : span.Curve.Start);
                break;
            }
            var entersAtA = next.NodeA == nodeId && next.SignA == -sign;
            var moving = MathF.Abs(cart.Speed);
            span = next;
            distance = entersAtA ? over : next.Length - over;
            cart.Speed = entersAtA ? moving : -moving;
        }
        cart.SpanId = span.Id;
        cart.Distance = Math.Clamp(distance, 0f, span.Length);
    }

    /// <summary>
    /// The span a cart arriving at <paramref name="node"/> along <paramref name="arriving"/> goes on to, on side
    /// <paramref name="sign"/>: the one a switch is set to, or with <paramref name="steer"/> the leftmost (-1) or rightmost
    /// (+1) way. Null at the end of track.
    /// </summary>
    public static TrackSpan? NextSpan(TrackGraph graph, TrackNode node, int sign, Vector3 arriving, int steer)
    {
        var side = node.Side(sign);
        if (side.Count == 0) return null;
        if (side.Count == 1 || steer == 0) return graph.Span(node.Selected(sign));
        var arrivingYaw = TrackHeading.YawOf(arriving);
        TrackSpan? best = null;
        var bestTurn = 0f;
        foreach (var id in side)
        {
            if (graph.Span(id) is not { } candidate) continue;
            var turn = TrackHeading.Turn(arrivingYaw, TrackHeading.YawOf(LeavingDirection(candidate, node.Id)));
            if (best != null && (steer > 0 ? turn <= bestTurn : turn >= bestTurn)) continue;
            best = candidate;
            bestTurn = turn;
        }
        return best;
    }

    /// <summary>The way a cart leaving <paramref name="nodeId"/> into <paramref name="span"/> heads a little way in (where
    /// the branches of a switch have parted).</summary>
    public static Vector3 LeavingDirection(TrackSpan span, int nodeId)
    {
        var into = MathF.Min(span.Length * 0.5f, 3f);
        return span.NodeA == nodeId
            ? span.Curve.PointAt(into) - span.Curve.Start
            : span.Curve.PointAt(span.Length - into) - span.Curve.End;
    }

    // A buffer stop throws a cart back a little; without one a fast cart tips its rider off and every cart stops
    private static void EndOfTrack(Cart cart, ICartWorld world, Vector3 end)
    {
        if (world.IsBufferAt(end))
        {
            cart.Speed = -cart.Speed * RailConfig.BufferBounce;
            return;
        }
        if (MathF.Abs(cart.Speed) > RailConfig.TipSpeed) cart.Tipped = true;
        cart.Speed = 0f;
    }

    private static float ApplyDrive(float speed, CartDrive drive, float dt)
    {
        if (!drive.Present) return speed;
        if (!drive.Powered) return Toward(speed, 0f, RailConfig.DriveBrakeDecel * dt);
        var way = drive.Way != 0 ? drive.Way : MathF.Abs(speed) > 0.05f ? MathF.Sign(speed) : 0f;
        // A drive pushes up to its speed and never holds back a cart already going faster its way
        if (way == 0f || speed * way >= drive.Speed) return speed;
        return Math.Min(speed * way + RailConfig.DriveAccel * dt, drive.Speed) * way;
    }

    private static float ApplyRider(Cart cart, float speed, Vector3 along, float dt)
    {
        if (cart.Rider == 0 || cart.Input.Push == 0) return speed;
        if (cart.Input.Push < 0) return Toward(speed, 0f, RailConfig.BrakeDecel * dt);
        var way = MathF.Abs(speed) > 0.05f ? MathF.Sign(speed) : Vector3.Dot(cart.RiderLook, along) >= 0f ? 1f : -1f;
        if (speed * way >= RailConfig.PushMaxSpeed) return speed;
        return Math.Min(speed * way + RailConfig.PushAccel * dt, RailConfig.PushMaxSpeed) * way;
    }

    // Rolling friction and drag, never past a stand
    private static float Slow(float speed, float dt)
    {
        var loss = (RailConfig.Friction + RailConfig.Drag * speed * speed) * dt;
        return Toward(speed, 0f, loss);
    }

    private static float Toward(float value, float target, float step) =>
        value < target ? Math.Min(value + step, target) : Math.Max(value - step, target);
}
