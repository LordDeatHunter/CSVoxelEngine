using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using VoxelEngine.App;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Juice;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Platform;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Ledge;
using VoxelEngine.Rendering;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation.Signs;
using VoxelEngine.Simulation;
using VoxelEngine.UI;
using VoxelEngine.UI.Groups;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Waystone;
using VoxelEngine.Weather;

namespace VoxelEngine.Networking.Client;

/// <summary>The multiplayer client's side of a session: the connection and its handshake, the chunk and far-LOD streamers, the prediction, the send cadences (state, keep-alive, respawn retry), the server-message dispatch and the teardown back to the server list. Owned by Program; main thread only (the connect itself runs on its own thread and touches only the NetworkClient).</summary>
internal sealed class ClientSession
{
    private readonly WindowManager windowManager;
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly SfxManager? sfx;
    private readonly LoadingScreenView loadingView;
    private readonly ChatView chatView;
    private readonly DevDiagnostics diagnostics;

    private World? ActiveWorld
    {
        get => Program.ActiveWorld;
        set => Program.ActiveWorld = value;
    }

    private WorldInfo? CurrentWorld => Program.CurrentWorld;


    // The live multiplayer connection, null in singleplayer and on the menu
    private NetworkClient? netClient;
    private ClientChunkStreamer? clientStreamer;
    private ClientLodStreamer? clientLodStreamer;
    // Holds the loading screen until the joined world's terrain is there; null in singleplayer
    private ClientJoinGate? joinGate;
    private int netPlayerId = -1;
    private readonly List<RemotePlayerSnapshot> remoteScratch = new();
    private readonly List<NetEntity> netEntitiesScratch = new();
    private readonly List<BlockDamageCodec.Cell> damageScratch = new();
    private readonly List<Simulation.Fire.FireChange> fireScratch = new();
    private readonly List<NetCellChange> netCellsScratch = new();
    // The server values a message lets through to the world (the rest wait behind a prediction)
    private readonly List<NetCellChange> netApplyScratch = new();
    private readonly List<WaystoneNetRow> waystoneRowsScratch = new();
    private readonly List<SoundEvent> soundsScratch = new();
    private readonly List<SpellFx> spellFxScratch = new();
    private readonly List<Magic.Arcana.Casting.SpellBodyView> spellBodiesScratch = new();
    private readonly List<Simulation.Swarms.SwarmView> swarmsScratch = new();
    private readonly List<PickupFx> pickupFxScratch = new();
    private readonly List<Blast> blastScratch = new();
    private readonly List<PickupNote> pickupNoteScratch = new();
    // What this client predicted and the server has not answered yet; one per connection
    private ClientPrediction prediction = new();
    private double netStateTimer;
    private double netKeepAliveTimer;
    // The sequence id of the newest PlayerCorrection applied, echoed in every PlayerState so the
    // server knows the states it reads were sent from the corrected position
    private int netCorrectionAck;
    // Whether the server's status says this player is dead, and the time since the last Respawn
    // intent sent while it does
    private bool netDead;
    private float netRespawnTimer;

    /// <summary>The death line the server's status carries while this player is dead, for the death screen.</summary>
    internal string? DeathLine { get; private set; }
    // The local camera's dodge count the server has been told up to (PlayerDodge.Count)
    private int netDodgesSent;
    // The ledge hold as the last PlayerState told it (Camera.Ledge): a change is told at once
    private bool netLedgeSent;
    // The hook's state as the last PlayerState told it (Camera.Grapple)
    private GrappleState netGrappleSent;
    // Whether the last PlayerState told of an open glider (Camera.Glide)
    private bool netGlideSent;
    // The local camera's air jump count the server has been told up to (PlayerPhysics.AirJumpCount)
    private int netAirJumpsSent;
    // The client's death screen: it asks the server to respawn only once the player chooses to
    private readonly RespawnPrompt respawnPrompt = new();

    // The BlockChanges filter, made once in the constructor: it reads the live prediction field, and a lambda written at the call would capture this session and allocate a delegate per message
    private readonly Func<NetCellChange, bool> offerServerWrite;

    internal ClientSession(WindowManager windowManager, InputManager inputManager, RenderManager renderManager, SfxManager? sfx, LoadingScreenView loadingView, ChatView chatView, DevDiagnostics diagnostics)
    {
        this.windowManager = windowManager;
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.sfx = sfx;
        this.loadingView = loadingView;
        this.chatView = chatView;
        this.diagnostics = diagnostics;
        offerServerWrite = change => prediction.Offer(change, null);
    }

    /// <summary>The connection, null in singleplayer, on the menu and after a disconnect.</summary>
    internal NetworkClient? Client => netClient;

    /// <summary>Whether the server reports this player may run its operator commands (only what the chat's
    /// autocomplete and help offer; the server decides every line). False while not connected.</summary>
    internal bool IsOperator { get; private set; }

    /// <summary>The waystone rows, the activation answer and the trip the server is handling for this player (empty
    /// while not connected).</summary>
    internal WaystoneMirror Waystones { get; } = new();

    /// <summary>The death screen's state for the running session: this connection's while connected, else the world's own (singleplayer).</summary>
    internal RespawnPrompt RespawnPromptOf(World world) =>
        netClient != null ? respawnPrompt : world.LocalPlayer.RespawnPrompt;

    /// <summary>
    /// The player chose RESPAWN on the death screen. Connected, it sends the intent (and the retry
    /// clock keeps asking while the server still reports the player dead); in singleplayer the
    /// world's next health tick carries the respawn out.
    /// </summary>
    internal void RequestRespawn(World world)
    {
        if (netClient == null)
        {
            world.LocalPlayer.RespawnPrompt.Request();
            return;
        }
        if (respawnPrompt.Request())
            SendRespawn(world.Camera);
    }


    /// <summary>How much of the joined world's nearby terrain has arrived, 0..1 (the loading bar); 1 in singleplayer.</summary>
    internal float JoinProgress => joinGate?.Progress ?? 1f;

