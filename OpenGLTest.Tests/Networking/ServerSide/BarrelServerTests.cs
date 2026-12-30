using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Simulation.Barrels;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The barrel over a loopback server.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BarrelServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    // The watcher's view: a client-mode world mirroring its newest station snapshot
    private BarrelContents? Mirrored(NetworkClient watcher, (int X, int Y, int Z) cell)
    {
        if (_server.InboxOf(watcher).Stations is not { } payload) return null;
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(payload);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            return mirror.Smithing.Barrels.StateAt(cell.X, cell.Y, cell.Z)?.Contents;
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void AWatcherSeesARemotePlayerFillABarrelAndItsBreakerIsHandedItsContents()
    {
        var (client, player) = _server.Mage("Cooper");
        using var watcher = _server.Connect("Watcher");
        var barrel = ContentRegistry.RequireBlock("barrel");
        var steep = ContentRegistry.BarrelRecipes.First(r => r.ResultId == 0);
        var bucket = ContentRegistry.RequireItem("water_bucket");
        var eye = player.Position;
        var cell = (X: (int)MathF.Floor(eye.X) + 2, Y: _server.FloorY + 1, Z: (int)MathF.Floor(eye.Z));
        _server.SetCell(cell.X, cell.Y, cell.Z, barrel.Id);
        player.Creative = false;
        Assert.True(player.Inventory.Add(bucket.Id));
        Assert.True(player.Inventory.Add(steep.InputId, 1));

        var middle = new Vector3(cell.X + 0.5f, cell.Y + 0.6f, cell.Z + 0.5f);
        void Click(ushort held)
        {
            Assert.True(player.Inventory.PickBlock(held));
            _server.Send(client, WorldIntent.Use(player.Position, Vector3.Normalize(middle - player.Position), null));
        }
        Click(bucket.Id);
        _server.TickUntil(() => Mirrored(watcher, cell)?.LiquidMl == barrel.Barrel!.CapacityMl, "the watcher never saw the water");
        Assert.Equal((0, 1), (player.Inventory.CountFor(bucket.Id), player.Inventory.CountFor(bucket.UseResultId)));
        Click(steep.InputId);
        _server.TickUntil(() => Mirrored(watcher, cell) is { Progress: > 0f } seen && seen.CountOf(steep.InputId) == 1,
            "the watcher never saw the run begin");

        Assert.True(_server.World.BreakBlockFor(player.Context, new Vector3(cell.X, cell.Y, cell.Z)));
        var filled = barrel.Barrel!.FilledId;
        _server.TickUntil(() => player.Inventory.CountFor(filled) == 1, "the breaker never got the filled barrel");
        _server.TickUntil(() => Mirrored(watcher, cell) == null, "the watcher still sees the barrel");
        // The client's own copy, as its tooltip reads it
        _server.TickUntil(() => _server.InboxOf(client).Inventory?.Tools?.Any(t => t.Barrel is { Items.Count: 1, Liquids.Count: > 0 }) == true,
            "the breaker's client never heard what is in it");
    }
}
