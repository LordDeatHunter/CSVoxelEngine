using System.Numerics;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The server's own gravity (<see cref="StaleStateGravity"/>): a body whose client stopped reporting falls once its last
/// state is old enough, comes to rest flush on the floor, and is left alone while its client reports, while it flies or
/// once it stands.
/// </summary>
public sealed class StaleStateGravityTests
{
    private const float Dt = 1f / 20f;

    public StaleStateGravityTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ABodyLeftHangingOnAVineStaysThere()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var player = new ServerPlayer(1, "Climber", new Vector3(8.5f, 6f + Camera.EyeHeight, 8.5f)) { LastStateAt = 0 };
        Assert.True(StaleStateGravity.Applies(player, 10.0, chunks, null));
        chunks.Chunks[Vector3.Zero].SetBlockRaw(8, 6, 8, ContentRegistry.RequireBlock("jungle_vine").Id, 0);
        Assert.False(StaleStateGravity.Applies(player, 10.0, chunks, null));
    }

    [Fact]
    public void ABodyItsClientStoppedHoldingFallsToTheFloorAndStaysThere()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var player = new ServerPlayer(1, "Faller", new Vector3(8.5f, 12f + Camera.EyeHeight, 8.5f)) { LastStateAt = 0 };

        // A fresh state still holds it up, a reporting client's hover is the movement rules' business
        Assert.False(StaleStateGravity.Applies(player, NetworkConfig.NetStaleStateFallSeconds * 0.5, chunks, null));
        // A flying body is never dropped
        player.Flying = true;
        Assert.False(StaleStateGravity.Applies(player, 10.0, chunks, null));
        player.Flying = false;

        var now = NetworkConfig.NetStaleStateFallSeconds + 0.01;
        var speed = 0f;
        var landed = false;
        var lastY = player.Position.Y;
        for (var i = 0; i < 200 && !landed; i++)
        {
            Assert.True(StaleStateGravity.Applies(player, now, chunks, null));
            player.Position = StaleStateGravity.Step(player.Position, ref speed, Dt, chunks, out landed);
            Assert.True(player.Position.Y <= lastY, "the body rose while falling");
            lastY = player.Position.Y;
        }

        Assert.True(landed, "the body never came down");
        Assert.Equal(0f, speed);
        // On the floor's top (y = 1), neither buried in it nor hanging over it, and no longer falling
        Assert.InRange(player.Position.Y, 1f + Camera.EyeHeight, 1f + Camera.EyeHeight + 0.1f);
        Assert.False(BodyCollision.BodyCollides(player.Position, chunks));
        Assert.True(PlayerBodyProbe.Grounded(player.Position, chunks));
        Assert.False(StaleStateGravity.Applies(player, now, chunks, null));
    }
}
