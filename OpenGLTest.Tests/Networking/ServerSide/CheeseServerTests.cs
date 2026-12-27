using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Cheese over a loopback server: a remote player's salt starts the timer at the server, another client's mirror counts it
/// up, and a remote knife's left-click cuts the ripe wheel for everyone.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CheeseServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    // How far the watcher sees the cell aged: a client-mode world mirroring its newest station snapshot
    private float? Mirrored(NetworkClient watcher, (int X, int Y, int Z) cell)
    {
        if (_server.InboxOf(watcher).Stations is not { } payload) return null;
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(payload);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            return mirror.Smithing.Aging.Progress01At(cell.X, cell.Y, cell.Z);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ARemotePlayerSaltsACheeseAndCutsTheWheelWithTheLeftButton()
    {
        var (client, player) = _server.Mage("Dairymaid");
        using var watcher = _server.Connect("Watcher");
        var fresh = ContentRegistry.RequireBlock("fresh_cheese");
        var wheel = ContentRegistry.RequireBlock("cheese_wheel");
        var eye = player.Position;
        var cell = (X: (int)MathF.Floor(eye.X) + 2, Y: _server.FloorY + 1, Z: (int)MathF.Floor(eye.Z));
        ushort Id() => _server.World.GetChunkManager().GetBlockGlobal(cell.X, cell.Y, cell.Z);
        _server.SetCell(cell.X, cell.Y, cell.Z, fresh.Id);
        player.Creative = false;
        void Hold(ushort id)
        {
            Assert.True(player.Inventory.Add(id, 1));
            Assert.True(player.Inventory.PickBlock(id));
        }
        var at = Vector3.Normalize(new Vector3(cell.X + 0.4f, cell.Y + 0.3f, cell.Z + 0.6f) - player.Position);

        Hold(fresh.StageWork!.ItemId);
        _server.Send(client, WorldIntent.Use(player.Position, at, null));
        _server.TickUntil(() => Mirrored(watcher, cell) is > 0f, "the watcher never saw the cheese age");
        var seen = Mirrored(watcher, cell)!.Value;
        _server.TickUntil(() => Mirrored(watcher, cell) > seen, "the watcher's timer stands still");

        _server.World.Smithing.Aging.Speed = 1000f;
        _server.TickUntil(() => Id() == wheel.Id, "the cheese never ripened");
        _server.TickUntil(() => Mirrored(watcher, cell) == null, "the watcher still sees it aging");

        var wedge = wheel.StageWork!.GivesId;
        var hit = WorldIntent.Hammer(player.Position, at, new Vector3(cell.X, cell.Y, cell.Z));
        Hold(ContentRegistry.RequireItem("flint_knife").Id);
        _server.Send(client, hit);
        _server.TickUntil(() => player.Inventory.CountFor(wedge) == 1, "the knife cut no wedge");
        Assert.Equal(1, _server.World.GetChunkManager().GetStateGlobal(cell.X, cell.Y, cell.Z));
    }
}
