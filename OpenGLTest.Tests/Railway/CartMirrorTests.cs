using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>
/// A client's carts (<see cref="CartManager"/> as a mirror): between the server's snapshots a watched cart moves on
/// smoothly, never jumping more in a frame than its own speed carries it, and stays close behind the server's cart.
/// </summary>
public sealed class CartMirrorTests
{
    private sealed class FlatWorld : ICartWorld
    {
        public bool IsLoaded(Vector3 point) => true;
        public CartDrive DriveAt(Vector3 point, Vector3 along) => CartDrive.None;
        public bool IsBufferAt(Vector3 end) => false;
    }

    [Theory]
    [InlineData(30, 0.05f)]
    [InlineData(144, 0.05f)]
    [InlineData(60, 0.15f)]
    public void AWatchedCartMovesSmoothlyBetweenSnapshotsAndKeepsUp(int framesPerSecond, float snapshotSeconds)
    {
        // One straight line, the same on both sides
        var graph = new TrackGraph();
        var a = graph.AddNode(new Vector3(0f, 70f, 0f), 0f, 0f);
        var b = graph.AddNode(new Vector3(30f, 70f, 0f), 0f, 0f);
        var line = graph.AddSpan(a, 1, b, -1, TrackLook.New, 15);
        var world = new FlatWorld();
        var server = new CartManager(mirror: false);
        var client = new CartManager(mirror: true);
        var cart = server.Add(CartKind.Plain, graph, line, 2f)!;
        cart.Speed = 8f;

        var dt = 1f / framesPerSecond;
        var sinceSnapshot = float.MaxValue;
        Vector3? last = null;
        var worstJump = 0f;
        for (var t = 0f; t < 2.5f; t += dt)
        {
            server.Update(dt, graph, world, null, null);
            sinceSnapshot += dt;
            if (sinceSnapshot >= snapshotSeconds)
            {
                client.ApplySnapshot(server.Carts.Select(CartSnapshot.Of).ToList(), graph);
                sinceSnapshot = 0f;
            }
            client.Update(dt, graph, world, null, null);
            var mirrored = client.Find(cart.Id)!;
            var at = mirrored.PoseAt(client.Blend).Position;
            if (last is { } before) worstJump = MathF.Max(worstJump, Vector3.Distance(at, before) / MathF.Max(cart.Speed * dt, 1e-3f));
            last = at;
        }

        // No frame moves the drawn cart much more than its speed would, and it is never far behind the server's
        Assert.True(worstJump < 2f, $"the mirrored cart jumped {worstJump:0.00} times its frame's travel");
        var drawn = client.Find(cart.Id)!.PoseAt(client.Blend).Position;
        Assert.True(Vector3.Distance(drawn, cart.PoseAt(server.Blend).Position) < cart.Speed * snapshotSeconds + 0.5f);
    }
}
