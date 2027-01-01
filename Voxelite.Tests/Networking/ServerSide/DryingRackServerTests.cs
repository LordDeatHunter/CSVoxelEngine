using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The drying rack over a loopback server.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DryingRackServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    // The watcher's view: a client-mode world mirroring its newest station snapshot
    private RackState? Mirrored(NetworkClient watcher, (int X, int Y, int Z) cell)
    {
        if (_server.InboxOf(watcher).Stations is not { } payload) return null;
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(payload);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            return mirror.Stations.Smithing.Racks.StateAt(cell.X, cell.Y, cell.Z);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void AWatcherSeesARemotePlayersMeatHangTakeItsSaltDryAndDropWithTheRack()
    {
        var (client, player) = _server.Mage("Picker");
        using var watcher = _server.Connect("Watcher");
        var rack = ContentRegistry.RequireBlock("windcedar_drying_rack");
        var recipe = rack.Drying!.Recipes.First(r => r.CatalystCount > 1);
        var eye = player.Position;
        var cell = (X: (int)MathF.Floor(eye.X) + 2, Y: _server.FloorY + 1, Z: (int)MathF.Floor(eye.Z));
        _server.SetCell(cell.X, cell.Y, cell.Z, rack.Id);
        // Nothing dries in the rain
        _server.World.Weather.Force(WeatherKind.Clear, 0f, _server.World.Clock.LightingTime, 1e6);
        player.Creative = false;
        Assert.True(player.Inventory.Add(recipe.InputId, 1));
        Assert.True(player.Inventory.PickBlock(recipe.InputId));

        var middle = new Vector3(cell.X + 0.5f, cell.Y + 0.6f, cell.Z + 0.5f);
        void Click() => _server.Send(client, WorldIntent.Use(player.Position, Vector3.Normalize(middle - player.Position), null));
        Click();
        RackState? OnServer() => _server.World.Stations.Smithing.Racks.StateAt(cell.X, cell.Y, cell.Z);
        _server.TickUntil(() => OnServer() is { IsEmpty: false }, "the server never hung the meat");
        Assert.Equal(0, player.Inventory.CountFor(recipe.InputId));
        _server.TickUntil(() => Mirrored(watcher, cell)?.ItemOn(0) == recipe.InputId, "the watcher never saw the fresh meat");

        // Its salt, one a click
        Assert.True(player.Inventory.Add(recipe.CatalystId, recipe.CatalystCount));
        Assert.True(player.Inventory.PickBlock(recipe.CatalystId));
        for (var i = 1; i <= recipe.CatalystCount; i++)
        {
            Click();
            _server.TickUntil(() => Mirrored(watcher, cell)?.Pegs[0].Catalyst == i, "the watcher never saw the salt go on");
            Assert.Equal(recipe.CatalystCount - i, player.Inventory.CountFor(recipe.CatalystId));
        }

        // Nearly done; the server's own frames finish it
        OnServer()!.Pegs[0] = new RackPeg(recipe.InputId, recipe.Seconds - 0.2f, recipe.CatalystCount);
        _server.TickUntil(() => OnServer()!.IsDry(0), "the server never dried them");
        _server.TickUntil(() => Mirrored(watcher, cell)?.ItemOn(0) == recipe.ResultId, "the watcher never saw them dry");

        Assert.True(_server.World.Actions.BreakBlockFor(player.Context, new Vector3(cell.X, cell.Y, cell.Z)));
        _server.TickUntil(() => _server.World.Drops.CountOf(recipe.ResultId) + player.Inventory.CountFor(recipe.ResultId) == 1,
            "the broken rack kept what hung on it");
        _server.TickUntil(() => Mirrored(watcher, cell) == null, "the watcher still sees the rack");
    }
}