    /// <summary>Whether <paramref name="world"/> may be shown and played: always in singleplayer, and for a joined
    /// client once its nearby terrain has arrived and meshed (<see cref="ClientJoinGate"/>).</summary>
    internal bool UpdateJoinGate(World world, double deltaTime) => joinGate?.Update(world, deltaTime) ?? true;

    /// <summary>Starts the connect + handshake on a background thread; the loading screen polls it.</summary>
    internal void BeginConnect(ConnectTarget target)
    {
        netClient?.Dispose();
        prediction = new ClientPrediction();
        netClient = new NetworkClient(target.Address, GameSettings.PlayerName,
            NetworkConfig.NetConnectTimeoutSeconds, GameSettings.Look);
        var client = netClient;
        new Thread(() => client.Connect()) { IsBackground = true, Name = "net-connect" }.Start();
    }

    /// <summary>
    /// The connecting screen's frame: waits for the handshake, then builds the client world at the
    /// server's spawn and lets the normal loading path take over. A failure returns to the server list
    /// with the reason.
    /// </summary>
    internal void UpdateConnecting(float deltaTime)
    {
        var client = netClient;
        if (client == null)
            return;

        // Read once: the connect and reader threads publish it concurrently. A server that closes
        // right after its hello reaches Disconnected before this screen ever saw Handshaken, which
        // is a failed connect too, not a reason to wait forever.
        var status = client.Status;
        if (status is NetworkStatus.Failed or NetworkStatus.Disconnected)
        {
            var reason = client.Error ?? (status == NetworkStatus.Disconnected
                ? "The server closed the connection"
                : "Could not connect");
            DisconnectNetwork();
            Program.AbortConnect(reason);
            return;
        }

        if (status != NetworkStatus.Handshaken)
        {
            loadingView.Update(0f, false, deltaTime);
            return;
        }

        var server = client.Server!.Value;

        // The client derives nothing from the seed (terrain, water levels and tint all stream from
        // the server), so it needs neither WorldSeed.Apply nor the seed lock.
        try
        {
            // A multiplayer client renders, so it is a real world with the renderer's pools and the
            // window - but client mode: no worldgen (chunks stream from the server), no far LOD and
            // no local simulation, so a custom or premade server world is exactly what is shown. It
            // starts where the server says and sinks onto the streamed terrain there.
            ActiveWorld = new World(renderManager.gl, renderManager.OpaqueChunkGeometry,
                renderManager.TranslucentChunkGeometry, renderManager.LodGeometry,
                windowManager.Window, inputManager.InputContext, sfx, null,
                serverMode: false, clientMode: true, spawn: server.Spawn)
            {
                Player =
                {
                    Rig = renderManager.Players.PlayerRig
                },
                // Every action is predicted locally and sent as an intent; the cells it changed are
                // tagged with that intent, so the server's answer to it is told from older messages
                Intents = { BlockEdited = StagePredictedCell, IntentRaised = SendWorldIntent },
            };
            // A fresh connection starts in no group until the server says otherwise
            Group.Reset();
            Group.Connected = true;
            ActiveWorld.RightClick.Taming.InGroupOf = (owner, _) => Group.Current?.Includes(owner) == true;
            // Its explored map and waypoints are kept on this machine, per server address and world (ClientMapCache)
            ActiveWorld.Persistence.OpenClientCache(ClientMapCache.PathFor(client.Address, server.WorldName, server.Seed));
            renderManager.LightSource = ActiveWorld.GetChunkManager();
            var fb = windowManager.Window.FramebufferSize;
            if (fb.Y > 0)
                ActiveWorld.Camera.SetAspectRatio(fb.X / (float)fb.Y);

            clientStreamer = new ClientChunkStreamer(ActiveWorld.GetChunkManager(), SendChunkRequest, SendColumnRequest, client.Wire);
            clientLodStreamer = new ClientLodStreamer(ActiveWorld.Streaming.Lod, SendLodRequest,
                SendLodAck, client.Wire);
        }
        catch (Exception e)
        {
            Log.Warn($"Multiplayer: could not build the world: {e.Message}");
            DisconnectNetwork();
            Program.AbortConnect("Could not start the world - see the console");
            return;
        }

        // A client follows the server's day clock from the hello.
        ActiveWorld.Clock.SetLightingTime(server.Time);
        netPlayerId = server.PlayerId;
        Program.ResetWorldViews();
        joinGate = new ClientJoinGate(ActiveWorld);
        loadingView.Retitle(server.WorldName, "Loading world...");
        Log.WriteLine($"Multiplayer: connected to {client.Address} as '{chatView.LocalName}' (#{server.PlayerId}) on '{server.WorldName}'");
    }

