using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ClientIntentFlowTests : IDisposable
{
    private const double Dt = 1.0 / 30.0;

    private readonly World _server;
    private readonly GameServer _host;
    private World? _client;
    private NetworkClient? _connection;
    private ClientChunkStreamer? _streamer;
    private readonly ClientPrediction _prediction = new();
    private readonly List<NetCellChange> _cells = [];
    private readonly List<NetCellChange> _apply = [];
    private readonly Dictionary<int, bool> _results = new();

    /// <summary>How the harness hands this client the server's fell messages, against the cell updates that carry the
    /// same fell (the server sends a pump's cells first).</summary>
    public enum FellDelivery
    {
        /// <summary>As they come off the wire.</summary>
        AsSent,
        /// <summary>The fell a few frames after its cells.</summary>
        FellLate,
        /// <summary>The fell before its cells.</summary>
        FellFirst,
        /// <summary>The fell never.</summary>
        FellLost,
    }

    private FellDelivery _fellDelivery = FellDelivery.AsSent;
    private bool _fellDelivered;
    // FellFirst: the cell updates waiting for the fell; FellLate: the fells waiting out their frames
    private readonly List<byte[]> _heldBack = [];
    private int _heldFrames;
    private const int LateFellFrames = 4;

    public ClientIntentFlowTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _server = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true);
        _host = new GameServer(_server, "Test World", WorldSeed.Default, 0);
        _host.Operators.Add("Client");
        _host.Start();
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _host.Dispose();
        _client?.SaveAndDispose();
        _server.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;

    private void Connect()
    {
        _connection = new NetworkClient(new ServerAddress("127.0.0.1", _host.BoundPort), "Client", 5.0);
        new Thread(_connection.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (_connection.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 15)
        {
            _host.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, _connection.Status);

        _client = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _client.GetChunkManager().Headless = true;
        _client.Intents.BlockEdited = (x, y, z, _, _) => _prediction.Stage(x, y, z);
        _client.Intents.IntentRaised = SendIntent;
        _streamer = new ClientChunkStreamer(_client.GetChunkManager(),
            (cx, cy, cz) => Send(NetMessage.ChunkRequest, w => { w.Write(cx); w.Write(cy); w.Write(cz); }),
            (cx, cz) => Send(NetMessage.ColumnRequest, w => { w.Write(cx); w.Write(cz); }));
    }

    private void Send(NetMessage message, Action<PacketWriter> body)
    {
        using var writer = new PacketWriter(message);
        body(writer);
        _connection!.Send(writer.ToArray());
    }

    private void SendIntent(WorldIntent intent) =>
        Send(NetMessage.WorldIntent, w => WorldIntentCodec.Write(w, _prediction.Commit(intent.PredictsInventory), intent));

    /// <summary>What ClientSession.HandleNetworkMessage does with the messages this flow needs.</summary>
    private void HandleInbound()
    {
        while (_connection!.Inbound.TryDequeue(out var payload))
        {
            var message = MessageOf(payload);
            if (message == NetMessage.TreeFelled && _fellDelivery == FellDelivery.FellLost)
                continue;
            if (message == NetMessage.TreeFelled && _fellDelivery == FellDelivery.FellLate)
            {
                _heldBack.Add(payload);
                continue;
            }
            if (message == NetMessage.BlockChanges && _fellDelivery == FellDelivery.FellFirst && !_fellDelivered)
            {
                _heldBack.Add(payload);
                continue;
            }

            Handle(payload);
            if (message != NetMessage.TreeFelled || _fellDelivery != FellDelivery.FellFirst) continue;
            foreach (var cells in _heldBack)
                Handle(cells);
            _heldBack.Clear();
        }

        if (_fellDelivery != FellDelivery.FellLate || _heldBack.Count == 0 || ++_heldFrames < LateFellFrames) return;
        foreach (var fell in _heldBack)
            Handle(fell);
        _heldBack.Clear();
    }

    private static NetMessage MessageOf(byte[] payload)
    {
        using var reader = new PacketReader(payload);
        return reader.Message;
    }

    private void Handle(byte[] payload)
    {
        var world = _client!;
        using (var reader = new PacketReader(payload))
        {
            switch (reader.Message)
            {
                case NetMessage.TreeFelled:
                    world.Edits.MirrorFell(TreeFellCodec.Read(reader));
                    _fellDelivered = true;
                    break;
                case NetMessage.ChunkData:
                {
                    var cx = reader.ReadInt();
                    var cy = reader.ReadInt();
                    var cz = reader.ReadInt();
                    _streamer!.ApplyChunk(cx, cy, cz, reader.ReadBytes());
                    break;
                }
                case NetMessage.ColumnTerrain:
                {
                    var cx = reader.ReadInt();
                    var cz = reader.ReadInt();
                    _streamer!.ApplyColumn(cx, cz, reader.ReadBytes());
                    break;
                }
                case NetMessage.BlockCorrection:
                {
                    var seq = reader.ReadInt();
                    ReadCells(reader);
                    _apply.Clear();
                    foreach (var cell in _cells)
                        if (_prediction.Offer(cell, seq))
                            _apply.Add(cell);
                    world.ClientMirror.ApplyNetworkBlockChanges(_apply);
                    break;
                }
                case NetMessage.BlockChanges:
                    ReadCells(reader);
                    _apply.Clear();
                    foreach (var cell in _cells)
                        if (_prediction.Offer(cell, null))
                            _apply.Add(cell);
                    world.ClientMirror.ApplyNetworkBlockChanges(_apply);
                    break;
                case NetMessage.IntentResult:
                {
                    var seq = reader.ReadInt();
                    _results[seq] = reader.ReadBool();
                    _apply.Clear();
                    _prediction.Resolve(seq, _apply);
                    world.ClientMirror.ApplyNetworkBlockChanges(_apply);
                    break;
                }
                case NetMessage.InventoryState:
                {
                    var seq = reader.ReadInt();
                    var data = reader.ReadBytes();
                    if (_prediction.AcceptsInventory(seq))
                        world.Inventory.Import(InventoryNetCodec.Decode(data));
                    break;
                }
            }
        }
    }

    private void ReadCells(PacketReader reader)
    {
        var count = reader.ReadInt();
        _cells.Clear();
        for (var i = 0; i < count; i++)
            _cells.Add(NetCellChangeCodec.Read(reader));
    }

    /// <summary>
    /// One frame of both sides, the server first, as each runs its own loop. The frame ends once
    /// the server has answered every intent sent so far (pumped without advancing its clock), so
    /// loopback scheduling never shifts one intent against another in server time.
    /// </summary>
    private void Frame(bool mining = false)
    {
        _server.Update(Dt, null);
        _host.Pump(Dt);
        Thread.Sleep(1);
        HandleInbound();
        _streamer!.Update(_client!.Camera.Position, Dt);
        _client.Update(Dt, null);
        _client.LeftClick.UpdateBlockBreaking(Dt, mining);

        var sw = Stopwatch.StartNew();
        while (_prediction.LastSeq > 0 && !_results.ContainsKey(_prediction.LastSeq) && sw.Elapsed.TotalSeconds < 5)
        {
            _host.Pump(0);
            Thread.Sleep(1);
            HandleInbound();
        }
    }

    private (ushort Id, byte State) ServerCell(Vector3 cell)
    {
        Assert.True(_server.GetChunkManager().TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out var state));
        return (id, state);
    }

    private ushort ClientCell(Vector3 cell) =>
        _client!.GetChunkManager().TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out _) ? id : ushort.MaxValue;

    private void SetServerCell(int x, int y, int z, ushort id, byte state = 0)
    {
        var chunk = _server.GetChunkManager().ChunkAt(x, y, z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
        chunk.SetBlockRaw(lx, ly, lz, id, state);
    }

    /// <summary>
    /// Connects and clears the pocket the server tests use around the spawn: a dirt floor under the feet and air for
    /// four rows above it, seven blocks across. Returns the feet cell.
    /// </summary>
    private (int X, int Y, int Z) ConnectInPocket()
    {
        Connect();
        var eye = _connection!.Server!.Value.Spawn;
        var fx = (int)MathF.Floor(eye.X);
        var fy = (int)MathF.Floor(eye.Y - Camera.EyeHeight + 1e-3f);
        var fz = (int)MathF.Floor(eye.Z);

        var manager = _server.GetChunkManager();
        var sw = Stopwatch.StartNew();
        bool ServerLoaded()
        {
            for (var x = fx - 3; x <= fx + 3; x++)
            for (var y = fy - 1; y <= fy + 4; y++)
            for (var z = fz - 3; z <= fz + 3; z++)
                if (!manager.TryGetCell(x, y, z, out _, out _))
                    return false;
            return true;
        }
        while (!ServerLoaded() && sw.Elapsed.TotalSeconds < 60)
        {
            _server.Update(0.05, null);
            _host.Pump(0.05);
        }
        Assert.True(ServerLoaded());
        for (var x = fx - 3; x <= fx + 3; x++)
        for (var y = fy - 1; y <= fy + 4; y++)
        for (var z = fz - 3; z <= fz + 3; z++)
            SetServerCell(x, y, z, y == fy - 1 ? Dirt : BlockType.Air);
        return (fx, fy, fz);
    }

    [Theory]
    [InlineData(FellDelivery.AsSent, 1)]
    [InlineData(FellDelivery.FellLate, 1)]
    [InlineData(FellDelivery.FellFirst, 1)]
    [InlineData(FellDelivery.FellLost, 1)]
    // Two trees of one chunk: its new mesh lacks both, so they have to show together
    [InlineData(FellDelivery.AsSent, 2)]
    [InlineData(FellDelivery.FellLate, 2)]
    public void AClientNeverShowsAFelledTreeMissingOrTwice(FellDelivery delivery, int trees)
    {
        var (fx, fy, fz) = ConnectInPocket();
        // Slim natural oaks in the pocket (too thin to leave a stump, so all of each falls): a root on the floor,
        // three logs up and a leaf cap
        var oak = TreeSpeciesRegistry.Require("oak");
        var roots = new List<Vector3> { new(fx + 2, fy, fz + 1) };
        if (trees == 2) roots.Add(new Vector3(fx + 2, fy, fz - 1));
        var cells = new List<Vector3>();
        foreach (var root in roots)
        {
            SetServerCell((int)root.X, fy, (int)root.Z, oak.WoodId, WoodState.Encode(3, WoodState.ParentRoot, false));
            cells.Add(root);
            for (var dy = 1; dy <= 3; dy++)
            {
                SetServerCell((int)root.X, fy + dy, (int)root.Z, oak.WoodId, WoodState.Encode(3, TreeDirections.Down, false));
                cells.Add(root + new Vector3(0, dy, 0));
            }
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                SetServerCell((int)root.X + dx, fy + 3, (int)root.Z + dz, oak.LeavesId, LeafState.Encode(LeafState.MaxHydration, false));
                var leaf = root + new Vector3(dx, 3, dz);
                if (!cells.Contains(leaf)) cells.Add(leaf);
            }
        }

        // The client stands in the pocket and waits until the whole tree is drawn there
        _client!.Camera.TestTeleport(new Vector3(fx + 0.5f, fy + Camera.EyeHeight + 0.01f, fz + 0.5f), 0f, 0f);
        var sw = Stopwatch.StartNew();
        while (cells.Any(cell => ClientCell(cell) is 0 or ushort.MaxValue) && sw.Elapsed.TotalSeconds < 30)
            Frame();
        Assert.All(cells, cell => Assert.NotEqual(0, ClientCell(cell)));
        var manager = _client.GetChunkManager();
        var treeChunks = cells.Select(VoxelCoords.ChunkPosOf).ToHashSet();
        bool IsDrawn() => treeChunks.All(pos => manager.Chunks.TryGetValue(pos, out var chunk) && chunk.IsMeshed);
        while (!IsDrawn() && sw.Elapsed.TotalSeconds < 60)
            Frame();
        Assert.True(IsDrawn());
        for (var i = 0; i < 30; i++)
            Frame();

        // Every mesh the client swaps in from here on: one that shows a tree chunk without its cells must come with
        // a falling copy that can be drawn
        var missing = 0;
        var shownWithout = new HashSet<Vector3>();
        var rebuiltWithout = 0;
        var frame = 0;
        var firstRebuildFrame = -1;
        manager.MeshSchedulerForTests.MeshBeforeApplyForTests = (chunk, _) =>
        {
            if (!treeChunks.Contains(chunk.Position)) return;
            if (!cells.Any(cell => VoxelCoords.ChunkPosOf(cell) == chunk.Position && ClientCell(cell) != oak.WoodId
                                    && ClientCell(cell) != oak.LeavesId))
                return;
            rebuiltWithout++;
            shownWithout.Add(chunk.Position);
            if (firstRebuildFrame < 0) firstRebuildFrame = frame;
            if (_client.Toppling.Count < trees || !_client.Toppling.All(tree => tree.IsMeshReady))
                missing++;
        };

        _fellDelivery = delivery;
        Assert.True(_host.TryGetPlayer(_connection!.Server!.Value.PlayerId, out var player));
        foreach (var root in roots)
            Assert.True(_server.Actions.BreakBlockFor(player.Context, root));
        var fellFrame = frame;
        sw.Restart();
        while (rebuiltWithout == 0 && sw.Elapsed.TotalSeconds < 15)
        {
            Frame();
            frame++;
            // The holds count game time, which runs far faster here than the workers they wait for
            Assert.True(manager.MeshSchedulerForTests.DrainMeshWork(TimeSpan.FromSeconds(10)));
            // A copy that is drawn stands beside no chunk that still shows its tree
            if (_client.Toppling.Any(tree => tree.IsMeshReady))
                Assert.Superset(treeChunks, shownWithout);
        }

        Assert.True(rebuiltWithout > 0, "the client never rebuilt the felled tree's chunks");
        Assert.All(cells, cell => Assert.Equal(0, ClientCell(cell)));
        if (delivery == FellDelivery.FellLost)
        {
            // No fell ever came: nothing falls, and the cells' grace holds the chunks no longer than it lasts
            Assert.Empty(_client.Toppling);
            Assert.InRange((firstRebuildFrame - fellFrame) * Dt, 0, SimulationConfig.TreeFellCellGraceSeconds + 10 * Dt);
            return;
        }
        Assert.Equal(trees, _client.Toppling.Count);
        Assert.Equal(0, missing);
    }

    [Fact]
    public void TheClientsOwnMiningAndPlacingAreReplayedByTheServer()
    {
        var (fx, fy, fz) = ConnectInPocket();
        var front = new Vector3(fx + 2, fy + 1, fz);
        SetServerCell(fx + 2, fy + 1, fz, Dirt);

        // The client stands on the pocket's floor, aimed at the middle of the front block
        var standing = new Vector3(fx + 0.5f, fy + Camera.EyeHeight + 0.01f, fz + 0.5f);
        var toFront = front + new Vector3(0.5f) - standing;
        var pitch = MathF.Atan2(toFront.Y, new Vector2(toFront.X, toFront.Z).Length()) * 180f / MathF.PI;
        _client!.Camera.TestTeleport(standing, 0f, pitch);
        var sw = Stopwatch.StartNew();
        while (ClientCell(front) != Dirt && sw.Elapsed.TotalSeconds < 30)
            Frame();
        Assert.Equal(Dirt, ClientCell(front));

        // Hold the button: the client mines at its own pace and the server agrees
        sw.Restart();
        while (ClientCell(front) != 0 && sw.Elapsed.TotalSeconds < 30)
            Frame(mining: true);
        Assert.Equal(0, ClientCell(front));
        // A client never rolls loot of its own
        Assert.Empty(_client.Drops);
        sw.Restart();
        while ((ServerCell(front).Id != 0 || _prediction.PendingCellCount > 0) && sw.Elapsed.TotalSeconds < 15)
            Frame();
        Assert.Equal(0, ServerCell(front).Id);
        Assert.DoesNotContain(false, _results.Values);

        // The loot reaches this client's inventory from the server, not from its own break
        sw.Restart();
        while (_client.Inventory.CountFor(Dirt) == 0 && sw.Elapsed.TotalSeconds < 15)
            Frame();
        Assert.True(_client.Inventory.CountFor(Dirt) > 0, "the mined dirt never reached the client's inventory");
        Assert.True(_host.TryGetPlayer(_connection.Server!.Value.PlayerId, out var player));
        Assert.Equal(player.Inventory.CountFor(Dirt), _client.Inventory.CountFor(Dirt));

        // Placing it back: the client's own right-click goes out as a placement the server makes
        var owned = player.Inventory.CountFor(Dirt);
        Assert.Equal(Dirt, _client.Inventory.SelectedBlockId);
        var floorAhead = new Vector3(fx + 2, fy - 1, fz);
        var toFloor = new Vector3(fx + 2.5f, fy - 0.001f, fz + 0.5f) - _client.Camera.Position;
        var down = MathF.Atan2(toFloor.Y, new Vector2(toFloor.X, toFloor.Z).Length()) * 180f / MathF.PI;
        _client.Camera.TestTeleport(_client.Camera.Position, 0f, down);
        Frame();
        Assert.True(_client.RightClick.TryUseSelected(World.InteractionReach));
        var placed = floorAhead + Vector3.UnitY;
        Assert.Equal(Dirt, ClientCell(placed));
        sw.Restart();
        while ((ServerCell(placed).Id != Dirt || _prediction.PendingCellCount > 0) && sw.Elapsed.TotalSeconds < 15)
            Frame();
        Assert.Equal(Dirt, ServerCell(placed).Id);
        Assert.Equal(owned - 1, player.Inventory.CountFor(Dirt));
        Assert.Equal(player.Inventory.CountFor(Dirt), _client.Inventory.CountFor(Dirt));
        Assert.DoesNotContain(false, _results.Values);
    }
}
