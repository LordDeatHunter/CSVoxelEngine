using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VoxelEngine.Chunks;
using VoxelEngine.Lod;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>Answers a client's streaming requests from the loaded world: chunks, column terrain and far-LOD regions, the
/// regions queued, built one at a time on a pool thread and sent a bounded number of pages per Pump. A column not generated
/// yet is generated on a pool thread too, its request waiting. All of it is paced by what the client's connection takes
/// (<see cref="HasRoom"/>). Main thread only but for those builds.</summary>
internal sealed class StreamRequests
{
    private readonly ServerState _state;
    private readonly Func<int, int, int, LodMeshData?>? _meshProducer;

    // Far-LOD region requests waiting to be built, one at a time. Each
    // connection's own set dedupes a region it re-asked for while still queued.
    private readonly LinkedList<(ClientConnection Client, int Level, int Rx, int Rz, int Nonce)> _lodQueue = new();
    private readonly Dictionary<(ClientConnection Client, int Level, int Rx, int Rz),
        LinkedListNode<(ClientConnection Client, int Level, int Rx, int Rz, int Nonce)>> _queuedNodes = [];
    private readonly LodEditInvalidations _invalidations = new();
    private Outbound? _active;
    private Build? _build;
    // The columns being generated on a pool thread for the requests waiting for them, and those the next batch takes
    private Task _columnBuild = Task.CompletedTask;
    private readonly List<(int X, int Z)> _missingColumns = [];
    private const int MaxColumnsPerBuild = 16;
    private const int MaxQueueScanPerPump = 64;
    private const int MaxPagesPerPump = 8;

    /// <summary>The waiting bytes from which a client is sent no more of the world for now.</summary>
    internal long BulkQueueBytes { get; init; } = NetworkConfig.NetBulkQueueBytes;

    private sealed class Outbound(ClientConnection client, LodTransfer.Begin begin, byte[] bytes)
    {
        internal ClientConnection Client = client;
        internal LodTransfer.Begin Header = begin;
        internal byte[] Bytes = bytes;
        internal int NextPage;
        internal bool Began;
        internal bool Stale;
    }

    /// <summary>The region being built on a pool thread, for the request that asked for it. The task gives its encoded
    /// bytes with their header, or null while a column of it is not scanned yet.</summary>
    private sealed class Build(ClientConnection client, LodTransfer.Key region, int nonce,
        Task<(LodTransfer.Begin Header, byte[] Bytes)?> result)
    {
        internal readonly ClientConnection Client = client;
        internal readonly LodTransfer.Key Region = region;
        internal readonly int Nonce = nonce;
        internal readonly Task<(LodTransfer.Begin Header, byte[] Bytes)?> Result = result;
        internal bool Stale;
    }

    /// <summary>A column record changed on the server (<see cref="LodManager.ColumnRecordChanged"/>): every client
    /// holding a region over it re-asks, and a transfer or a refused build of such a region is stale.</summary>
    internal void OnColumnRecordChanged(int cx, int cz, int levels)
    {
        _invalidations.AddColumn(cx, cz, levels);
        if (_active is { } active && _invalidations.Affects(active.Header.Region))
            active.Stale = true;
        if (_build is { } build && _invalidations.Affects(build.Region))
            build.Stale = true;
        foreach (var client in _state.Clients.Values)
            if (client.LodFailedKey is { } failed &&
                _invalidations.Affects(new LodTransfer.Key(failed.Level, failed.Rx, failed.Rz)))
                client.LodFailedUntil = 0;
    }

    internal StreamRequests(ServerState state, Func<int, int, int, LodMeshData?>? meshProducer = null)
    {
        _state = state;
        _meshProducer = meshProducer;
    }

    internal void OnChunkRequest(ClientConnection client, PacketReader reader)
    {
        client.Chunks.StartStreaming();
        Ask(client, new TerrainRequests.Request(reader.ReadInt(), reader.ReadInt(), reader.ReadInt()));
    }

    internal void OnColumnRequest(ClientConnection client, PacketReader reader)
    {
        Ask(client, new TerrainRequests.Request(reader.ReadInt(), null, reader.ReadInt()));
    }

    private void Ask(ClientConnection client, TerrainRequests.Request request)
    {
        // Only on a connection that had a backlog of late: a fast one asks again because it unloaded the chunk
        if (_state.Elapsed - client.BehindAt < NetworkConfig.NetTerrainRepeatSeconds
            && client.Terrain.IsOnItsWay(request, _state.Elapsed)) return;
        client.Terrain.Add(request);
    }