    /// <summary>Sends periodics and drains every server message onto the world and the chat.
    /// False when a bad message dropped the connection and returned to the menu (the world is
    /// gone then, so the caller must stop the frame).</summary>
    internal bool UpdateNetwork(NetworkClient client, float deltaTime)
    {
        var w = ActiveWorld!;
        clientStreamer?.Update(w.Camera.Position, deltaTime);
        clientLodStreamer?.Update(w.Camera.Position, deltaTime);
        // A dodge the body just started is told at once, so the server's own clock (which is what lets blows miss)
        // starts with as little lag as the link allows
        var dodge = w.Camera.Dodge;
        if (dodge.Count != netDodgesSent)
        {
            netDodgesSent = dodge.Count;
            SendWorldIntent(WorldIntent.Dodging(w.Camera.Position, w.Camera.LastAimDirection, dodge.Direction));
        }
        // An air jump is told at once too, so the others see the poof where it happened
        if (w.Camera.AirJumpCount != netAirJumpsSent)
        {
            netAirJumpsSent = w.Camera.AirJumpCount;
            SendWorldIntent(WorldIntent.AirJump(w.Camera.Position, w.Camera.LastAimDirection));
        }
        netStateTimer += deltaTime;
        // A ledge caught or let go is told at once, before any click the hands make after it, so the server refuses
        // only the clicks made while the hands were on the ledge (IntentReplay)
        if (w.Camera.Ledge.IsActive != netLedgeSent)
            netStateTimer = NetworkConfig.NetPlayerStateSeconds;
        // So is a hook thrown, biting or let go, so the others see it start where it did
        if (w.Camera.Grapple.State != netGrappleSent)
            netStateTimer = NetworkConfig.NetPlayerStateSeconds;
        // And a glider opened or folded, which takes the hands and holds the fall
        if (w.Camera.Glide.IsOpen != netGlideSent)
            netStateTimer = NetworkConfig.NetPlayerStateSeconds;
        if (netStateTimer >= NetworkConfig.NetPlayerStateSeconds)
        {
            netStateTimer = 0;
            var camera = w.Camera;
            using var writer = new PacketWriter(NetMessage.PlayerState, netClient?.Wire);
            writer.Write(camera.Position);
            writer.Write(camera.Yaw);
            writer.Write(camera.Pitch);
            // The modes ride along as a request: the server decides whether this player may be
            // creative (and with it, whether its catalog grants are accepted)
            // The water pose follows the body's depth like the local model: a wader walks, a floater
            // takes the surface float, and both it and a submerged swimmer swim
            var waterPhase = camera.IsFlying ? WaterPhase.Dry : camera.WaterPhase;
            var supported = camera.IsGrounded || camera.IsFlying || waterPhase >= WaterPhase.Float;
            writer.Write((byte)((camera.IsCreative ? NetPlayerFlags.Creative : NetPlayerFlags.None)
                | (camera.IsFlying ? NetPlayerFlags.Flying : NetPlayerFlags.None)
                | (camera.IsSneaking ? NetPlayerFlags.Sneaking : NetPlayerFlags.None)
                | (waterPhase >= WaterPhase.Float ? NetPlayerFlags.Swimming : NetPlayerFlags.None)
                | (waterPhase == WaterPhase.Float ? NetPlayerFlags.Floating : NetPlayerFlags.None)
                | (camera.IsSprinting ? NetPlayerFlags.Sprinting : NetPlayerFlags.None)
                | (!supported ? NetPlayerFlags.Airborne : NetPlayerFlags.None)
                | (camera.Guard?.RaisedAndAffordable(camera.Stamina, camera.IsCreative || camera.IsFlying) == true
                    ? NetPlayerFlags.Guarding : NetPlayerFlags.None)));
            writer.Write(netCorrectionAck);
            // The ledge hold and how far up it the body is, which the server judges the move by and the others pose it by
            netLedgeSent = camera.Ledge.IsActive;
            writer.Write(LedgeClimb.ToWire(camera.Ledge.IsActive, camera.Ledge.Progress, camera.Ledge.Grip.WallYaw));
            // The stamina of the mount this client steers, which its ride simulates (NaN: it steers none)
            var steered = camera.Ride is { Steers: true } ride ? ride.Mount.Stamina : null;
            writer.Write(steered?.Fraction ?? float.NaN);
            writer.Write((byte)(steered?.IsExhausted == true ? 1 : 0));
            // The hook, which the server checks (GrappleRules.HoldAllowed) and the others draw
            netGrappleSent = camera.Grapple.State;
            GrappleNetCodec.Write(writer, GrappleLook.Of(camera.Grapple));
            // The glider, which the server checks (GlideClaim) and the others draw
            netGlideSent = camera.Glide.IsOpen;
            writer.Write((byte)(netGlideSent ? 1 : 0));
            client.Send(writer.ToArray());
        }

        // A dead player comes back only through a Respawn intent, sent when the player chooses
        // RESPAWN on the death screen and asked again while the server still reports them dead
        respawnPrompt.Update((float)deltaTime, netDead);
        if (netDead && respawnPrompt.Requested)
        {
            netRespawnTimer += (float)deltaTime;
            if (netRespawnTimer >= NetworkConfig.NetRespawnRetrySeconds)
                SendRespawn(w.Camera);
        }

        netKeepAliveTimer += deltaTime;
        if (netKeepAliveTimer >= NetworkConfig.NetKeepAliveSeconds)
        {
            netKeepAliveTimer = 0;
            using var writer = new PacketWriter(NetMessage.KeepAlive, netClient?.Wire);
            client.Send(writer.ToArray());
        }

        while (client.Inbound.TryDequeue(out var payload))
        {
            // A truncated or malformed message from the server must not crash the game: leave
            // the server and say why instead.
            try
            {
                HandleNetworkMessage(w, payload);
            }
            catch (Exception e) when (e is EndOfStreamException or IOException
                                          or InvalidDataException or FormatException
                                          or ArgumentException)
            {
                Log.Warn($"Multiplayer: bad message from the server: {e.Message}");
                DisconnectToMenu("The server sent bad data");
                return false;
            }
        }

        return true;
    }

