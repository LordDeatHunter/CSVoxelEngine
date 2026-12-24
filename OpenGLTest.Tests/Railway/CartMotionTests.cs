using System;
using System.Numerics;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>
/// The rules of a cart's motion (<see cref="CartMotion"/>, <see cref="CartClock"/>): a hill trades height for speed and
/// never gives more than the drop, nothing runs away past the top speed, friction stops a cart on the flat, the motion is
/// the same at any frame rate, switches send a cart the way they are set or its rider steers, the end of track stops a
/// cart (a buffer throws it back, too fast without one tips its rider), drives push and brake, and a cart in unloaded
/// chunks waits.
/// </summary>
public sealed class CartMotionTests
{
    private sealed class StubWorld : ICartWorld
    {
        public bool Loaded = true;
        public bool Buffer;
        public Func<Vector3, CartDrive> Drive = _ => CartDrive.None;
        public bool IsLoaded(Vector3 point) => Loaded;
        public CartDrive DriveAt(Vector3 point, Vector3 along) => Drive(point);
        public bool IsBufferAt(Vector3 end) => Buffer;
    }

    // A straight run from a to b (a heading toward b, its grade the chord's), laid as one span
    private static TrackSpan Straight(TrackGraph graph, Vector3 a, Vector3 b, TrackNode? from = null)
    {
        var chord = b - a;
        var run = chord.FlattenY().Length();
        var yaw = TrackHeading.YawOf(chord);
        var start = from ?? graph.AddNode(a, yaw, chord.Y / run);
        var end = graph.AddNode(b, yaw, chord.Y / run);
        return graph.AddSpan(start, 1, end, -1, TrackLook.New, 1);
    }

    private static Cart CartOn(TrackGraph graph, TrackSpan span, float distance)
    {
        var cart = new Cart(1, CartKind.Plain);
        CartMotion.Place(cart, graph, span, distance);
        return cart;
    }

    private static void Run(Cart cart, TrackGraph graph, ICartWorld world, float seconds, Action? afterStep = null)
    {
        for (var t = 0f; t < seconds; t += CartClock.StepSeconds)
        {
            CartMotion.Step(cart, graph, world, CartClock.StepSeconds);
            afterStep?.Invoke();
        }
    }

    [Fact]
    public void AHillTradesHeightForSpeedAndNeverGivesMoreThanTheDrop()
    {
        var graph = new TrackGraph();
        var top = new Vector3(0f, 74f, 0f);
        var slope = Straight(graph, top, new Vector3(24f, 66f, 0f));
        var flat = Straight(graph, slope.Curve.End, new Vector3(40f, 66f, 0f), graph.Node(slope.NodeB));
        var cart = CartOn(graph, slope, 0.01f);
        var world = new StubWorld();
        var peak = 0f;

        Run(cart, graph, world, 6f, () =>
        {
            var drop = top.Y - cart.Position.Y;
            var bound = MathF.Sqrt(2f * RailConfig.Gravity * MathF.Max(drop, 0f)) + 0.05f;
            Assert.True(MathF.Abs(cart.Speed) <= bound, $"speed {cart.Speed} after a drop of {drop}");
            peak = MathF.Max(peak, MathF.Abs(cart.Speed));
        });

        Assert.True(peak > 3f, $"it barely rolled: {peak}");
        Assert.Equal(flat.Id, cart.SpanId);
    }

    [Fact]
    public void NoHillRunsACartPastTheTopSpeed()
    {
        var graph = new TrackGraph();
        TrackNode? last = null;
        var at = new Vector3(0f, 300f, 0f);
        TrackSpan first = null!;
        for (var i = 0; i < 12; i++)
        {
            var next = at + new Vector3(30f, -15f, 0f);
            var span = Straight(graph, at, next, last);
            if (i == 0) first = span;
            last = graph.Node(span.NodeB);
            at = next;
        }
        var cart = CartOn(graph, first, 0.01f);

        Run(cart, graph, new StubWorld(), 20f, () => Assert.True(MathF.Abs(cart.Speed) <= RailConfig.MaxSpeed + 1e-3f));
    }

    [Fact]
    public void FrictionStopsAPushedCartOnTheFlat()
    {
        var graph = new TrackGraph();
        var span = Straight(graph, new Vector3(0f, 64f, 0f), new Vector3(30f, 64f, 0f));
        var cart = CartOn(graph, span, 1f);
        cart.Speed = 3f;

        Run(cart, graph, new StubWorld(), 20f);

        Assert.Equal(0f, cart.Speed);
        Assert.InRange(cart.Distance, 2f, span.Length - 0.01f);
    }

    [Fact]
    public void TheMotionIsTheSameAtThirtyAndTwoHundredFortyFramesASecond()
    {
        Vector3 RunAt(float fps)
        {
            var graph = new TrackGraph();
            var slope = Straight(graph, new Vector3(0f, 70f, 0f), new Vector3(20f, 64f, 0f));
            var cart = CartOn(graph, slope, 0.5f);
            var clock = new CartClock();
            var world = new StubWorld();
            for (var frame = 0; frame < (int)(fps * 2f); frame++)
                for (var steps = clock.Advance(1f / fps); steps > 0; steps--)
                    CartMotion.Step(cart, graph, world, CartClock.StepSeconds);
            return cart.Position;
        }

        Assert.True(Vector3.Distance(RunAt(30f), RunAt(240f)) < 0.05f);
    }

