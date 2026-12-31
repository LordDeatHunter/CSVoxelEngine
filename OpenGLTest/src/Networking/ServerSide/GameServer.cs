using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using VoxelEngine.Saves;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The multiplayer server: a TCP listener, one reader thread per connection, and a main-thread
/// <see cref="Pump"/> that owns every piece of <see cref="World"/> state. Reader threads never
/// touch the world - they only frame inbound bytes onto a concurrent queue, so the game simulation
/// stays single-threaded exactly like the client. Outbound sends are lock-guarded per connection.
/// <para>
/// The server is authoritative: clients send their input state and intents, the server applies them
/// to its headless <see cref="World"/> and broadcasts the result (player list, chat, block
/// changes, station state, the day clock).
/// </para>
/// <para>
/// A client never writes a cell. Every world action it takes is a <see cref="WorldIntent"/> (mining
/// start and completion, placement, a claimed right-click, a throw, a landed attack) carrying a
/// per-player sequence id and the eye and aim it was made from. The server checks the eye against
/// the player's authoritative position, that the aim reaches and sees the named cell
/// (<see cref="Interaction.Players.PlayerActions.RaycastFor"/>), the player's edit rate and, for a break, its own count of the
/// hits since the start (<see cref="BreakProgress"/>), then replays the action for that player
/// through the singleplayer rules (<see cref="ServerPlayer.Context"/>). Every intent is answered, in
/// order: the authoritative cells around its target (<see cref="NetMessage.BlockCorrection"/>, for
/// one that can edit cells), the player's inventory when the intent can change it or was refused,
/// and an <see cref="NetMessage.IntentResult"/>; consequences beyond those cells (a felled crown, a
/// blast) reach everyone through the cell journal.
/// </para>
/// <para>
/// Every connected player is a <see cref="ServerPlayer"/> with an inventory of its own. A client
/// sends inventory intents (<see cref="InventoryIntent"/>), the server replays each against that
/// player's inventory (<see cref="InventoryIntentRules"/>) and always answers with a full
/// <see cref="NetMessage.InventoryState"/> snapshot to that player only, so a refused intent
/// rubberbands the client's optimistic copy; a pickup sends one too. Players are saved per name
/// in the world folder (<see cref="ServerPlayerSaves"/>) on leaving, on stop and on the autosave
/// interval, and restored when they join again.
/// </para>
/// <para>
/// A player's status is server-owned too: its health (<see cref="ServerPlayer.Status"/>), billed by
/// falls, lava and mob hits, its death and its respawn. Each <see cref="Pump"/> ticks every
/// player's status and sends a <see cref="NetMessage.PlayerStatus"/> (modes, health, dead, the
/// queued knockback) to whoever's changed, and one at join, so the client only mirrors it. A dead
/// player stays where it died and every intent of its is refused until it sends a
/// <see cref="NetIntentKind.Respawn"/>, which is judged ahead of every other rule (its eye may
/// have drifted with a corpse that kept falling on the client): the player is brought back at its
/// respawn eye, and a <see cref="NetMessage.PlayerCorrection"/> snaps the client there.
/// </para>
/// <para>
/// A player's position is the server's to accept: each <see cref="NetMessage.PlayerState"/> is
/// judged by <see cref="MovementRules"/>. A too-fast move is clamped toward the report at the speed
/// cap; a move into a solid cell, a climb too steep or a hover without the flight flag is rejected,
/// and the client is sent a numbered <see cref="NetMessage.PlayerCorrection"/> back to where the
/// player stood. Until a state acks that number its position is ignored, so the states the client
/// sent before it snapped can never trip a second correction.
/// </para>
/// <para>
/// Creative (and with it flight, which the movement rules treat as noclip) is a per-player
/// permission: a client's creative bit is only a request, granted only to the <see cref="Operators"/>
/// (<see cref="IsOperator"/>), at join and on every state. A refused request is answered once
/// with a <see cref="NetMessage.PlayerStatus"/> carrying the modes the player really has.
/// </para>
/// <para>
/// The world streams chunks around every connected player (<see cref="Chunks.Streaming.WorldStreaming.Focus"/>, fed from
/// <see cref="World.ServerPlayers"/>), so players far apart each get their own terrain and a chunk
/// unloads only once it is outside every player's radius. The server's own camera stays at the
/// world spawn: it is the streaming focus only while nobody is online, and where joiners appear.
/// </para>
/// </summary>
public sealed class GameServer : IDisposable
{
    private readonly ServerState _state;
    private readonly ServerTransport _transport;
    private readonly ServerBroadcasts _broadcasts;
    private readonly StreamRequests _streaming;
    private readonly ServerChat _chat;
    private readonly PlayerSessions _sessions;
    private readonly IntentReplay _intents;
    private readonly ChestSessions _chests;
    private readonly MachineSessions _machines;
    private readonly Railway.Net.RailSessions _rails;
    private readonly Electricity.Net.WireSessions _wires;
    private readonly LanternSessions _lanterns;
    private readonly FishingSessions _fishing;
    private readonly WaystoneSessions _waystones;
    private readonly SignSessions _signs;
    private readonly StatueSessions _statues;
    private readonly GardenPuzzleSessions _gardenPuzzles;
    private readonly DungeonSessions _dungeons;
    private readonly ChestFilterSessions _chestFilters;
    private readonly GroupSessions _groups;
    private double _playerSaveTimer;
    private double _sweepTimer;
    private double _listTimer;
    private double _timeTimer;
    private double _entityTimer;

