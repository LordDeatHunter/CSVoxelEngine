using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

/// <summary>
/// A real client-mode <see cref="World"/> against a real <see cref="GameServer"/> over loopback,
/// wired the way the game wires them (predictions staged through <see cref="World.BlockEdited"/>,
/// intents sent from <see cref="World.IntentRaised"/>, answers sorted by
/// <see cref="ClientPrediction"/>): the client's own mining and placing loops produce intents the
/// server accepts and replays, the client never rolls loot of its own, and both worlds end on the
/// same cells and the same inventory. A tree the server fells never goes missing on the client: its chunks keep
/// the standing tree's mesh until the falling copy can be drawn, whichever order its cells and its fell arrive in.
/// </summary>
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
    // Called around each server cell batch the client applies (NetMessage.BlockChanges), before and after
    private Action<IReadOnlyList<NetCellChange>>? _beforeBlockChanges;
    private Action<IReadOnlyList<NetCellChange>>? _afterBlockChanges;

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
        _client.BlockEdited = (x, y, z, _, _) => _prediction.Stage(x, y, z);
        _client.IntentRaised = SendIntent;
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
                    _beforeBlockChanges?.Invoke(_apply);
                    world.ClientMirror.ApplyNetworkBlockChanges(_apply);
                    _afterBlockChanges?.Invoke(_apply);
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
    [InlineData(FellDelivery.AsSent)]
    [InlineData(FellDelivery.FellLate)]
    [InlineData(FellDelivery.FellFirst)]
    [InlineData(FellDelivery.FellLost)]
    public void AClientNeverShowsAFelledTreeMissing(FellDelivery delivery)
    {
        var (fx, fy, fz) = ConnectInPocket();
        // A slim natural oak in the pocket (too thin to leave a stump, so all of it falls): a root on the floor,
        // three logs up and a leaf cap
        var oak = TreeSpeciesRegistry.Require("oak");
        var root = new Vector3(fx + 2, fy, fz + 1);
        var cells = new List<Vector3> { root };
        SetServerCell((int)root.X, fy, (int)root.Z, oak.WoodId, WoodState.Encode(3, WoodState.ParentRoot, false));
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
            cells.Add(root + new Vector3(dx, 3, dz));
        }

        // The client stands in the pocket and waits until the whole tree is drawn there
        _client!.Camera.TestTeleport(new Vector3(fx + 0.5f, fy + Camera.EyeHeight + 0.01f, fz + 0.5f), 0f, 0f);
        var sw = Stopwatch.StartNew();
        while (cells.Any(cell => ClientCell(cell) is 0 or ushort.MaxValue) && sw.Elapsed.TotalSeconds < 30)
            Frame();
        Assert.All(cells, cell => Assert.NotEqual(0, ClientCell(cell)));
        for (var i = 0; i < 30; i++)
            Frame();

        // Every mesh the client swaps in from here on: one that shows a tree chunk without its cells must come with
        // a falling copy that can be drawn
        var manager = _client.GetChunkManager();
        var treeChunks = cells.Select(VoxelCoords.ChunkPosOf).ToHashSet();
        var missing = 0;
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
            if (firstRebuildFrame < 0) firstRebuildFrame = frame;
            if (_client.Toppling.Count == 0 || !_client.Toppling.All(tree => tree.IsMeshReady))
                missing++;
        };

        _fellDelivery = delivery;
        Assert.True(_host.TryGetPlayer(_connection!.Server!.Value.PlayerId, out var player));
        Assert.True(_server.BreakBlockFor(player.Context, root));
        var fellFrame = frame;
        sw.Restart();
        while (rebuiltWithout == 0 && sw.Elapsed.TotalSeconds < 15)
        {
            Frame();
            frame++;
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
        Assert.Single(_client.Toppling);
        Assert.Equal(0, missing);
    }

    [Fact]
    public void AClientsBellSwingsOnceForAStrokeTheServerMade()
    {
        var (fx, fy, fz) = ConnectInPocket();
        var bell = BlockType.Types.Values.First(t => t.IsBell).Id;
        var cell = new Vector3(fx + 2, fy + 1, fz);
        SetServerCell(fx + 2, fy + 2, fz, Dirt);
        SetServerCell(fx + 2, fy + 1, fz, bell);

        var standing = new Vector3(fx + 0.5f, fy + Camera.EyeHeight + 0.01f, fz + 0.5f);
        var toBell = cell + new Vector3(0.5f) - standing;
        var pitch = MathF.Atan2(toBell.Y, new Vector2(toBell.X, toBell.Z).Length()) * 180f / MathF.PI;
        _client!.Camera.TestTeleport(standing, 0f, pitch);
        var sw = Stopwatch.StartNew();
        while (ClientCell(cell) != bell && sw.Elapsed.TotalSeconds < 30)
            Frame();
        Assert.Equal(bell, ClientCell(cell));

        var heard = 0;
        _client.BellSwings.Rung += _ => heard++;
        Assert.True(_client.RightClick.TryUseSelected(World.InteractionReach));
        // The click alone moves nothing here: the server has not struck it yet
        Assert.Equal(0, heard);

        sw.Restart();
        while (heard == 0 && sw.Elapsed.TotalSeconds < 15)
            Frame();
        Assert.Equal(1, heard);
        Frame();
        Assert.Contains(_client.BellSwings.Active, swing => swing.Cell == cell);
        Assert.NotEqual(0, ServerCell(cell).State);
        for (var i = 0; i < 20; i++)
            Frame();
        Assert.Equal(1, heard);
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
    /// <summary>
    /// A server fluid flow mirrored on a client rebuilds only what singleplayer would: every cell batch dirties the
    /// chunks its changed cells are in or border, plus the whole light reach of the cells whose swap changes light or
    /// shadow, and no other chunk. Water never changes light, so its flow rebuilds only the chunks it is in or borders;
    /// lava glows, so every chunk its front can light is rebuilt. Once the flow settles, every mesh in its reach is the one a fresh
    /// build makes.
    /// </summary>
    [Theory]
    [InlineData("water", false)]
    [InlineData("lava", true)]
    public void AClientRelightsOnlyForASwapThatChangesLight(string fluidName, bool glows)
    {
        var (fx, fy, fz) = ConnectInPocket();
        var manager = _client!.GetChunkManager();
        var scheduler = manager.MeshSchedulerForTests;
        var fluid = ContentRegistry.RequireBlock(fluidName).Id;
        Assert.Equal(glows, ChunkCellCache.ChangesLightOrShadow(BlockType.Air, fluid));

        // Every mesh the client applies, kept by chunk, to hold against a fresh build once the flow settles
        var meshes = new Dictionary<Vector3, byte[][]>();
        var frame = 0;
        var lastReachMesh = 0;
        var reach = new HashSet<long>();
        scheduler.MeshBeforeApplyForTests = (chunk, mesh) =>
        {
            meshes[chunk.Position] = Geometry(mesh);
            if (reach.Contains(ChunkKey.Pack(chunk.Position))) lastReachMesh = frame;
        };

        // A fluid source walled in by dirt in a corner of the pocket: breaking the west wall lets it out on the floor
        var source = new Vector3(fx + 2, fy, fz + 2);
        var dam = source - Vector3.UnitX;
        SetServerCell(fx + 2, fy, fz + 2, fluid, FluidState.Source);
        foreach (var wall in new[] { dam, source + Vector3.UnitX, source + Vector3.UnitZ, source - Vector3.UnitZ })
            SetServerCell((int)wall.X, (int)wall.Y, (int)wall.Z, Dirt);
        _client.Camera.TestTeleport(new Vector3(fx - 2.5f, fy + Camera.EyeHeight + 0.01f, fz - 2.5f), 0f, 0f);
        var sw = Stopwatch.StartNew();
        while ((ClientCell(source) != fluid || ClientCell(dam) != Dirt) && sw.Elapsed.TotalSeconds < 30)
            Frame();
        Assert.Equal(fluid, ClientCell(source));
        foreach (var key in ReachOf((int)source.X, (int)source.Y, (int)source.Z))
            reach.Add(key);
        // The chunks round the pocket done streaming in: none of them meshed for a while
        const int quietFrames = 60;
        sw.Restart();
        while (frame - lastReachMesh < quietFrames && sw.Elapsed.TotalSeconds < 30)
        {
            Frame();
            frame++;
        }

        // Around every batch: the chunks round the pocket that were clean before it and dirty after it are the ones
        // it dirtied
        var previous = new List<ushort>();
        var cleanBefore = new List<long>();
        var fluidBatches = 0;
        var fluidDirtied = 0;
        var relitBeyondTouched = 0;
        var lastFluidBatch = 0;
        _beforeBlockChanges = cells =>
        {
            previous.Clear();
            cleanBefore.Clear();
            foreach (var cell in cells)
                previous.Add(ClientCell(new Vector3(cell.X, cell.Y, cell.Z)));
            foreach (var key in reach)
                if (manager.Chunks.ContainsPacked(key) && !scheduler.IsDirty(key))
                    cleanBefore.Add(key);
        };
        _afterBlockChanges = cells =>
        {
            var touched = new HashSet<long>();
            var relit = new HashSet<long>();
            var flows = false;
            var flowRelights = false;
            for (var i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                // Unloaded (the mirror skips it) or already the value
                if (previous[i] == ushort.MaxValue || previous[i] == cell.Id) continue;
                var flow = cell.Id == fluid || previous[i] == fluid;
                flows |= flow;
                ChunkCellCache.AddTouchedChunks(cell.X, cell.Y, cell.Z, touched);
                if (!ChunkCellCache.ChangesLightOrShadow(previous[i], cell.Id)) continue;
                relit.UnionWith(ReachOf(cell.X, cell.Y, cell.Z));
                flowRelights |= flow;
            }
            foreach (var key in cleanBefore)
            {
                var dirty = scheduler.IsDirty(key);
                // Never a chunk the batch cannot have changed the mesh of, always one whose light it changed
                Assert.False(dirty && !touched.Contains(key) && !relit.Contains(key),
                    $"chunk {ChunkKey.ToVector3(key)} was rebuilt though the batch cannot change its mesh");
                Assert.False(!dirty && relit.Contains(key), $"chunk {ChunkKey.ToVector3(key)} was not relit");
                if (!dirty || !flows) continue;
                fluidDirtied++;
                if (flowRelights && !touched.Contains(key)) relitBeyondTouched++;
            }
            if (!flows) return;
            fluidBatches++;
            lastFluidBatch = frame;
        };

        Assert.True(_host.TryGetPlayer(_connection!.Server!.Value.PlayerId, out var player));
        Assert.True(_server.BreakBlockFor(player.Context, dam));
        // Flowing until neither a cell nor a mesh in its reach has changed for a while
        sw.Restart();
        while ((fluidBatches == 0 || frame - Math.Max(lastFluidBatch, lastReachMesh) < quietFrames)
               && sw.Elapsed.TotalSeconds < 90)
        {
            Frame();
            frame++;
        }
        Console.WriteLine($"{fluidName}: {fluidBatches} batches dirtied {fluidDirtied} chunks, " +
                          $"{relitBeyondTouched} of them beyond the touched ones");
        Assert.True(fluidBatches > 1, $"the client saw {fluidBatches} batches of the {fluidName} flow");
        Assert.True(frame - Math.Max(lastFluidBatch, lastReachMesh) >= quietFrames, $"the {fluidName} never settled");
        Assert.Equal(glows, relitBeyondTouched > 0);

        // Settled: every mesh round the pocket is what a fresh build of the same cells makes
        var compared = 0;
        foreach (var key in reach)
        {
            var pos = ChunkKey.ToVector3(key);
            if (!manager.Chunks.TryGetPacked(key, out var chunk) || !meshes.TryGetValue(pos, out var shown)) continue;
            var fresh = chunk.GenerateMeshData(manager, greedy: true, shadowCasters: true);
            if (fresh == null) continue;
            var rebuilt = Geometry(fresh);
            for (var part = 0; part < shown.Length; part++)
                Assert.True(shown[part].AsSpan().SequenceEqual(rebuilt[part]), $"chunk {pos} shows a stale mesh");
            compared++;
        }
        Assert.True(compared > 0, "no chunk round the pocket was compared");
    }

    // The loaded-or-not chunks whose light volume holds a cell (ChunkManager.MarkLightDirty's reach)
    private static IEnumerable<long> ReachOf(int x, int y, int z)
    {
        const int radius = LightingConfig.LightPropagationRadius;
        var low = VoxelCoords.ChunkPosOf(x - radius, y - radius, z - radius);
        var high = VoxelCoords.ChunkPosOf(x + radius, y + radius, z + radius);
        for (var cx = (int)low.X; cx <= (int)high.X; cx++)
        for (var cy = (int)low.Y; cy <= (int)high.Y; cy++)
        for (var cz = (int)low.Z; cz <= (int)high.Z; cz++)
            yield return ChunkKey.Pack(cx, cy, cz);
    }

    // A mesh's geometry as bytes (the lists go back to a pool once applied)
    private static byte[][] Geometry(ChunkMeshData mesh) =>
    [
        MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.Vertices)).ToArray(),
        MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.Indices)).ToArray(),
        MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.TranslucentVertices)).ToArray(),
        MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh.TranslucentIndices)).ToArray(),
    ];
}