    private void HandleNetworkMessage(World w, byte[] payload)
    {
        using var reader = new PacketReader(payload, netClient?.Wire);
        switch (reader.Message)
        {
            case NetMessage.ChatMessage:
            {
                var message = ChatMessageCodec.Read(reader);
                chatView.AddMessage(message.Kind, message.Sender, message.Text, message.Link, message.Waypoint);
                break;
            }
            case NetMessage.FishingState:
                w.ClientMirror.FishingBar = FishingBarState.ReadNet(reader);
                break;
            case NetMessage.TimeSync:
                w.Clock.SetLightingTime(reader.ReadDouble());
                w.Weather.Mirror(new WeatherState(reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat(),
                    reader.ReadFloat()));
                break;
            case NetMessage.PlayerList:
            {
                var count = reader.ReadInt();
                remoteScratch.Clear();
                Span<ushort> worn = stackalloc ushort[VoxelEngine.Player.ArmorLook.IdCount];
                for (var i = 0; i < count; i++)
                {
                    var id = reader.ReadInt();
                    var name = reader.ReadString();
                    var eye = reader.ReadVector3();
                    var yaw = reader.ReadFloat();
                    var pitch = reader.ReadFloat();
                    var flags = (NetPlayerFlags)reader.ReadByte();
                    var action = (NetPlayerAction)reader.ReadByte();
                    var actionSeq = reader.ReadByte();
                    for (var slot = 0; slot < worn.Length; slot++) worn[slot] = BlockTables.RequireAssigned(reader.ReadId());
                    var heldId = BlockTables.RequireAssigned(reader.ReadId());
                    var heldLit = reader.ReadBool();
                    var offhandId = BlockTables.RequireAssigned(reader.ReadId());
                    var offhandLit = reader.ReadBool();
                    var dead = reader.ReadBool();
                    var effects = reader.ReadEffectMask();
                    var heldBait = BlockTables.RequireAssigned(reader.ReadId());
                    var heldMolten = reader.ReadMaterial();
                    var heldFill = reader.ReadByte() / (float)byte.MaxValue;
                    var offhandMolten = reader.ReadMaterial();
                    var offhandFill = reader.ReadByte() / (float)byte.MaxValue;
                    (int X, int Y, int Z)? pourCell = reader.ReadBool() ? StationNetCodec.ReadCell(reader) : null;
                    var ledge = reader.ReadByte();
                    var staff = VoxelEngine.Magic.Channels.StaffLookCodec.Read(reader);
                    var grapple = GrappleNetCodec.Read(reader);
                    var hookId = BlockTables.RequireAssigned(reader.ReadId());
                    var gliderId = BlockTables.RequireAssigned(reader.ReadId());
                    (int X, int Y, int Z, int Face)? tapHole = null;
                    if (reader.ReadBool())
                    {
                        var (tx, ty, tz) = StationNetCodec.ReadCell(reader);
                        var face = reader.ReadByte();
                        if (face > 3) throw new System.IO.InvalidDataException($"tap hole on side {face}");
                        tapHole = (tx, ty, tz, face);
                    }
                    var milkedId = reader.ReadInt();
                    remoteScratch.Add(new RemotePlayerSnapshot(id, name, eye, yaw, pitch, flags, action, actionSeq,
                        VoxelEngine.Player.ArmorLook.FromWire(worn), heldId, heldLit, offhandId, offhandLit, dead, effects,
                        heldBait, heldMolten, heldFill, offhandMolten, offhandFill, pourCell, ledge, staff, grapple, tapHole, hookId, gliderId, milkedId));
                }
                w.ClientMirror.SyncRemotePlayers(remoteScratch, netPlayerId);
                break;
            }
            case NetMessage.PlayerLooks:
                w.ClientMirror.Looks.Read(reader);
                break;
            case NetMessage.BlockCorrection:
            {
                // The server's state of the cells around an intent's target, after judging it: it
                // overrides the prediction that intent made, but never a newer one
                var seq = reader.ReadInt();
                ReadCellChanges(reader);
                netApplyScratch.Clear();
                foreach (var change in netCellsScratch.Where(change => prediction.Offer(change, seq)))
                    netApplyScratch.Add(change);
                w.ClientMirror.ApplyNetworkBlockChanges(netApplyScratch);
                break;
            }
            case NetMessage.IntentResult:
            {
                // The intent is settled either way: what was held back behind its prediction (the
                // newest value the server sent for those cells) lands now
                var seq = reader.ReadInt();
                var accepted = reader.ReadBool();
                netApplyScratch.Clear();
                prediction.Resolve(seq, netApplyScratch);
                w.ClientMirror.ApplyNetworkBlockChanges(netApplyScratch);
                if (Waystones.NoteResult(seq, accepted) && !accepted)
                    w.Hud.Toast.Show(WaystoneText.TripRefused);
                if (!accepted)
                    w.Throws.DropRefusedThrow(seq);
                if (!accepted && diagnostics.DebugEnabled)
                    Log.WriteLine($"Multiplayer: the server refused intent #{seq}");
                break;
            }
            case NetMessage.StationState:
                w.ClientMirror.ApplyNetworkStations(reader);
                break;
            case NetMessage.PlayerStatus:
            {
                // The server owns this player's status: take the modes it granted, mirror its
                // health, let this client's physics apply a mob hit's shove, and ask to respawn
                // as soon as it reports the player dead
                var status = PlayerStatusCodec.Read(reader);
                w.Camera.SetModes(status.Modes.HasFlag(NetPlayerFlags.Creative),
                    status.Modes.HasFlag(NetPlayerFlags.Flying));
                IsOperator = status.Operator;
                var healthBefore = w.LocalPlayer.Health;
                // The climate first: a moved cold-hit count names the cold as this status's damage
                var coldHit = w.ClientMirror.ApplyNetworkClimate(status.Heat, status.Cold, status.ColdHits);
                w.ClientMirror.ApplyNetworkHealth(status.Health, coldHit);
                w.ClientMirror.ApplyNetworkAir(status.Air);
                w.ClientMirror.ApplyNetworkMana(status.Mana, status.MaxMana);
                w.ClientMirror.ApplyNetworkEffects(status.EffectMask);
                w.ClientMirror.ApplyNetworkCaveBiome(status.CaveBiome, status.CaveGlow);
                w.ClientMirror.ApplyNetworkSurfaceBiome(status.SurfaceBiome, status.InBambooForest);
                // Each block the server judged spends this client's guard and stamina and plays here
                for (var b = 0; b < status.GuardBlocks; b++)
                    w.Camera.Guard?.MirrorBlock(w.Camera.Stamina);
                var knockback = status.Knockback;
                // AddKnockback normalizes the direction itself and keeps a lift-only hit's pop
                if (knockback.LengthSquared() > 0f || status.Lift > 0f)
                    w.Camera.AddKnockback(knockback, knockback.Length(), status.Lift);
                // A shove that came with lost health was a blow: the damage arc points back at it
                if (status.Health < healthBefore)
                    w.Camera.AddDamageDirection(knockback);
                if (status.Dead && !netDead) w.LocalPlayer.MarkDeath();
                netDead = status.Dead;
                DeathLine = status.Dead ? status.DeathLine : null;
                break;
            }
            case NetMessage.PlayerCorrection:
            {
                // The server put this player back (an illegal move, or a respawn): snap there and
                // ack it, at once, so the server takes positions again from the next state
                var seq = reader.ReadInt();
                var eye = reader.ReadVector3();
                var yaw = reader.ReadFloat();
                if (!float.IsFinite(eye.X) || !float.IsFinite(eye.Y) || !float.IsFinite(eye.Z))
                    throw new System.IO.InvalidDataException("player correction eye is not finite");
                // A rider's correction moves its mount under it (Rides); anything else is a teleport
                if (float.IsFinite(yaw)) w.Camera.TestTeleport(eye, yaw, 0f);
                else w.Rides.ApplyCorrection(eye);
                netCorrectionAck = seq;
                netStateTimer = NetworkConfig.NetPlayerStateSeconds;
                // A waystone trip's landing: held there, facing away from the waystone, until this side's chunks are in
                if (Waystones.TryTakeLanding(out var destination))
                {
                    w.Sounds.Play(SfxLibrary.WaystoneTravelGroup);
                    w.Waystones.Travel.BeginLanding(eye, destination);
                }
                break;
            }
            case NetMessage.ChunkData:
            {
                var cx = reader.ReadInt();
                var cy = reader.ReadInt();
                var cz = reader.ReadInt();
                clientStreamer?.ApplyChunk(cx, cy, cz, reader.ReadBytes());
                break;
            }
            case NetMessage.ColumnTerrain:
            {
                var cx = reader.ReadInt();
                var cz = reader.ReadInt();
                clientStreamer?.ApplyColumn(cx, cz, reader.ReadBytes());
                break;
            }
            case NetMessage.LodRegionBegin:
                clientLodStreamer?.Begin(reader);
                break;
            case NetMessage.LodRegionPage:
                clientLodStreamer?.Page(reader);
                break;
            case NetMessage.LodRegionComplete:
                clientLodStreamer?.Complete(reader);
                break;
            case NetMessage.LodRegionInvalidate:
                clientLodStreamer?.Invalidate(reader);
                break;
            case NetMessage.EntityList:
            {
                var count = reader.ReadInt();
                netEntitiesScratch.Clear();
                for (var i = 0; i < count; i++)
                    netEntitiesScratch.Add(NetEntityCodec.Read(reader));
                w.ClientMirror.ApplyNetworkEntities(netEntitiesScratch, netPlayerId);
                break;
            }
            case NetMessage.BlockChanges:
            {
                // The server's own writes (anyone's edits, blasts, flow, decay); a cell this client
                // predicted waits until the server has answered that prediction
                ReadCellChanges(reader);
                netApplyScratch.Clear();
                foreach (var change in netCellsScratch.Where(offerServerWrite))
                    netApplyScratch.Add(change);
                w.ClientMirror.ApplyNetworkBlockChanges(netApplyScratch);
                break;
            }
            case NetMessage.LanternContents:
            {
                var answer = LanternNetCodec.ReadContents(reader);
                var panel = w.ChestPanel;
                if (panel.IsOpen && panel.LanternInstance == answer.Target.Instance && panel.Cell == answer.Target.Cell)
                    panel.SetLantern(answer.State);
                break;
            }
            case NetMessage.SoundEvents:
                // The world sounds the server's simulation made near this player, heard from where they happened
                SoundEventCodec.Read(reader, soundsScratch);
                foreach (var sound in soundsScratch)
                    w.Sounds.PlayAt(sound.Group, sound.Position, volume: sound.Volume);
                break;
            case NetMessage.SpellFx:
                // What the spells cast near this player showed on the server, drawn with this client's own sparks
                SpellFxCodec.Read(reader, spellFxScratch);
                foreach (var fx in spellFxScratch)
                    w.Feedback?.Play(fx);
                break;
            case NetMessage.Toast:
                w.Hud.Toast.Show(reader.ReadString());
                break;
            case NetMessage.GrappleRefused:
                // The server refused the hook this client reported: it winds back, and the body falls by its own physics
                w.Camera.Grapple.LetGo();
                break;
            case NetMessage.GlideRefused:
                // The server refused the open glider this client reported: it folds, and the body falls on
                w.Camera.Glide.Fold();
                break;
            case NetMessage.PickupFx:
                // The drops collected near this player, its own included, each sparkling and heard where it was
                PickupFxCodec.Read(reader, pickupFxScratch);
                foreach (var fx in pickupFxScratch)
                    w.Pickup.Play(fx);
                break;
            case NetMessage.Blasts:
                // What went off near this player: seen, heard and felt here; the hole and the harm come on their own
                BlastCodec.Read(reader, blastScratch);
                foreach (var blast in blastScratch)
                    w.ExplosiveEffects.Show(blast);
                break;
            case NetMessage.OwnPickups:
                // What this player itself collected or was given: the HUD's rows, flying icons and first finds
                PickupNoteCodec.Read(reader, pickupNoteScratch);
                foreach (var note in pickupNoteScratch)
                    w.Pickup.ShowOwn(note);
                break;
            case NetMessage.BlockDamage:
                BlockDamageCodec.Read(reader, damageScratch);
                w.ClientMirror.ApplyBlockDamage(damageScratch);
                break;
            case NetMessage.BlockFire:
                // What caught fire or stopped burning on the server: the mirror this client draws its flames from
                BlockFireCodec.Read(reader, fireScratch);
                foreach (var change in fireScratch)
                    w.Fires.ApplyNet(change);
                break;
            case NetMessage.GardenShow:
                // A Lost Garden's gate, vines or key, played here from its start as on the server's side
                w.Shows?.GardenEffects.Play(GardenNetCodec.ReadShow(reader));
                break;
            case NetMessage.Scene:
                // A scene for this player, spared by the server until it says it is over
                var shots = SceneNetCodec.Read(reader);
                w.Camera.InScene = shots.Length > 0;
                w.Camera.Scene.Show(shots);
                break;
            case NetMessage.TreeFelled:
                // A tree the server felled falls here too, as a cosmetic copy
                w.Edits.MirrorFell(TreeFellCodec.Read(reader));
                break;
            case NetMessage.ChestContents:
                ApplyChestContents(w, reader);
                break;
            case NetMessage.MachineReport:
                MachineReport = MachineReportCodec.Read(reader);
                break;
            case NetMessage.ChestFilterMatches:
                w.Openables.ChestFilter.SetMatches(ChestNetCodec.ReadMatches(reader));
                break;
            case NetMessage.SignTexts:
                w.Stations.Signs.Replace(SignNetCodec.ReadAll(reader));
                break;
            case NetMessage.GardenStatues:
                w.Landmarks.Statues.Replace(StatueNetCodec.Read(reader));
                break;
            case NetMessage.GardenPuzzles:
                w.Landmarks.Puzzles.Replace(GardenPuzzleNetCodec.Read(reader));
                break;
            case NetMessage.DungeonReadout:
                w.Shows?.DungeonHud.Mirror(DungeonReadoutCodec.Read(reader));
                break;
            case NetMessage.WaystoneRows:
                WaystoneNetCodec.ReadRows(reader, waystoneRowsScratch);
                Waystones.Replace(waystoneRowsScratch);
                break;
            case NetMessage.WaystoneOpened:
                // The server discovered the waystone this player right-clicked: the waystone screen opens on it
                Waystones.Offer(WaystoneNetCodec.ReadOpened(reader));
                break;
            case NetMessage.InventoryState:
            {
                // A snapshot answering an older intent than the newest one that changed the
                // inventory here would undo that change for a moment: the newer answer follows
                var seq = reader.ReadInt();
                var data = reader.ReadBytes();
                if (prediction.AcceptsInventory(seq))
                {
                    w.Inventory.Import(InventoryNetCodec.Decode(data));
                    w.Hud.Discoveries.SnapshotArrived(w.Inventory);
                }
                break;
            }
            case NetMessage.QuestState:
                w.LocalPlayer.ApplyQuestSnapshot(QuestStateCodec.Decode(reader.ReadBytes()));
                break;
            // The server's study replaces the mirror's, a predicted scan included
            case NetMessage.ArcanaStudy:
                w.Inventory.Arcana.Import(ArcanaStudyCodec.Decode(reader.ReadBytes()));
                break;
            // This player's first cast of a spell: the flourish, and the mirror knows it until the study follows
            case NetMessage.SpellDiscovered:
                if (SpellCircle.TryParse(reader.ReadString(), out var discovered)
                    && CircleCompiler.TryCompile(discovered, out var discoveredReading, out _))
                {
                    w.Inventory.Arcana.Discover(discoveredReading);
                    w.Circles.Flourish.Show(discoveredReading);
                }
                break;
            case NetMessage.SpellBodies:
                SpellBodiesCodec.Read(reader, spellBodiesScratch);
                w.Circles.Board.Mirror(spellBodiesScratch);
                break;
            case NetMessage.Swarms:
                SwarmsCodec.Read(reader, swarmsScratch);
                w.Swarms.Board.Mirror(swarmsScratch);
                break;
            case NetMessage.RailTrack:
                w.Railway.ApplyTrack(reader);
                break;
            case NetMessage.Wires:
                w.Electricity.ApplyWires(reader);
                break;
            case NetMessage.RailCarts:
                w.Railway.ApplyCarts(reader);
                break;
            case NetMessage.GroupState:
                Group.Apply(GroupNetCodec.ReadState(reader));
                break;
        }
    }