    public GameServer(World world, string worldName, int seed, int port)
    {
        _state = new ServerState(world);
        Port = port;
        _transport = new ServerTransport(port);
        _broadcasts = new ServerBroadcasts(_state);
        _streaming = new StreamRequests(_state);
        _state.World.Streaming.Lod.ColumnRecordChanged += _streaming.OnColumnRecordChanged;
        _chat = new ServerChat(_state, _broadcasts);
        _sessions = new PlayerSessions(_state, _chat, worldName, seed);
        _sessions.ClientRemoved = _streaming.RemoveClient;
        _sessions.EntityIdOf = _broadcasts.KnownIdOf;
        _waystones = new WaystoneSessions(_state);
        _intents = new IntentReplay(_state, _waystones);
        _chests = new ChestSessions(_state);
        _machines = new MachineSessions(_state);
        _rails = new Railway.Net.RailSessions(_state);
        _wires = new Electricity.Net.WireSessions(_state);
        _lanterns = new LanternSessions(_state);
        _fishing = new FishingSessions(_state);
        _signs = new SignSessions(_state);
        _statues = new StatueSessions(_state);
        _gardenPuzzles = new GardenPuzzleSessions(_state);
        _dungeons = new DungeonSessions(_state);
        _chestFilters = new ChestFilterSessions(_state);
        _groups = new GroupSessions(_state);
        // It listens to the world's gardens for as long as both live
        _ = new GardenSessions(_state);
        _ = new SceneSessions(_state);
        _sessions.PlayerLeft = player => _groups.OnLeft(player.Name);
        _state.World.RightClick.Taming.InGroupOf = (owner, player) => _groups.Groups.AreTogether(owner, player.Name);
        _state.World.ServerPlayers = _state.PlayerList;
        // A first cast is the caster's own news: its client alone hears of it
        _state.World.Circles.Discovered = (caster, reading) =>
        {
            foreach (var player in _state.PlayerList)
                if (ReferenceEquals(player.Context, caster)) player.Discoveries.Add(reading.Key);
        };
    }

    public int Port { get; }

    /// <summary>
    /// The operators, the only players who may be creative and run operator commands: the world
    /// folder's <see cref="OperatorList.FileName"/> plus every <c>--op</c> on the command line (or the
    /// hosting player, for a world hosted from the game). Empty by default, so nobody is.
    /// </summary>
    public OperatorList Operators { get => _state.Operators; set => _state.Operators = value; }

    /// <summary>What <c>/stop</c> does: the dedicated server's shutdown. Null (a world hosted from the game) refuses it.</summary>
    public Action? StopRequested { get => _chat.StopRequested; set => _chat.StopRequested = value; }

    /// <summary>Main thread: runs one line typed in the dedicated server's terminal (<see cref="ServerChat.RunConsoleLine"/>).</summary>
    public void RunConsoleLine(string line, Action<string> reply, Action<string> warn) => _chat.RunConsoleLine(line, reply, warn);

    /// <summary>
    /// Whether the player joining as <paramref name="name"/> is an operator, and so may be creative. A
    /// player's creative flag (requested through the flags of its <see cref="NetMessage.PlayerState"/>,
    /// restored from its save) is only ever set while this holds, flight only with creative, and creative
    /// grants and clears are refused without it.
    /// </summary>
    public bool IsOperator(string name) => _state.IsOperator(name);

    /// <summary>
    /// The player hosting this world from the game (<see cref="Hosting.HostedServer"/>): always an operator, never
    /// written to <see cref="OperatorList.FileName"/> and never deopped. Null on a dedicated server.
    /// </summary>
    public string? HostPlayer { get => _state.HostPlayer; set => _state.HostPlayer = value; }

    /// <summary>The connected player with this id (tests and diagnostics; main thread only).</summary>
    public bool TryGetPlayer(int id, out ServerPlayer player) => _state.Players.TryGetValue(id, out player!);

    /// <summary>The port actually bound (resolves an ephemeral port 0), for tests and logs.</summary>
    public int BoundPort => ((IPEndPoint)_transport.Listener.LocalEndpoint).Port;

    public int ClientCount => _state.Clients.Count;

