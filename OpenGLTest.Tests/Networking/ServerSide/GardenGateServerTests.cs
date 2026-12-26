using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A Lost Garden's gates over the wire, on a loopback server: whoever is near sees a key taken and a gate open, only the
/// players inside are taken to the finished floor's scene, nothing hurts them or takes their orders there, and each of them
/// may leave it alone.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenGateServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    // A garden whose upper hub's middle is where the player stands
    private GardenRecord GardenAround(ServerPlayer player)
    {
        var hash = TestGardens.HashWithKeysInTheOpen(0x9A9Aul);
        var probe = new GardenSite(9, 9, 0, 0, 0, 0, 1, hash);
        var hub = probe.Layout.HubOf(1);
        var (x, z) = probe.ToWorld(hub.Box.CenterU, hub.Box.CenterV);
        var (atX, _, atZ) = player.Position.BlockCell();
        return _server.World.Gardens.Track(new GardenSite(9, 9, 0, atX - x, atZ - z, _server.FloorY - hub.FloorY, 1, hash));
    }

    private bool Answer(NetworkClient client, WorldIntent intent)
    {
        _server.Send(client, intent);
        var inbox = _server.InboxOf(client);
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), $"no answer to {intent.Kind}");
        return inbox.Results[seq];
    }

    [Fact]
    public void AKeySomebodyTookIsShownToEverybodyNearWithWhoTookIt()
    {
        var (_, taker) = _server.Mage("Taker");
        using var watcher = _server.Connect("Watcher");
        var record = GardenAround(taker);
        var room = record.Site.Layout.RoomsOf(1).First(r => r.Purpose == GardenRoomPurpose.Key);
        taker.Teleport(GardenKeys.SpotOf(record.Site, room));

        bool Saw(GardenShow show) => show.Kind == GardenShowKind.KeyTaken && show.Garden == record.Key
                                     && show.Index == room.Index && show.Player == taker.Id;
        _server.TickUntil(() => _server.InboxOf(watcher).GardenShows.Exists(Saw), "the watcher never saw the key taken");
        Assert.Equal(1, record.Progress.KeysOn(1));
    }

    [Fact]
    public void AFinishedFloorTakesThoseInsideToItsSceneAndNothingHurtsThemThere()
    {
        var (patientClient, patient) = _server.SurvivalMage("Patient");
        var (hastyClient, hasty) = _server.SurvivalMage("Hasty");
        var (outsideClient, outside) = _server.Mage("Outside");
        var record = GardenAround(patient);
        hasty.Teleport(patient.Position);
        outside.Teleport(patient.Position + new Vector3(0f, 90f, 0f));
        // Nobody inside has a scene to leave yet
        Assert.False(Answer(hastyClient, WorldIntent.SceneSkip(hasty.Position, Vector3.UnitX)));

        foreach (var room in record.Site.Layout.RoomsOf(1)) record.Progress.FinishRoom(room.Index);
        _server.TickUntil(() => patient.InScene && hasty.InScene, "no scene began");
        Assert.False(outside.InScene);

        var health = patient.Status.Health;
        Assert.False(patient.TakeHit(6, HitKind.Melee, Vector3.UnitX, 5f, 3f));
        patient.Status.TakeDamage(6);
        Assert.Equal(health, patient.Status.Health);
        Assert.False(Answer(patientClient, WorldIntent.AttackWith(patient.Position, Vector3.UnitX, NetAttackKind.Punch)));

        Assert.True(Answer(hastyClient, WorldIntent.SceneSkip(hasty.Position, Vector3.UnitX)));
        Assert.True(patient.InScene && !hasty.InScene);
        // Back in the game, the same blow and the same order land
        Assert.True(Answer(hastyClient, WorldIntent.AttackWith(hasty.Position, Vector3.UnitX, NetAttackKind.Punch)));
        var before = hasty.Status.Health;
        hasty.Status.TakeDamage(1);
        Assert.True(hasty.Status.Health < before);

        _server.TickUntil(() => !patient.InScene, "the scene never ended");
        _server.TickUntil(() => _server.InboxOf(patientClient).Scenes.Count == 2, "the client was never given back");
        Assert.Equal(new[] { true, false }, _server.InboxOf(patientClient).Scenes);
        Assert.Equal(new[] { true, false }, _server.InboxOf(hastyClient).Scenes);
        Assert.Empty(_server.InboxOf(outsideClient).Scenes);

        // The gate opened before all of them, the one outside too
        var gate = record.Site.Layout.SymbolGateOf(1).Index;
        Assert.True(record.Progress.HasOpened(gate));
        foreach (var client in new[] { patientClient, hastyClient, outsideClient })
            Assert.Single(_server.InboxOf(client).GardenShows, s => s.Kind == GardenShowKind.GateOpening && s.Index == gate);
    }
}
