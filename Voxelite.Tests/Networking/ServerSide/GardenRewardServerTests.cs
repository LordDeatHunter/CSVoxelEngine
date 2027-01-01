using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The Lost Garden's rewards over the wire, on a loopback server.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenRewardServerTests : IDisposable
{
    private const float Step = (float)NetworkConfig.NetPlayerStateSeconds;
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private static ushort Wear(ServerPlayer player, string item)
    {
        var id = ContentRegistry.RequireItem(item).Id;
        Assert.True(player.Inventory.Add(id));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(entry => entry.ItemId == id).InstanceId));
        return id;
    }

    private static void SendState(NetworkClient client, Vector3 eye, bool gliding)
    {
        using var writer = new PacketWriter(NetMessage.PlayerState);
        writer.Write(eye).Write(0f).Write(0f).Write((byte)NetPlayerFlags.Airborne).Write(0).Write((byte)0).Write(float.NaN)
            .Write((byte)0);
        GrappleNetCodec.Write(writer, GrappleLook.None);
        writer.Write((byte)(gliding ? 1 : 0));
        client.Send(writer.ToArray());
    }

    private bool Answer(NetworkClient client, WorldIntent intent)
    {
        _server.Send(client, intent);
        var inbox = _server.InboxOf(client);
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), $"no answer to {intent.Kind}");
        return inbox.Results[seq];
    }

    // Puts the player in the open air over the floor, its client reporting it there
    private Vector3 Lift(NetworkClient client, ServerPlayer player, float blocks)
    {
        var eye = new Vector3(player.Position.X, _server.FloorY + 1f + Camera.EyeHeight + blocks, player.Position.Z);
        var chunks = _server.World.GetChunkManager();
        _server.TickUntil(() => PlayerBodyProbe.IsKnown(eye, chunks), "the air over the floor to load");
        SendState(client, player.Position, false);
        _server.Tick(Step);
        player.Teleport(eye);
        return eye;
    }

    // Reports the eye, the glider open or not, and waits until the server has taken it. The wait barely moves the server's
    // clock, so a packet that takes a while never reads as a client gone silent
    private void Report(NetworkClient client, ServerPlayer player, Vector3 eye, bool gliding)
    {
        SendState(client, eye, gliding);
        _server.Tick(Step);
        var waited = Stopwatch.StartNew();
        while (player.Position != eye && waited.Elapsed.TotalSeconds < 10) _server.Tick(0.0005);
        Assert.Equal(eye, player.Position);
    }

    [Fact]
    public void AWornGliderIsAcceptedShownToTheOthersAndTakesTheHands()
    {
        var (client, pilot) = _server.Mage("Pilot");
        var watcher = _server.InboxOf(_server.Connect("Watcher"));
        var glider = Wear(pilot, "leaf_glider");
        var eye = Lift(client, pilot, 12f);
        for (var i = 0; i < 20; i++)
        {
            eye += new Vector3(12f, -3f, 0f) * Step;
            Report(client, pilot, eye, gliding: true);
        }
        Assert.True(pilot.Glide.IsOpen);
        Assert.Equal(0, _server.InboxOf(client).GlideRefusals);
        SendState(client, eye, true);
        _server.TickUntil(() => watcher.ListedGlider.GetValueOrDefault("Pilot") == glider, "the watcher to see the glider", 10);
        Assert.False(Answer(client, WorldIntent.Throw(pilot.Position, Vector3.UnitX, 1f)), "a throw from taken hands");

        SendState(client, pilot.Position, false);
        _server.TickUntil(() => watcher.ListedGlider.GetValueOrDefault("Pilot") == 0, "the watcher to see it folded", 10);
    }
}