    /// <summary>
    /// Answers the waiting chunk and column requests of every client whose connection keeps up. A chunk is captured only
    /// as it is queued, so every later cell change goes out after it. <paramref name="columnServed"/> sends what else
    /// belongs to a column. A column nobody has generated yet stays waiting: worked out here, a client that teleported far
    /// would hold up the server for everyone.
    /// </summary>
    internal void ServeTerrain(Action<ClientConnection, int, int> columnServed)
    {
        var columns = _state.World.GetChunkManager().ColumnSource;
        _missingColumns.Clear();
        foreach (var client in _state.Clients.Values)
            for (var waiting = client.Terrain.Count; waiting > 0 && HasRoom(client) && client.Terrain.TryTake(out var request); waiting--)
            {
                if (request.Y is { } y)
                {
                    // Only loaded chunks are sent: a request never forces generation, so it cannot
                    // make the server build chunks it would not already have loaded around the players.
                    if (!_state.World.GetChunkManager().TryCaptureChunk(request.X, y, request.Z, out var snapshot)) continue;
                    SendChunk(client, request.X, y, request.Z, snapshot);
                    client.Terrain.NoteSent(request, _state.Elapsed);
                    continue;
                }

                if (!columns.TryPeek(request.X, request.Z, out var terrain))
                {
                    client.Terrain.Add(request);
                    if (_missingColumns.Count < MaxColumnsPerBuild) _missingColumns.Add((request.X, request.Z));
                    continue;
                }

                SendColumn(client, request.X, request.Z, terrain);
                client.Terrain.NoteSent(request, _state.Elapsed);
                columnServed(client, request.X, request.Z);
            }
        BuildMissingColumns(columns);
    }

    private void BuildMissingColumns(IColumnSource columns)
    {
        if (_missingColumns.Count == 0 || !_columnBuild.IsCompleted) return;
        if (_columnBuild.Exception?.InnerException is { } failure)
            Log.Warn($"net: could not generate a column a client asked for: {failure.Message}");
        var batch = _missingColumns.ToArray();
        _columnBuild = Task.Run(() => SharedCacheBuilds.RunJoined(() =>
        {
            foreach (var (x, z) in batch) columns.TryGet(x, z, out _);
            return batch.Length;
        }));
    }

    private bool HasRoom(ClientConnection client)
    {
        if (client.WaitingBytes < BulkQueueBytes) return true;
        client.BehindAt = _state.Elapsed;
        return false;
    }

    // The terrain is exactly what this server's own mesher reads for the column (heights, water levels, corner climate)
    // from the world's source - worldgen, or an imported map where it supplies the column - so a client derives nothing
    // from worldgen.
    private static void SendColumn(ClientConnection client, int cx, int cz, ColumnTerrain terrain)
    {
        client.Send(() =>
        {
            using var writer = new PacketWriter(NetMessage.ColumnTerrain);
            writer.Write(cx);
            writer.Write(cz);
            writer.WriteBytes(ChunkNetCodec.EncodeColumn(terrain));
            return writer.ToArray();
        });
    }

    internal void OnLodRegionRequest(ClientConnection client, PacketReader reader)
    {
            var level = reader.ReadInt();
            var rx = reader.ReadInt();
            var rz = reader.ReadInt();
            var nonce = reader.ReadInt();
            if (level < 0 || level >= LodRegion.Levels.Length || nonce <= 0)
                return;
            var key = (level, rx, rz);
            if (client.LodFailedKey == key && _state.Elapsed < client.LodFailedUntil)
                return;
            if (client.LodLedger.Nonces.TryGetValue(key, out var oldNonce))
            {
                if (oldNonce == nonce) return;
                RemoveQueued(client, key, oldNonce);
            }
            if (!client.LodLedger.Request(key, nonce, NetworkConfig.NetLodInFlightMax)) return;
            // Queued, not built here: a joining client asks for hundreds of regions, and
            // ServeLodRequests builds them one after another. A region already queued for
            // this client is not queued twice.
            Enqueue(client, level, rx, rz, nonce);
    }

    internal void OnLodAck(ClientConnection client, PacketReader reader)
    {
        var nonce = reader.ReadInt();
        var key = (reader.ReadInt(), reader.ReadInt(), reader.ReadInt());
        var generation = reader.ReadInt();
        var status = reader.ReadByte();
        if (status is not (LodTransfer.Applied or LodTransfer.Rejected or LodTransfer.Canceled))
            return;
        if (status == LodTransfer.Canceled && client.LodLedger.CancelQueued(key, nonce))
        {
            RemoveQueued(client, key, nonce);
            return;
        }
        if (!client.LodLedger.Acknowledge(key, nonce, generation, status))
            return;
        if (_active is { } active && ReferenceEquals(active.Client, client) &&
            active.Header.Nonce == nonce)
            _active = null;
    }