    [Fact]
    public void ACartGoesTheWayTheSwitchIsSetUnlessItsRiderSteers()
    {
        var graph = new TrackGraph();
        var trunk = Straight(graph, new Vector3(0f, 64f, 0f), new Vector3(10f, 64f, 0f));
        var fork = graph.Node(trunk.NodeB)!;
        var straight = Straight(graph, fork.Position, new Vector3(30f, 64f, 0f), fork);
        // A branch bearing right (toward +Z, the turn a right steer takes)
        var rightEnd = graph.AddNode(new Vector3(26f, 64f, 8f), TrackHeading.YawOf(new Vector3(1f, 0f, 1f)), 0f);
        var branch = graph.AddSpan(fork, 1, rightEnd, -1, TrackLook.New, 1);

        Cart Roll(int steer)
        {
            var cart = CartOn(graph, trunk, 8f);
            cart.Speed = 4f;
            cart.Rider = 7;
            cart.Input = new CartInput(0, (sbyte)steer);
            Run(cart, graph, new StubWorld(), 1.5f);
            return cart;
        }

        graph.SetSwitch(fork.Id, 1, straight.Id);
        Assert.Equal(straight.Id, Roll(0).SpanId);
        Assert.Equal(branch.Id, Roll(1).SpanId);
        Assert.Equal(straight.Id, Roll(-1).SpanId);
        graph.SetSwitch(fork.Id, 1, branch.Id);
        Assert.Equal(branch.Id, Roll(0).SpanId);
    }

    [Fact]
    public void TheEndOfTrackStopsACartTipsAFastRiderAndABufferThrowsItBack()
    {
        var graph = new TrackGraph();
        var span = Straight(graph, new Vector3(0f, 64f, 0f), new Vector3(10f, 64f, 0f));

        var slow = CartOn(graph, span, 8f);
        slow.Speed = 2f;
        Run(slow, graph, new StubWorld(), 2f);
        Assert.Equal(span.Length, slow.Distance, 3);
        Assert.False(slow.Tipped);

        var fast = CartOn(graph, span, 8f);
        fast.Speed = RailConfig.TipSpeed + 3f;
        CartMotion.Step(fast, graph, new StubWorld(), CartClock.StepSeconds * 30);
        Assert.True(fast.Tipped);
        Assert.Equal(0f, fast.Speed);

        var buffered = CartOn(graph, span, 8f);
        buffered.Speed = RailConfig.TipSpeed + 3f;
        CartMotion.Step(buffered, graph, new StubWorld { Buffer = true }, CartClock.StepSeconds * 30);
        Assert.False(buffered.Tipped);
        Assert.True(buffered.Speed < 0f, "a buffer stop throws the cart back the way it came");
    }

    [Fact]
    public void APoweredDrivePushesAStandingCartAndAnUnpoweredOneBrakesAMovingOne()
    {
        var graph = new TrackGraph();
        var span = Straight(graph, new Vector3(0f, 64f, 0f), new Vector3(30f, 64f, 0f));

        var pushed = CartOn(graph, span, 2f);
        Run(pushed, graph, new StubWorld { Drive = p => p.X < 4f ? new CartDrive(true, true, RailConfig.DriveSpeed, 1) : CartDrive.None }, 1f);
        Assert.True(pushed.Speed > 1f, $"a powered drive pushed it to {pushed.Speed}");

        var braked = CartOn(graph, span, 2f);
        braked.Speed = 6f;
        Run(braked, graph, new StubWorld { Drive = _ => new CartDrive(true, false, 0f, 0) }, 1f);
        Assert.Equal(0f, braked.Speed);
    }

    [Fact]
    public void ACartInUnloadedChunksWaits()
    {
        var graph = new TrackGraph();
        var slope = Straight(graph, new Vector3(0f, 70f, 0f), new Vector3(20f, 64f, 0f));
        var cart = CartOn(graph, slope, 1f);
        var before = cart.Position;

        Run(cart, graph, new StubWorld { Loaded = false }, 2f);

        Assert.Equal(before, cart.Position);
    }

    [Fact]
    public void ACartWhoseSpanIsGoneReportsIt()
    {
        var graph = new TrackGraph();
        var span = Straight(graph, new Vector3(0f, 64f, 0f), new Vector3(10f, 64f, 0f));
        var cart = CartOn(graph, span, 1f);
        graph.RemoveSpan(span.Id);

        Assert.False(CartMotion.Step(cart, graph, new StubWorld(), CartClock.StepSeconds));
    }

    [Fact]
    public void TheRiderPushesSlowlyAndBrakes()
    {
        var graph = new TrackGraph();
        var span = Straight(graph, new Vector3(0f, 64f, 0f), new Vector3(30f, 64f, 0f));
        var cart = CartOn(graph, span, 15f);
        cart.Rider = 3;
        cart.RiderLook = -Vector3.UnitX;
        cart.Input = new CartInput(1, 0);

        Run(cart, graph, new StubWorld(), 3f);
        // From a stand it goes the way the rider looks, and no faster than a push
        Assert.True(cart.Speed < 0f);
        Assert.True(MathF.Abs(cart.Speed) <= RailConfig.PushMaxSpeed + 1e-3f);

        cart.Input = new CartInput(-1, 0);
        Run(cart, graph, new StubWorld(), 1f);
        Assert.Equal(0f, cart.Speed);
    }
}
