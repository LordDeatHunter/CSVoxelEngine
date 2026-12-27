using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The drying rack over a loopback server: a remote player hangs leaves on it through the ordinary use intent, the server
/// dries them, another client's mirror shows them fresh and then dry, and breaking the rack drops them. A cup of tea the
/// player drinks puts its effect on them at the server and on their client.
/// </summary>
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
            return mirror.Smithing.Racks.StateAt(cell.X, cell.Y, cell.Z);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void AWatcherSeesARemotePlayersLeavesHangDryAndDropWithTheRack()
    {
        var (client, player) = _server.Mage("Picker");
        using var watcher = _server.Connect("Watcher");
        var rack = ContentRegistry.RequireBlock("windcedar_drying_rack");
        var recipe = rack.Drying!.Recipes[0];
        var eye = player.Position;
        var cell = (X: (int)MathF.Floor(eye.X) + 2, Y: _server.FloorY + 1, Z: (int)MathF.Floor(eye.Z));
        _server.SetCell(cell.X, cell.Y, cell.Z, rack.Id);
        // Nothing dries in the rain
        _server.World.Weather.Force(WeatherKind.Clear, 0f, _server.World.LightingTime, 1e6);
        player.Creative = false;
        Assert.True(player.Inventory.Add(recipe.InputId, 1));
        Assert.True(player.Inventory.PickBlock(recipe.InputId));

        var leaves = new Vector3(cell.X + 0.5f, cell.Y + 0.6f, cell.Z + 0.5f);
        _server.Send(client, WorldIntent.Use(player.Position, Vector3.Normalize(leaves - player.Position), null));
        RackState? OnServer() => _server.World.Smithing.Racks.StateAt(cell.X, cell.Y, cell.Z);
        _server.TickUntil(() => OnServer() is { IsEmpty: false }, "the server never hung the leaves");
        Assert.Equal(0, player.Inventory.CountFor(recipe.InputId));
        _server.TickUntil(() => Mirrored(watcher, cell)?.ItemOn(0) == recipe.InputId, "the watcher never saw the fresh leaves");

        // Nearly done; the server's own frames finish it
        OnServer()!.Pegs[0] = new RackPeg(recipe.InputId, recipe.Seconds - 0.2f);
        _server.TickUntil(() => OnServer()!.IsDry(0), "the server never dried them");
        _server.TickUntil(() => Mirrored(watcher, cell)?.ItemOn(0) == recipe.ResultId, "the watcher never saw them dry");

        Assert.True(_server.World.BreakBlockFor(player.Context, new Vector3(cell.X, cell.Y, cell.Z)));
        _server.TickUntil(() => _server.World.Drops.CountOf(recipe.ResultId) + player.Inventory.CountFor(recipe.ResultId) == 1,
            "the broken rack kept what hung on it");
        _server.TickUntil(() => Mirrored(watcher, cell) == null, "the watcher still sees the rack");
    }

    [Fact]
    public void ACupDrunkByARemotePlayerWorksOnTheServerAndShowsAtTheirClient()
    {
        var (client, player) = _server.SurvivalMage("Guest");
        var tea = ItemRegistry.All.OfType<DrinkItem>().First();
        var effect = StatusEffectRegistry.Require(tea.Profile.Effect);
        Assert.True(player.Inventory.Add(tea.Id));
        Assert.True(player.Inventory.PickBlock(tea.Id));

        _server.Send(client, WorldIntent.Use(player.Position, -Vector3.UnitY, null));
        _server.TickUntil(() => player.Status.Effects.IsActive(effect), "the tea did nothing on the server");
        Assert.Equal(0, player.Inventory.CountFor(tea.Id));
        _server.TickUntil(() => (_server.InboxOf(client).EffectMask & effect.Bit) != 0, "the client was never told");
    }
}
