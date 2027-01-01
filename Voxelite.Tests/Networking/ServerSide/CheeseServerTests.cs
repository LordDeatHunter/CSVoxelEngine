using System;
using System.Numerics;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>Cheese over a loopback server: a remote knife's left-click cuts it for everyone.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CheeseServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    [Fact]
    public void ARemotePlayerCutsACheeseWithTheLeftButton()
    {
        var (client, player) = _server.Mage("Dairymaid");
        var cheese = ContentRegistry.RequireBlock("fresh_cheese");
        var eye = player.Position;
        var cell = (X: (int)MathF.Floor(eye.X) + 2, Y: _server.FloorY + 1, Z: (int)MathF.Floor(eye.Z));
        _server.SetCell(cell.X, cell.Y, cell.Z, cheese.Id);
        player.Creative = false;
        var knife = ContentRegistry.RequireItem("flint_knife").Id;
        Assert.True(player.Inventory.Add(knife, 1));
        Assert.True(player.Inventory.PickBlock(knife));

        var at = Vector3.Normalize(new Vector3(cell.X + 0.4f, cell.Y + 0.3f, cell.Z + 0.6f) - player.Position);
        _server.Send(client, WorldIntent.Hammer(player.Position, at, new Vector3(cell.X, cell.Y, cell.Z)));
        _server.TickUntil(() => player.Inventory.CountFor(cheese.StageWork!.GivesId) == 1, "the knife cut no slice");
        Assert.Equal(1, _server.World.GetChunkManager().GetStateGlobal(cell.X, cell.Y, cell.Z));
    }
}