    private void RemoveQueued(ClientConnection client, (int Level, int Rx, int Rz) key, int nonce)
    {
        var lookup = (client, key.Level, key.Rx, key.Rz);
        if (_queuedNodes.TryGetValue(lookup, out var node) && node.Value.Nonce == nonce)
        { _lodQueue.Remove(node); _queuedNodes.Remove(lookup); }
    }

    private void Enqueue(ClientConnection client, int level, int rx, int rz, int nonce)
    {
        var lookup = (client, level, rx, rz);
        _queuedNodes[lookup] = _lodQueue.AddLast((client, level, rx, rz, nonce));
    }

    internal void RemoveClient(ClientConnection client)
    {
        foreach (var key in client.LodLedger.Queued)
            RemoveQueued(client, key, client.LodLedger.Nonces.GetValueOrDefault(key));
        client.LodLedger.Clear();
        if (_active is { } active && ReferenceEquals(active.Client, client)) _active = null;
    }

    // Answers a request with no region: the client may ask again after the resend delay
    private void Refuse(ClientConnection client, (int Level, int Rx, int Rz) key, int nonce, int level, int rx, int rz)
    {
        client.LodFailedKey = key;
        client.LodFailedUntil = _state.Elapsed + NetworkConfig.NetLodResendSeconds;
        SendComplete(client,
            new LodTransfer.Begin(nonce, new LodTransfer.Key(level, rx, rz), _invalidations.Generation, 0, 0, []),
            LodTransfer.Rejected);
        client.LodLedger.CancelQueued(key, nonce);
    }

    /// <summary>
    /// Sends the next pages of the region in transfer; with none, takes up the finished build and starts the next
    /// queued one, oldest first. An entry whose client has gone since is dropped unbuilt.
    /// </summary>
    internal void ServeLodRequests()
    {
        _invalidations.Drain((key, generation) =>
        {
            foreach (var client in _state.Clients.Values)
            {
                if (client.Removed) continue;
                using var invalidation = new PacketWriter(NetMessage.LodRegionInvalidate);
                invalidation.Write(key.Level).Write(key.X).Write(key.Z).Write(generation);
                client.Send(invalidation.ToArray());
            }
        });
        // A writer may edit a region between its build and its last page. The client
        // receives the invalidation first and the failed completion never publishes it.
        if (_active is { Stale: true } stale)
        {
            SendComplete(stale.Client, stale.Header, LodTransfer.Rejected);
            stale.Client.LodLedger.ReleaseRaw();
            _active = null;
        }
        foreach (var client in _state.Clients.Values)
            if (client.LodLedger.Expire(_state.Elapsed, NetworkConfig.NetLodResendSeconds))
            {
                if (_active is { } timed && ReferenceEquals(timed.Client, client))
                    _active = null;
            }
        if (_active is { } abandoned &&
            (abandoned.Client.Removed || !_state.Clients.ContainsKey(abandoned.Client.Id)))
            _active = null;
        if (_active == null)
        {
            TakeFinishedBuild();
            if (_active == null && _build == null)
            {
                StartNextBuild();
                TakeFinishedBuild();
            }
        }
        if (_active is not { } transfer) return;
        if (!transfer.Began)
        {
            using var begin = new PacketWriter(NetMessage.LodRegionBegin);
            LodTransfer.WriteBegin(begin, transfer.Header);
            transfer.Client.Send(begin.ToArray());
            transfer.Began = true;
            transfer.Client.LodLedger.Progress(_state.Elapsed);
        }
        var budget = MaxPagesPerPump;
        while (budget-- > 0 && transfer.NextPage < transfer.Header.Pages && HasRoom(transfer.Client))
        {
            using var page = new PacketWriter(NetMessage.LodRegionPage);
            LodTransfer.WritePage(page, transfer.Header.Nonce, transfer.NextPage,
                transfer.Bytes, transfer.Header.Generation);
            transfer.Client.Send(page.ToArray());
            transfer.NextPage++;
            transfer.Client.LodLedger.Progress(_state.Elapsed);
        }
        if (transfer.NextPage != transfer.Header.Pages) return;
        SendComplete(transfer.Client, transfer.Header, LodTransfer.Applied);
        transfer.Client.LodLedger.ReleaseRaw();
        _active = null; // raw logical bytes released; client credit still awaits its ACK
    }