    /// <summary>Reads a count-prefixed batch of cell changes into <c>netCellsScratch</c>; an id outside this build's
    /// content is bad data (<see cref="BlockTables.RequireAssigned"/>).</summary>
    private void ReadCellChanges(PacketReader reader)
    {
        var count = reader.ReadInt();
        if (count < 0)
            throw new InvalidDataException($"cell batch of {count}");
        netCellsScratch.Clear();
        for (var i = 0; i < count; i++)
        {
            var change = NetCellChangeCodec.Read(reader);
            BlockTables.RequireAssigned(change.Id);
            netCellsScratch.Add(change);
        }
    }

    /// <summary>Asks the server for one chunk (a streamed client loads no chunks itself).</summary>
    private void SendChunkRequest(int cx, int cy, int cz)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client)
            return;
        using var writer = new PacketWriter(NetMessage.ChunkRequest, netClient?.Wire);
        writer.Write(cx);
        writer.Write(cy);
        writer.Write(cz);
        client.Send(writer.ToArray());
    }

    /// <summary>Asks the server for one chunk column's terrain heights (the client's light seeding).</summary>
    private void SendColumnRequest(int cx, int cz)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client)
            return;
        using var writer = new PacketWriter(NetMessage.ColumnRequest, netClient?.Wire);
        writer.Write(cx);
        writer.Write(cz);
        client.Send(writer.ToArray());
    }

    /// <summary>Asks the server to build and send one far-LOD region (a client builds none itself).</summary>
    private void SendLodRequest(int level, int rx, int rz, int nonce)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client)
            return;
        using var writer = new PacketWriter(NetMessage.LodRegionRequest, netClient?.Wire);
        writer.Write(level);
        writer.Write(rx);
        writer.Write(rz);
        writer.Write(nonce);
        client.Send(writer.ToArray());
    }

    private void SendLodAck(int nonce, LodTransfer.Key region, int generation, byte status)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return;
        using var writer = new PacketWriter(NetMessage.LodRegionAck);
        writer.Write(nonce).Write(region.Level).Write(region.X).Write(region.Z)
            .Write(generation).Write(status);
        client.Send(writer.ToArray());
    }

    /// <summary>
    /// Sends one inventory intent while connected and returns whether it went out. The server
    /// replays it against this player's inventory there and answers with the snapshot this client
    /// then imports as the truth, so a local change made optimistically alongside the intent stays
    /// only if the server agreed. False (nothing sent) in singleplayer.
    /// </summary>
    internal bool SendInventoryIntent(InventoryIntent intent)
    {
        PlayInventorySound(intent);
        if (netClient is not { Status: NetworkStatus.Handshaken } client)
            return false;
        using var writer = new PacketWriter(NetMessage.InventoryRequest, netClient?.Wire);
        // Every inventory intent may change the inventory here, so snapshots answering an older
        // intent are dropped until this one's answer arrives
        writer.Write(prediction.Commit(predictsInventory: true));
        InventoryIntentCodec.Write(writer, intent);
        client.Send(writer.ToArray());
        return true;
    }

    /// <summary>
    /// The inventory's own cues: equip and unequip, for every way a player puts an item on the hotbar or off it, or
    /// wears or takes off gear, the craft, a dropped item's toss and the click of a slot moved by hand. Called with the
    /// local change already applied.
    /// </summary>
    private void PlayInventorySound(InventoryIntent intent)
    {
        switch (intent.Action)
        {
            case NetInventoryAction.Equip:
                // Equipping what the slot already shows clears it, so the (already applied) slot says which happened
                var shown = ActiveWorld?.Inventory.SlotAt(intent.Slot);
                var equipped = shown is { } slot && (intent.IsTool ? slot.IsTool && slot.ToolInstance == intent.Id : !slot.IsTool && slot.Id == intent.Id);
                sfx?.PlayUi(equipped ? SfxLibrary.EquipGroup : SfxLibrary.UnequipGroup);
                break;
            case NetInventoryAction.EquipGear:
                sfx?.PlayUi(SfxLibrary.EquipGroup);
                break;
            case NetInventoryAction.UnequipGear:
                sfx?.PlayUi(SfxLibrary.UnequipGroup);
                break;
            case NetInventoryAction.Craft:
                sfx?.PlayUi(SfxLibrary.CraftGroup);
                break;
            case NetInventoryAction.DropSelected or NetInventoryAction.DropAllSelected or NetInventoryAction.DropItem:
                sfx?.PlayUi(SfxLibrary.ThrowGroup);
                break;
            case NetInventoryAction.MoveSlot or NetInventoryAction.ClearSlot or NetInventoryAction.SwapHands
                or NetInventoryAction.BindStaffSlot or NetInventoryAction.ClearStaffSlot or NetInventoryAction.BindCircle:
                sfx?.PlayUi(SfxLibrary.UiClickGroup);
                break;
        }
    }

    /// <summary>Asks the server to validate and open a held or placed lantern.</summary>
    internal bool SendLanternOpen(int instance, (int X, int Y, int Z) cell)
    {
        using var writer = new PacketWriter(NetMessage.LanternOpen, netClient?.Wire);
        LanternNetCodec.WriteTarget(writer, new(instance, cell));
        if (netClient == null) return false;
        netClient.Send(writer.ToArray());
        return true;
    }

    internal bool SendLanternMove(VoxelEngine.Simulation.Chests.ChestMove move)
    {
        using var writer = new PacketWriter(NetMessage.LanternMove, netClient?.Wire);
        ChestNetCodec.WriteMove(writer, move);
        if (netClient == null) return false;
        netClient.Send(writer.ToArray());
        return true;
    }

    /// <summary>The server's newest word on the machine whose screen is open.</summary>
    internal Simulation.Power.MachineReport? MachineReport { get; private set; }

    /// <summary>Tells the server which machine's screen this player has open (null for none); does nothing when not
    /// connected.</summary>
    internal void SendMachineWatch((int X, int Y, int Z)? cell)
    {
        MachineReport = null;
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return;
        using var writer = new PacketWriter(NetMessage.MachineWatch, client.Wire);
        MachineReportCodec.WriteWatch(writer, cell);
        client.Send(writer.ToArray());
    }

    internal bool SendChestOpen(ChestTarget target)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return false;
        using var writer = new PacketWriter(NetMessage.ChestOpen, netClient?.Wire);
        ChestNetCodec.WriteOpen(writer, target);
        client.Send(writer.ToArray());
        return true;
    }

    /// <summary>Sends one move against the chest this player has open; false when not connected. Nothing is predicted:
    /// the panel shows what the server answers.</summary>
    internal bool SendChestMove(VoxelEngine.Simulation.Chests.ChestMove move)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return false;
        using var writer = new PacketWriter(NetMessage.ChestMove, netClient?.Wire);
        ChestNetCodec.WriteMove(writer, move);
        client.Send(writer.ToArray());
        return true;
    }

    /// <summary>Asks the server to stack what this player holds into the chests around it; false when not connected.</summary>
    internal bool SendChestStackNearby()
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return false;
        using var writer = new PacketWriter(NetMessage.ChestStackNearby, netClient?.Wire);
        client.Send(writer.ToArray());
        return true;
    }

    /// <summary>Tells the server what this player's magnifying glass searches for; does nothing when not connected.</summary>
    internal void SendChestFilterTerm(string term)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return;
        using var writer = new PacketWriter(NetMessage.ChestFilterTerm, client.Wire);
        writer.Write(term);
        client.Send(writer.ToArray());
    }

    /// <summary>Tells the server this player closed its chest panel; false when not connected.</summary>
    internal bool SendChestClose()
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return false;
        using var writer = new PacketWriter(NetMessage.ChestClose, netClient?.Wire);
        client.Send(writer.ToArray());
        return true;
    }

    // The server's answer for the open chest: the contents the panel shows, or the closed answer, which takes the
    // chest part of the panel down (a snapshot of a chest the panel is no longer on is stale and ignored). A closed
    // answer for a chest that turned out barred, or for a locked chest the player holds no key for says why (the client keeps no chest state, so it cannot
    // tell an unlocked chest from a locked one before asking).
    private static void ApplyChestContents(World w, PacketReader reader)
    {
        var answer = ChestNetCodec.ReadContents(reader);
        if (answer is not { } open)
        {
            if (w.ChestPanel.OpenCell is { } cell)
            {
                if (w.GetChunkManager().IsChestBarred(cell.X, cell.Y, cell.Z))
                    ChestTargets.Refuse(w, cell, ChestAccess.BarredMessage);
                else if (ChestAccess.IsLocked(w.Stations.Chests, w.GetChunkManager(), cell.X, cell.Y, cell.Z, out var key)
                         && w.Inventory.CountFor(key) == 0)
                    ChestTargets.Refuse(w, cell, ChestAccess.LockedMessage(key));
            }
            w.ChestPanel.Close();
            return;
        }
        if (w.ChestPanel is { IsOpen: true, LanternInstance: null } panel && panel.Target == open.Target)
            panel.SetContents(open.Contents);
    }

    /// <summary>Asks the server to rename the waystone at a cell (only its first discoverer may); false when not
    /// connected. The answer is fresh <see cref="NetMessage.WaystoneRows"/>.</summary>
    internal bool SendWaystoneRename((int X, int Y, int Z) cell, string name)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return false;
        using var writer = new PacketWriter(NetMessage.WaystoneRename, netClient?.Wire);
        WaystoneNetCodec.WriteRename(writer, cell, name);
        client.Send(writer.ToArray());
        return true;
    }

    /// <summary>Asks the server to put <paramref name="writing"/> on the sign at a cell; false when not connected. The
    /// answer is fresh <see cref="NetMessage.SignTexts"/>.</summary>
    internal bool SendSignWrite((int X, int Y, int Z) cell, SignWriting writing)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return false;
        using var writer = new PacketWriter(NetMessage.SignWrite, client.Wire);
        SignNetCodec.WriteSign(writer, cell, writing);
        client.Send(writer.ToArray());
        return true;
    }

    /// <summary>Asks the server to name a discovered spell (a blank name clears it); false when not connected. The
    /// answer is a fresh <see cref="NetMessage.ArcanaStudy"/>.</summary>
    internal bool SendSpellRename(string key, string name)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return false;
        using var writer = new PacketWriter(NetMessage.ArcanaRename, netClient?.Wire);
        ArcanaStudyCodec.WriteRename(writer, key, name);
        client.Send(writer.ToArray());
        return true;
    }

    /// <summary>A cell the world just changed as part of a predicted action (World.BlockEdited).</summary>
    private void StagePredictedCell(int x, int y, int z, ushort blockId, byte state)
    {
        prediction.Stage(x, y, z);
    }

    /// <summary>
    /// Sends one world intent (World.IntentRaised) with the next sequence id, which also tags the
    /// cells the action predicted and, for an intent whose prediction spends or credits items, the
    /// inventory. Dropped (the prediction is rubberbanded by nothing) when not connected.
    /// </summary>
    private void SendWorldIntent(WorldIntent intent)
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client)
            return;
        using var writer = new PacketWriter(NetMessage.WorldIntent, netClient?.Wire);
        var seq = prediction.Commit(intent.PredictsInventory);
        WorldIntentCodec.Write(writer, seq, intent);
        client.Send(writer.ToArray());
        // A waystone trip lands with a correction later; the session watches for it
        if (intent.Kind == NetIntentKind.Waystone)
            Waystones.NoteTripSent(seq, (intent.X, intent.Y, intent.Z));
        // The throw's cosmetic copy, launched just before this intent was raised, goes if the server refuses it
        if (intent.Kind == NetIntentKind.Throw || intent is { Kind: NetIntentKind.Shoot, Charge: > 0f })
            ActiveWorld?.Throws.TagNewestThrow(seq);
    }

    /// <summary>
    /// Asks the server to respawn this (dead) player and restarts the retry clock. The server
    /// answers with a correction to the respawn point and a status that no longer reads dead.
    /// </summary>
    private void SendRespawn(Camera camera)
    {
        netRespawnTimer = 0f;
        SendWorldIntent(WorldIntent.Respawn(camera.Position, camera.LastAimDirection));
    }

    /// <summary>Tears the connection down and returns to the server list with a notice.</summary>
    internal void DisconnectToMenu(string notice)
    {
        DisconnectNetwork();
        // A client world is storeless; dispose it so its workers stop before the menu.
        if (CurrentWorld == null && ActiveWorld != null)
        {
            var clientWorld = ActiveWorld;
            ActiveWorld = null;
            clientWorld.SaveAndDispose(renderManager);
        }
        Program.ResetWorldViews();
        Program.AbortConnect(notice);
    }

    internal void DisconnectNetwork()
    {
        Group.Reset();
        clientLodStreamer?.CancelAll();
        netClient?.Dispose();
        netClient = null;
        clientStreamer = null;
        clientLodStreamer = null;
        joinGate = null;
        netPlayerId = -1;
        netStateTimer = 0;
        netKeepAliveTimer = 0;
        netCorrectionAck = 0;
        netDead = false;
        DeathLine = null;
        IsOperator = false;
        netRespawnTimer = 0f;
        respawnPrompt.Reset();
        prediction = new ClientPrediction();
        Waystones.Clear();
        if (ActiveWorld == null) return;
        ActiveWorld.ClientMirror.ClearRemotePlayers();
        ActiveWorld.Intents.BlockEdited = null;
        ActiveWorld.Intents.IntentRaised = null;
    }

    /// <summary>The player's group as the quest book and the map screen show it (<see cref="GroupView"/>), fed by the
    /// server's <see cref="NetMessage.GroupState"/>.</summary>
    internal GroupView Group { get; } = new();

    /// <summary>Sends a group action (<see cref="NetGroupAction"/>, with the invite code for a join); nothing while not
    /// connected.</summary>
    internal void SendGroupAction(NetGroupAction action, string code = "")
    {
        if (netClient is not { Status: NetworkStatus.Handshaken } client) return;
        using var writer = new PacketWriter(NetMessage.GroupAction, netClient?.Wire);
        GroupNetCodec.WriteAction(writer, action, code);
        client.Send(writer.ToArray());
    }

    /// <summary>Sends one chat line: a local echo in singleplayer, the server in multiplayer
    /// (which broadcasts it back to every client, so it is never echoed twice).</summary>
    internal void SendChat(string text)
    {
        if (netClient is { Status: NetworkStatus.Handshaken } client)
        {
            using var writer = new PacketWriter(NetMessage.ChatSend, netClient?.Wire);
            writer.Write(text);
            client.Send(writer.ToArray());
            return;
        }

        chatView.AddMessage(ChatKind.Player, chatView.LocalName, text);
    }

    /// <summary>Shares a waypoint in the chat, like <see cref="SendChat"/>: the server passes it to everyone, and alone it is
    /// only echoed.</summary>
    internal void ShareWaypoint(in WaypointShare waypoint)
    {
        if (netClient is { Status: NetworkStatus.Handshaken } client)
        {
            using var writer = new PacketWriter(NetMessage.WaypointShare, netClient?.Wire);
            WaypointNetCodec.Write(writer, waypoint);
            client.Send(writer.ToArray());
            return;
        }

        chatView.AddMessage(ChatKind.Player, chatView.LocalName, waypoint.ChatText, waypoint: waypoint);
    }
}
