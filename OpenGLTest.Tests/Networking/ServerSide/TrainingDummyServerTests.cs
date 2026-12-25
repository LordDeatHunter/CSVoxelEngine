using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Training dummies over a loopback server: a player's click sets one up facing them and spends it, where a body fits;
/// two players' blows add up into the one number every client's sign shows, each hit floating its damage; the number
/// holds when they stop; a sneaking click gives the dummy back and it leaves every client.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TrainingDummyServerTests : IDisposable
{
    private readonly CastingServer _server = new();
    private World? _mirror;

    public void Dispose()
    {
        _mirror?.SaveAndDispose();
        _server.Dispose();
    }

    private static ushort Item => ContentRegistry.RequireItem(TrainingDummy.EntityName).Id;

    // A joined survival player with dummies in hand
    private (NetworkClient Client, ServerPlayer Player) Builder(string name, int dummies)
    {
        var (client, player) = _server.Mage(name);
        player.Creative = false;
        player.Inventory.Add(Item, dummies, autoEquip: false);
        player.Inventory.EquipStackable(1, Item);
        player.Inventory.Select(1);
        return (client, player);
    }

    private int Held(ServerPlayer player) => player.Inventory.IdAt(1) == Item ? player.Inventory.CountAt(1) : 0;

    // The use click of the player aimed from its eye at a point, answered
    private bool Click(NetworkClient client, ServerPlayer player, Vector3 at)
    {
        var inbox = _server.InboxOf(client);
        _server.Send(client, WorldIntent.Use(player.Position, Vector3.Normalize(at - player.Position), null));
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), "the click was never answered");
        return inbox.Results[seq];
    }

    private Vector3 FloorAhead(ServerPlayer player, float ahead) =>
        new(MathF.Floor(player.Position.X + ahead) + 0.5f, _server.FloorY + 1f, MathF.Floor(player.Position.Z) + 0.5f);

    [Fact]
    public void AClickSetsOneUpFacingThePlayerAndSpendsItOnlyWhereItFits()
    {
        var (client, player) = Builder("Ana", 2);
        var spot = FloorAhead(player, 2f);

        // A ceiling one cell up leaves no room for its body
        _server.SetCell((int)MathF.Floor(spot.X), _server.FloorY + 2, (int)MathF.Floor(spot.Z), CastingServer.Stone);
        Click(client, player, spot);
        Assert.Empty(_server.World.Dummies.All);
        Assert.Equal(2, Held(player));
        _server.SetCell((int)MathF.Floor(spot.X), _server.FloorY + 2, (int)MathF.Floor(spot.Z), 0);

        Assert.True(Click(client, player, spot));
        var dummy = Assert.Single(_server.World.Dummies.All);
        Assert.Equal(1, Held(player));
        Assert.True(Vector3.Distance(spot, dummy.Feet) < 0.1f, $"it stands at {dummy.Feet}, aimed at {spot}");
        var toPlayer = player.Position - dummy.Position;
        toPlayer.Y = 0f;
        Assert.True(Vector3.Dot(dummy.FacingDirection, Vector3.Normalize(toPlayer)) > 0.99f, "it does not face its player");
    }

    [Fact]
    public void EveryClientReadsTheServersNumberAndFloatsEachHitAndTheNumberHolds()
    {
        var (ana, anaPlayer) = _server.Mage("Ana");
        var (bo, boPlayer) = _server.Mage("Bo");
        var dummy = (TrainingDummy)_server.Spawn(anaPlayer, 3f, entity: TrainingDummy.EntityName);
        NetEntity? Seen(NetworkClient client) =>
            _server.InboxOf(client).Entities.Where(e => e.Kind == NetEntityKind.TrainingDummy).Cast<NetEntity?>().SingleOrDefault();
        _server.TickUntil(() => Seen(ana) != null && Seen(bo) != null, "the dummy never reached the clients");

        _mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _mirror.GetChunkManager().Headless = true;
        _mirror.ClientMirror.ApplyNetworkEntities(_server.InboxOf(bo).Entities);
        var sign = Assert.Single(_mirror.Dummies.All);
        Assert.Equal(0f, sign.Meter.Dps);

        // Both strike it for a while
        for (var i = 0; i < 5; i++)
        {
            _server.World.Strikes.StrikeMob(dummy, 20, anaPlayer.Position, anaPlayer.Status);
            _server.TickFor(0.25);
            _server.World.Strikes.StrikeMob(dummy, 20, boPlayer.Position, boPlayer.Status);
            _server.TickFor(0.25);
        }
        Assert.InRange(dummy.Meter.Dps, 60f, 110f);
        _server.TickUntil(() => Seen(ana)?.Ammo == dummy.TotalDamage && Seen(bo)?.Ammo == dummy.TotalDamage,
            "the clients never got the last hit");
        Assert.Equal(Seen(ana)!.Value.Health, Seen(bo)!.Value.Health);

        Assert.Equal(0, _mirror.DamageNumbers.Count);
        _mirror.ClientMirror.ApplyNetworkEntities(_server.InboxOf(bo).Entities);
        _mirror.Dummies.AnimateMirrors(0.02f);
        Assert.Equal(dummy.Meter.Dps, sign.Meter.Dps, 0);
        Assert.Equal(1, _mirror.DamageNumbers.Count);
        Assert.False(sign.IsDead);

        // Long after the last blow both still read it, and nothing more floats
        var last = sign.Meter.Dps;
        _server.TickFor(DummyConfig.BoutGapSeconds + 1f);
        _mirror.ClientMirror.ApplyNetworkEntities(_server.InboxOf(bo).Entities);
        _mirror.Dummies.AnimateMirrors(0.02f);
        Assert.Equal(last, sign.Meter.Dps);
        Assert.Equal(1, _mirror.DamageNumbers.Count);
    }

    [Fact]
    public void ASneakingClickGivesItBackAndAStandingOneDoesNot()
    {
        var (client, player) = Builder("Ana", 1);
        Assert.True(Click(client, player, FloorAhead(player, 2f)));
        var dummy = Assert.Single(_server.World.Dummies.All);
        Assert.Equal(0, Held(player));
        bool Listed() => _server.InboxOf(client).Entities.Any(e => e.Kind == NetEntityKind.TrainingDummy);
        _server.TickUntil(Listed, "the dummy never reached the client");

        Click(client, player, dummy.Position);
        Assert.Single(_server.World.Dummies.All);

        player.Flags |= (byte)NetPlayerFlags.Sneaking;
        Assert.True(Click(client, player, dummy.Position));
        Assert.Empty(_server.World.Dummies.All);
        Assert.Equal(1, player.Inventory.CountFor(Item));
        _server.TickUntil(() => !Listed(), "the dummy stayed on the client");
    }
}
