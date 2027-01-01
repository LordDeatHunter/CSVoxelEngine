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
            return mirror.Stations.Smithing.Barrels.StateAt(cell.X, cell.Y, cell.Z)?.Contents;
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

        Assert.True(_server.World.Actions.BreakBlockFor(player.Context, new Vector3(cell.X, cell.Y, cell.Z)));
        var filled = barrel.Barrel!.FilledId;
        _server.TickUntil(() => player.Inventory.CountFor(filled) == 1, "the breaker never got the filled barrel");
        _server.TickUntil(() => Mirrored(watcher, cell) == null, "the watcher still sees the barrel");
        // The client's own copy, as its tooltip reads it
        _server.TickUntil(() => _server.InboxOf(client).Inventory?.Tools?.Any(t => t.Barrel is { Items.Count: 1, Liquids.Count: > 0 }) == true,
            "the breaker's client never heard what is in it");
    }

    [Fact]
    public void AWatcherSeesTheRopeInAPowderBarrelAndThenItsFuseBurnAndNobodyIsLeftWithItsPowder()
    {
        var (client, player) = _server.Mage("Sapper");
        using var watcher = _server.Connect("Watcher");
        var barrel = ContentRegistry.RequireBlock("barrel");
        var profile = barrel.Barrel!;
        var (powder, rope) = (profile.Powder!, profile.Fuse!);
        var starter = ContentRegistry.RequireItem("firestarter");
        var eye = player.Position;
        var cell = (X: (int)MathF.Floor(eye.X) + 2, Y: _server.FloorY + 1, Z: (int)MathF.Floor(eye.Z));
        _server.SetCell(cell.X, cell.Y, cell.Z, barrel.Id);
        player.Creative = false;
        _server.World.UseRoll = static () => 0f;
        foreach (var (id, count) in new[] { (powder.ItemId, 3), (rope.ItemId, rope.Cap + 1), (starter.Id, 1) })
            Assert.True(player.Inventory.Add(id, count));

        var middle = new Vector3(cell.X + 0.5f, cell.Y + 0.6f, cell.Z + 0.5f);
        void Click(ushort held)
        {
            Assert.True(player.Inventory.PickBlock(held));
            _server.Send(client, WorldIntent.Use(player.Position, Vector3.Normalize(middle - player.Position), null));
            _server.TickFor(0.1);
        }
        // Rope is no fuse before there is powder, and no more goes in than the fuse is long
        Click(rope.ItemId);
        for (var i = 0; i < 3; i++) Click(powder.ItemId);
        for (var i = 0; i <= rope.Cap; i++) Click(rope.ItemId);
        _server.TickUntil(() => Mirrored(watcher, cell) is { } seen && (seen.CountOf(powder.ItemId), seen.CountOf(rope.ItemId)) == (3, rope.Cap),
            "the watcher never saw the powder and the whole fuse");
        Assert.Equal((0, 1), (player.Inventory.CountFor(powder.ItemId), player.Inventory.CountFor(rope.ItemId)));

        Click(starter.Id);
        _server.TickUntil(() => _server.InboxOf(watcher).Entities.Exists(e => e.Kind == NetEntityKind.PrimedBlock), "the watcher never saw it lit");
        var lit = _server.InboxOf(watcher).Entities.Find(e => e.Kind == NetEntityKind.PrimedBlock);
        Assert.Equal((barrel.Id, (int)(rope.Cap * rope.FuseSeconds * 1000f)), (lit.ItemId, lit.Ammo));
        // The reach of its blast tells the watcher's client how full to draw it
        Assert.Equal(3f / powder.Cap, BarrelRules.PowderShare(profile, lit.Yaw), 3);
        _server.TickUntil(() => Mirrored(watcher, cell) == null, "the watcher still sees the barrel stand");

        _server.TickUntil(() => _server.World.Explosions.Primed.Count == 0, "it never went off");
        Assert.DoesNotContain(_server.World.Drops, d => d.BlockId == profile.FilledId || d.BlockId == powder.ItemId);
    }
}
