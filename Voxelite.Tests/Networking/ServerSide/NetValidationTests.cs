using System.Numerics;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The server's client-input sanity rules.</summary>
public sealed class NetValidationTests
{
    private const float MaxSpeed = NetworkConfig.NetMaxMoveBlocksPerSecond;

    [Fact]
    public void APlausibleMoveIsAcceptedVerbatim()
    {
        var from = new Vector3(3f, 70f, -2f);
        var to = from + new Vector3(1f, 0.5f, 0f);

        Assert.True(NetValidation.AcceptMove(from, to, 0.05, MaxSpeed, out var accepted));
        Assert.Equal(to, accepted);
    }

    [Fact]
    public void RepeatedRejectedStatesConvergeOnTheClient()
    {
        // A client far ahead of the authoritative position keeps sending the same state: each
        // clamp closes the gap, so it is eventually accepted rather than rejected forever.
        var authoritative = Vector3.Zero;
        var client = new Vector3(500f, 0f, 0f);
        var accepted = false;
        for (var i = 0; i < 1000 && !accepted; i++)
        {
            accepted = NetValidation.AcceptMove(authoritative, client, 0.05, MaxSpeed, out var next);
            authoritative = next;
        }

        Assert.True(accepted);
        Assert.Equal(client, authoritative);
    }

    [Fact]
    public void AnEditIsOnlyInReachWithinTheClientsInteractionReach()
    {
        var eye = new Vector3(0.5f, 64.5f, 0.5f);
        var reach = NetworkConfig.NetMaxEditReachBlocks;
        var near = (int)World.InteractionReach - 1;
        var far = (int)(reach * 3f);

        // Everything the client's own raycast can reach is accepted...
        Assert.True(NetValidation.InEditReach(eye, near, 64, 0, reach));
        Assert.True(NetValidation.InEditReach(eye, 0, 64 - near, 0, reach));
        // ...and a cell well outside it is refused.
        Assert.False(NetValidation.InEditReach(eye, far, 64, 0, reach));
    }
}