    public void Start()
    {
        _transport.Listener.Start();
        _transport.Running = true;
        // Every raw cell write on the server (an edit or a simulation step) is journaled and sent
        // to clients, so explosions, fluid flow, decay and felling all reach them.
        _state.World.GetChunkManager().CellWrites.Written = _broadcasts.OnCellWritten;
        _transport.StartAcceptThread();
    }

    // Whether the world stands still because nobody is online
    private bool _worldPaused;

    /// <summary>
    /// Main thread, before <see cref="Pump"/>: one frame of the world. With nobody online the world stands still: no
    /// clock, mob, crop, furnace or fluid moves until somebody joins. It is saved as it stops, since its autosave stops
    /// with it. A world still loading, or whose spawn has not settled, runs on, so the first player finds it ready.
    /// </summary>
    public void UpdateWorld(double deltaTime)
    {
        var world = _state.World;
        if (ClientCount > 0 || !world.IsPlaying || !world.LocalPlayer.SpawnSettled)
        {
            _worldPaused = false;
            world.Update(deltaTime, null);
            return;
        }
        if (_worldPaused) return;
        _worldPaused = true;
        world.Persistence.FlushAll();
        Log.WriteLine("Nobody is online: the world is saved and paused until somebody joins");
    }

    /// <summary>Main thread: applies every queued client message and runs the periodic broadcasts.</summary>
    public void Pump(double deltaTime)
    {
        _state.Elapsed += deltaTime;

        // Before the inbound frames: a connection is always queued here before its reader starts,
        // so its hello can never be handled before it is known. One that already said hello (its
        // hello landed between an earlier drain and this one) or was already removed is skipped.
        while (_transport.Accepted.TryDequeue(out var accepted))
        {
            if (!accepted.Hello && !accepted.Removed)
                _state.Pending.Add(accepted);
        }

        while (_transport.InboundQueue.TryDequeue(out var item))
        {
            if (item.Payload == null)
            {
                _sessions.RemoveClient(item.Client);
                continue;
            }

            if (item.Client.Removed)
                continue;

            // A short or malformed frame from one client must never take the server down: drop
            // that client and keep serving everyone else.
            try
            {
                Handle(item.Client, item.Payload);
            }
            catch (Exception e) when (e is System.IO.EndOfStreamException or System.IO.IOException
                                          or System.IO.InvalidDataException or FormatException
                                          or ArgumentException or ObjectDisposedException)
            {
                Log.Warn($"net: dropping {item.Client.Name} (#{item.Client.Id}) after a bad message: {e.Message}");
                item.Client.Close();
                _sessions.RemoveClient(item.Client);
            }
        }

        // The track and the wires through a column come with it
        _streaming.ServeTerrain((client, cx, cz) =>
        {
            _rails.SendColumn(client, cx, cz);
            _wires.SendColumn(client, cx, cz);
        });
        _streaming.ServeLodRequests();
        _broadcasts.DrainCellJournal();
        _broadcasts.BroadcastFells();
        _broadcasts.BroadcastFires();
        _broadcasts.BroadcastBlasts();
        _broadcasts.BroadcastSounds();
        _broadcasts.BroadcastSpellFx();
        _broadcasts.BroadcastSpellBodies();
        _broadcasts.BroadcastSwarms();
        _broadcasts.BroadcastPickups();
        // The groups share their members' quests and towers first, so what they caught up on goes out below
        _groups.Tick();
        _sessions.SendChangedInventories();
        _sessions.SendOwnPickups();
        _sessions.SendToasts();
        _sessions.SendChangedQuests();
        _sessions.SendChangedStudies();
        _chests.Tick();
        _machines.Tick(deltaTime);
        _rails.Pump();
        _wires.Pump();
        _fishing.Tick();
        _waystones.Tick(deltaTime);
        _signs.Tick();
        _statues.Tick();
        _gardenPuzzles.Tick();
        _dungeons.Tick(deltaTime);
        _chestFilters.Tick(deltaTime);
        _sessions.TickPlayers(deltaTime);

        _playerSaveTimer += deltaTime;
        if (_playerSaveTimer >= SaveConfig.AutosaveIntervalSeconds)
        {
            _playerSaveTimer = 0;
            _sessions.SaveAllPlayers();
            _groups.Save();
        }

        _sweepTimer += deltaTime;
        if (_sweepTimer >= 1.0)
        {
            _sweepTimer = 0;
            _sessions.SweepIdleConnections();
        }

        _listTimer += deltaTime;
        _timeTimer += deltaTime;
        _entityTimer += deltaTime;
        if (_listTimer >= NetworkConfig.NetPlayerListSeconds)
        {
            _listTimer = 0;
            _sessions.BroadcastPlayerList();
            _lanterns.Tick();
        }
        if (_timeTimer >= NetworkConfig.NetTimeSyncSeconds)
        {
            _timeTimer = 0;
            _broadcasts.BroadcastTime();
        }
        if (_entityTimer >= NetworkConfig.NetEntitySyncSeconds)
        {
            _entityTimer = 0;
            _broadcasts.BroadcastEntities();
            _broadcasts.BroadcastStations();
            _rails.BroadcastCarts();
        }
    }

