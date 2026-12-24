using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Signs;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Signs over a loopback server: what one player writes reaches the others and whoever joins later, and a writing from
/// out of reach changes nothing and is answered with the texts as they stand.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SignServerTests : IDisposable
{
    private const int FloorY = 10;
    private const int Reach = 32;

    private static readonly (int X, int Y, int Z) Cell = (0, FloorY + 1, 0);
    private static readonly Vector3 Beside = new(0.5f, FloorY + 1 + Camera.EyeHeight + 0.02f, 2.5f);

    private readonly World _world;
    private readonly GameServer _server;
    // The texts each client was last sent, and how often it was sent any
    private readonly Dictionary<NetworkClient, (Dictionary<(int X, int Y, int Z), SignWriting> Texts, int Messages)> _seen =
        new(ReferenceEqualityComparer.Instance);

    public SignServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var source = new FlatWorldSource(-Reach, Reach, -Reach, Reach, FloorY, ContentRegistry.RequireBlock("stone").Id,
            Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, spawn: Beside,
            worldSource: source);
        _server = new GameServer(_world, "Test World", WorldSeed.Default, 0);
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        _world.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private NetworkClient Connect(string name)
    {
        var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), name, 5.0);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);
        _seen[client] = ([], 0);
        return client;
    }

    private void TickUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 30)
        {
            _world.Update(0.02, null);
            _server.Pump(0.02);
            Thread.Sleep(2);
            foreach (var client in _seen.Keys.ToArray())
                while (client.Inbound.TryDequeue(out var payload))
                {
                    using var reader = new PacketReader(payload);
                    if (reader.Message == NetMessage.SignTexts)
                        _seen[client] = (SignNetCodec.ReadAll(reader), _seen[client].Messages + 1);
                }
        }
        Assert.True(done(), what);
    }

    private static void Write(NetworkClient client, params string[] lines)
    {
        using var writer = new PacketWriter(NetMessage.SignWrite);
        SignNetCodec.WriteSign(writer, Cell, new SignWriting(SignText.Clean(lines), SignAlign.Right));
        client.Send(writer.ToArray());
    }

    private bool Reads(NetworkClient client, string firstLine) =>
        _seen[client].Texts.TryGetValue(Cell, out var writing) && writing.Lines[0] == firstLine;

    private void StandSign()
    {
        TickUntil(() => _world.GetChunkManager().TryGetCell(Cell.X, Cell.Y, Cell.Z, out _, out _), "the sign's chunk never loaded");
        var (lx, ly, lz) = VoxelCoords.LocalOf(Cell.X, Cell.Y, Cell.Z);
        _world.GetChunkManager().ChunkAt(Cell.X, Cell.Y, Cell.Z)!.SetBlockRaw(lx, ly, lz, ContentRegistry.RequireBlock("sign").Id, 0);
    }

    [Fact]
    public void WhatOnePlayerWritesReachesTheOthersAndWhoeverJoinsLater()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        StandSign();

        Write(alice, "Hello", "Bob");
        TickUntil(() => Reads(alice, "Hello") && Reads(bob, "Hello"), "the writing never reached both players");
        Assert.Equal("Bob", _seen[bob].Texts[Cell].Lines[1]);
        Assert.Equal(SignAlign.Right, _seen[bob].Texts[Cell].Align);

        var carol = Connect("Carol");
        TickUntil(() => Reads(carol, "Hello"), "a player who joined later never read the sign");
    }

    [Fact]
    public void AWritingFromOutOfReachIsRefusedAndAnswered()
    {
        var alice = Connect("Alice");
        StandSign();
        TickUntil(() => _seen[alice].Messages > 0, "the join never sent the texts");
        Assert.True(_server.TryGetPlayer(alice.Server!.Value.PlayerId, out var player));
        player.Teleport(Beside + new Vector3(World.InteractionReach * 2f, 0f, 0f));

        var before = _seen[alice].Messages;
        Write(alice, "Too far");
        TickUntil(() => _seen[alice].Messages > before, "the refused writing was never answered");
        Assert.Empty(_seen[alice].Texts);
        Assert.Empty(_world.Signs.Texts);
    }
}
