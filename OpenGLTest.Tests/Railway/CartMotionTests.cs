using System;
using System.Numerics;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>The rules of a cart's motion (<see cref="CartMotion"/>, <see cref="CartClock"/>).</summary>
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
    public void ACartInUnloadedChunksWaits()
    {
        var graph = new TrackGraph();
        var slope = Straight(graph, new Vector3(0f, 70f, 0f), new Vector3(20f, 64f, 0f));
        var cart = CartOn(graph, slope, 1f);
        var before = cart.Position;

        Run(cart, graph, new StubWorld { Loaded = false }, 2f);

        Assert.Equal(before, cart.Position);
    }
}