    private void Handle(ClientConnection client, byte[] payload)
    {
        using var reader = new PacketReader(payload);
        var message = reader.Message;

        if (!client.Hello)
        {
            if (message != NetMessage.ClientHello)
            {
                client.Close();
                _sessions.RemoveClient(client);
                return;
            }

            var version = reader.ReadInt();
            if (version != NetFraming.ProtocolVersion)
            {
                Log.Warn($"net: client on protocol {version}, server on {NetFraming.ProtocolVersion}");
                client.Close();
                _sessions.RemoveClient(client);
                return;
            }

            _sessions.Join(client, reader);
            if (_state.Players.TryGetValue(client.Id, out var joined))
                _groups.OnJoined(client, joined);
            return;
        }

        switch (message)
        {
            case NetMessage.KeepAlive:
                break;

            case NetMessage.ChatSend:
                _chat.OnChatSend(client, reader);
                break;

            case NetMessage.WaypointShare:
                _chat.OnWaypointShare(client, reader);
                break;

            case NetMessage.PlayerState:
                _sessions.OnPlayerState(client, reader);
                break;

            case NetMessage.BlockEdit:
                _intents.OnBlockEdit(client, reader);
                break;

            case NetMessage.WorldIntent:
                _intents.OnWorldIntent(client, reader);
                break;

            case NetMessage.ChunkRequest:
                _streaming.OnChunkRequest(client, reader);
                break;

            case NetMessage.ColumnRequest:
                _streaming.OnColumnRequest(client, reader);
                break;

            case NetMessage.LodRegionRequest:
                _streaming.OnLodRegionRequest(client, reader);
                break;

            case NetMessage.LodRegionAck:
                _streaming.OnLodAck(client, reader);
                break;

            case NetMessage.InventoryRequest:
                _intents.OnInventoryRequest(client, reader);
                break;

            case NetMessage.LanternOpen:
                _lanterns.Open(client, reader);
                break;
            case NetMessage.LanternMove:
                _lanterns.Move(client, reader);
                break;
            case NetMessage.ChestOpen:
                _lanterns.Close(client);
                _chests.OnOpen(client, reader);
                break;

            case NetMessage.ChestMove:
                _chests.OnMove(client, reader);
                break;

            case NetMessage.ChestStackNearby:
                _chests.OnStackNearby(client);
                break;

            case NetMessage.ChestFilterTerm:
                _chestFilters.OnTerm(client, reader);
                break;

            case NetMessage.ChestClose:
                _chests.OnClose(client);
                _lanterns.Close(client);
                break;

            case NetMessage.MachineWatch:
                _machines.OnWatch(client, reader);
                break;

            case NetMessage.WaystoneRename:
                _waystones.OnRename(client, reader);
                break;

            case NetMessage.SignWrite:
                _signs.OnWrite(client, reader);
                break;

            case NetMessage.ArcanaRename:
                _sessions.OnSpellRename(client, reader);
                break;

            case NetMessage.GroupAction:
                _groups.OnAction(client, reader);
                break;

            default:
                Log.Warn($"net: ignoring {message} from {client.Name} (#{client.Id})");
                break;
        }
    }

    public void Stop()
    {
        if (!_transport.Running)
            return;
        _transport.Running = false;
        _state.World.GetChunkManager().CellWrites.Written = null;
        // Before the world's SaveAndDispose shuts its store down: everyone still online is saved, and the groups
        _sessions.SaveAllPlayers();
        _groups.Save();

        try { _transport.Listener.Stop(); } catch (SocketException) { }

        List<ClientConnection> clients;
        lock (_state.Clients)
            clients = [.. _state.Clients.Values];
        foreach (var client in clients)
            client.Close();
        foreach (var client in clients)
            client.WaitForLastFrames(NetworkConfig.NetLastFramesMs);

        _transport.JoinAcceptThread();

        // Connections that never said hello, including any the accept thread queued after the
        // last Pump, are closed too, or their reader threads would outlive the server.
        while (_transport.Accepted.TryDequeue(out var accepted))
            accepted.Close();
        foreach (var client in _state.Pending)
            client.Close();
        _state.Pending.Clear();
        _streaming.Stop();
        _state.World.Streaming.Lod.ColumnRecordChanged -= _streaming.OnColumnRecordChanged;
        _state.Clients.Clear();
        _state.Players.Clear();
        _state.PlayerList.Clear();
    }

    public void Dispose() => Stop();
}
