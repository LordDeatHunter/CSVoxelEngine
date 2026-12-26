using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using VoxelEngine.Data;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player.Look;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Character looks over a real socket: each player's look comes with its hello, everyone learns everyone else's before the
/// first player list naming them, and a peer that sends a broken look or one out of turn harms nobody.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PlayerLookServerTests : IDisposable
{
    private static readonly PlayerLook Red = PlayerLook.Default.With(LookColor.Shirt, new Rgba(200, 10, 10));
    private static readonly PlayerLook Blue = PlayerLook.Default.With(LookColor.Hair, new Rgba(10, 10, 200)).With(LookSlot.Hair, "from_the_future")
        .With(LookColor.LeftEye, new Rgba(10, 200, 10)).WithClosedEye(LookSide.Right)
        .WithScar("eye_left_long").WithScar("scar_from_the_future");

    private readonly World _world;
    private readonly GameServer _server;

    /// <summary>What one client was told: the looks by player id, how many look messages, the chat, and who the newest list names.</summary>
    private sealed class Seen
    {
        public readonly Dictionary<int, PlayerLook> Looks = [];
        public int Messages;
        public readonly List<string> Chat = [];
        public HashSet<string> Listed = [];
        // Whoever a list named while their look was still unknown
        public readonly HashSet<string> ListedBeforeTheirLook = [];
    }

    private readonly Dictionary<NetworkClient, Seen> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _ids = [];

    public PlayerLookServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true);
        _server = new GameServer(_world, "Test World", WorldSeed.Default, 0);
        _server.Start();
    }

    public void Dispose()
    {
        foreach (var client in _seen.Keys) client.Dispose();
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

    private NetworkClient Connect(string name, PlayerLook look)
    {
        var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), name, 5.0, look);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);
        _seen[client] = new Seen();
        _ids[name] = IdOf(client);
        return client;
    }

    private static int IdOf(NetworkClient client) => client.Server!.Value.PlayerId;

    private void PumpUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.02);
            Thread.Sleep(2);
            foreach (var (client, seen) in _seen) Drain(client, seen);
        }
        Assert.True(done(), what);
    }

    private void Drain(NetworkClient client, Seen seen)
    {
        while (client.Inbound.TryDequeue(out var payload))
        {
            using var reader = new PacketReader(payload);
            switch (reader.Message)
            {
                case NetMessage.PlayerLooks:
                    PlayerLookCodec.ReadAll(reader, seen.Looks);
                    seen.Messages++;
                    break;
                case NetMessage.ChatMessage:
                    seen.Chat.Add(ChatMessageCodec.Read(reader).Text);
                    break;
                case NetMessage.PlayerList:
                    seen.Listed = [.. PlayerListRecord.ReadAll(reader).Select(listed => listed.Name)];
                    seen.ListedBeforeTheirLook.UnionWith(seen.Listed.Where(name =>
                        _ids.TryGetValue(name, out var id) && id != IdOf(client) && !seen.Looks.ContainsKey(id)));
                    break;
            }
        }
    }

    private void PumpUntilAllSeeAll(string what) => PumpUntil(() => _seen.Values.All(seen => seen.Listed.Count == _seen.Count), what);

    [Fact]
    public void EverybodySeesEverybodyElsesLookBeforeTheyAreListed()
    {
        var alice = Connect("Alice", Red);
        var bob = Connect("Bob", Blue);
        PumpUntilAllSeeAll("the two players never saw each other");

        Assert.Equal(Blue, _seen[alice].Looks[IdOf(bob)]);
        Assert.Equal(Red, _seen[bob].Looks[IdOf(alice)]);

        // Somebody who comes later gets everyone's
        var carol = Connect("Carol", PlayerLook.Default);
        PumpUntilAllSeeAll("the late joiner and the others never saw each other");
        Assert.Equal(Red, _seen[carol].Looks[IdOf(alice)]);
        Assert.Equal(Blue, _seen[carol].Looks[IdOf(bob)]);
        Assert.Equal(PlayerLook.Default, _seen[alice].Looks[IdOf(carol)]);
        Assert.All(_seen.Values, seen => Assert.Empty(seen.ListedBeforeTheirLook));
    }

    [Fact]
    public void SomebodyWhoLeftIsNotToldToLaterPlayers()
    {
        var alice = Connect("Alice", Red);
        var bob = Connect("Bob", Blue);
        PumpUntilAllSeeAll("the two players never saw each other");
        _seen.Remove(alice);
        alice.Dispose();
        PumpUntil(() => _server.ClientCount == 1, "the leaver is still connected");

        var carol = Connect("Carol", PlayerLook.Default);
        PumpUntilAllSeeAll("the players left never saw each other");

        Assert.Equal([IdOf(bob)], _seen[carol].Looks.Keys);
    }

    [Fact]
    public void ALookSentAgainChangesNothing()
    {
        var alice = Connect("Alice", Red);
        var bob = Connect("Bob", Blue);
        PumpUntilAllSeeAll("the two players never saw each other");
        var told = _seen[bob].Messages;

        // Out of turn: a look message only the server sends, and a second hello with another look
        using var looks = new PacketWriter(NetMessage.PlayerLooks);
        PlayerLookCodec.WriteAll(looks, new Dictionary<int, PlayerLook> { [IdOf(bob)] = Red, [IdOf(alice)] = Blue });
        alice.Send(looks.ToArray());
        alice.Send(Hello("Alice", writer => PlayerLookCodec.Write(writer, Blue)));
        // Frames are handled and passed on in order, so once Bob reads this line both were handled
        using var chat = new PacketWriter(NetMessage.ChatSend);
        chat.Write("done");
        alice.Send(chat.ToArray());
        PumpUntil(() => _seen[bob].Chat.Contains("done"), "the server stopped listening to the sender");

        Assert.True(_server.TryGetPlayer(IdOf(alice), out var player));
        Assert.Equal(Red, player.Look);
        Assert.Equal(told, _seen[bob].Messages);
        Assert.Equal(2, _server.ClientCount);
    }

    private static byte[] Hello(string name, Action<PacketWriter> look)
    {
        using var hello = new PacketWriter(NetMessage.ClientHello);
        hello.Write(NetFraming.ProtocolVersion).Write(name);
        look(hello);
        return hello.ToArray();
    }

    /// <summary>First frames no server may take: a hello without a look, with half a look, with a huge style, and a look
    /// before any hello.</summary>
    public static TheoryData<byte[]> BadFirstFrames()
    {
        var whole = Hello("Mallory", writer => PlayerLookCodec.Write(writer, Red));
        using var early = new PacketWriter(NetMessage.PlayerLooks);
        PlayerLookCodec.WriteAll(early, new Dictionary<int, PlayerLook> { [1] = Red });
        return
        [
            Hello("Mallory", _ => { }),
            whole[..^1],
            Hello("Mallory", writer => writer.WriteBytes(new byte[PlayerLook.MaxStyleLength * 1000])),
            early.ToArray(),
        ];
    }

    [Theory]
    [MemberData(nameof(BadFirstFrames))]
    public void APeerWithABrokenLookNeverJoinsAndTheOthersPlayOn(byte[] frame)
    {
        var alice = Connect("Alice", Red);
        using var raw = new TcpClient();
        raw.Connect("127.0.0.1", _server.BoundPort);
        NetFraming.WriteFrame(raw.GetStream(), frame);
        // A closed socket reads as ready with nothing in it
        PumpUntil(() => raw.Client.Poll(0, SelectMode.SelectRead), "the bad peer was never dropped");

        Assert.Equal(1, _server.ClientCount);
        Assert.Empty(_seen[alice].Looks);
        var bob = Connect("Bob", Blue);
        PumpUntilAllSeeAll("the server stopped serving");
        Assert.Equal(Red, _seen[bob].Looks[IdOf(alice)]);
    }
}