    // Starts building the oldest queued request that can go out. Rotates at most 64 small queue entries per Pump: a
    // stalled client's missing ACK cannot hold the one server-wide 12 MiB serialization slot against other clients
    private void StartNextBuild()
    {
        for (var scan = Math.Min(_lodQueue.Count, MaxQueueScanPerPump); scan > 0; scan--)
        {
            var (client, level, rx, rz, nonce) = _lodQueue.First!.Value;
            _lodQueue.RemoveFirst();
            _queuedNodes.Remove((client, level, rx, rz));
            if (!IsWanted(client, (level, rx, rz), nonce)) continue;
            // The chunks a client still waits for come before anything far away
            if (!client.LodLedger.Available || client.Terrain.Count > 0)
            {
                Enqueue(client, level, rx, rz, nonce);
                continue;
            }

            var region = new LodTransfer.Key(level, rx, rz);
            _build = new Build(client, region, nonce, BuildRegion(region, nonce));
            return;
        }
    }

    private Task<(LodTransfer.Begin Header, byte[] Bytes)?> BuildRegion(LodTransfer.Key region, int nonce)
    {
        // The producer is a test's: it runs here and now
        if (_meshProducer is { } producer)
            return Task.FromResult(Pack(region, nonce, producer(region.Level, region.X, region.Z)));
        var cells = _state.World.GetLodManager().Cells;
        var source = _state.World.GetChunkManager().WorldSource;
        return Task.Run(() => Pack(region, nonce, LodRegion.BuildMeshData(region.Level, region.X, region.Z, cells, source)));
    }

    private static (LodTransfer.Begin Header, byte[] Bytes)? Pack(LodTransfer.Key region, int nonce, LodMeshData? data)
    {
        if (data == null) return null;
        var bytes = LodNetCodec.Encode(data);
        return (LodTransfer.MakeBegin(nonce, region, bytes), bytes);
    }

    // Whether the request is still the client's newest for that region
    private bool IsWanted(ClientConnection client, (int Level, int Rx, int Rz) key, int nonce) =>
        !client.Removed && _state.Clients.ContainsKey(client.Id) && client.LodLedger.Queued.Contains(key)
        && client.LodLedger.Nonces.GetValueOrDefault(key) == nonce;

    // Makes the finished build the region in transfer. One a column changed under is built again; one with a column not
    // scanned yet is refused for now, and asked again once that column's record lands (OnColumnRecordChanged clears the
    // refusal) or the resend delay passes
    private void TakeFinishedBuild()
    {
        if (_build is not { Result.IsCompleted: true } build) return;
        _build = null;
        var (level, rx, rz) = (build.Region.Level, build.Region.X, build.Region.Z);
        var key = (level, rx, rz);
        if (!IsWanted(build.Client, key, build.Nonce)) return;
        if (build.Stale)
        {
            Enqueue(build.Client, level, rx, rz, build.Nonce);
            return;
        }

        if (build.Result.Exception?.InnerException is { } failure)
            Log.Warn($"net: rejected LOD region {key}: {failure.Message}");
        if (!build.Result.IsCompletedSuccessfully || build.Result.Result is not { } built)
        {
            Refuse(build.Client, key, build.Nonce, level, rx, rz);
            return;
        }

        var begin = built.Header with { Generation = _invalidations.Generation };
        if (!build.Client.LodLedger.Begin(key, build.Nonce, begin.Generation, _state.Elapsed))
            throw new InvalidOperationException("LOD credit changed during a build.");
        _active = new Outbound(build.Client, begin, built.Bytes);
    }

    private static void SendComplete(ClientConnection client, LodTransfer.Begin header, byte status)
    {
        using var complete = new PacketWriter(NetMessage.LodRegionComplete);
        complete.Write(header.Nonce).Write(header.Region.Level)
            .Write(header.Region.X).Write(header.Region.Z)
            .Write(header.Generation).Write(status);
        client.Send(complete.ToArray());
    }

    /// <summary>Drops every region request and waits out the builds under way: they read the world's seed, which the world
    /// gives up next.</summary>
    internal void Stop()
    {
        Task.WaitAny(_columnBuild);
        if (_build is { } build) Task.WaitAny(build.Result);
        _build = null;
        _active = null;
        _lodQueue.Clear();
        _queuedNodes.Clear();
        _invalidations.Clear();
    }

    private static void SendChunk(ClientConnection client, int cx, int cy, int cz, ChunkSnapshot snapshot)
    {
        // An untouched pebble pile goes out as the explicit pile it is (the client cannot compute it). Resolved here, as
        // it reads the world's seed; the packing reads only the snapshot
        var resolved = WireCellState.ResolveChunk(snapshot, cx, cy, cz);
        client.Chunks.Add(cx, cy, cz);
        client.Send(() =>
        {
            using var writer = new PacketWriter(NetMessage.ChunkData);
            writer.Write(cx);
            writer.Write(cy);
            writer.Write(cz);
            writer.WriteBytes(ChunkNetCodec.Encode(resolved));
            return writer.ToArray();
        });
    }
}
