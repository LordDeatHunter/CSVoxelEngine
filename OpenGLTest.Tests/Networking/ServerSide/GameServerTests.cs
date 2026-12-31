using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Sockets;
using System.Numerics;
using System.Threading;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Lod.Distant;
using VoxelEngine.Audio;
using VoxelEngine.Commands;
using VoxelEngine.Commands.Definitions;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Quests;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Content.Spells;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Ledge;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.Status;
using VoxelEngine.Tests.Magic;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Content.Shapes;
using Xunit;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A real <see cref="GameServer"/> over loopback: a malformed frame drops only its sender, chunks
/// stream around each moving player while every joiner still spawns at the world spawn, far-LOD requests
/// are built a bounded number per Pump with a repeated request served once, and every player's
/// inventory is its own: intents are replayed against the sender's inventory only, refused ones
/// are corrected by the snapshot the sender gets back, and creative grants need the server's
/// creative flag, which a server that does not allow creative for everyone grants its operators
/// only. World intents are judged by the server for the sending player: a break needs the
/// tool the block asks for and the time its hits take, a placement spends exactly one owned block
/// under the placement rules with a state the server computes, a raw cell write is refused, a
/// blast one player set off reaches every client, and mined loot lands with the breaker. A player's
/// status is the server's: a joiner is told its health, and a dead player acts on nothing until a
/// respawn intent, judged ahead of the eye rule, brings it home. So is its position: a move into a
/// solid cell is corrected and the client's states are ignored until it acks the correction, while
/// a legal walk is never corrected. A random tick's change on the server reaches every client.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GameServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly Dictionary<NetworkClient, Inbox> _inboxes = new(ReferenceEqualityComparer.Instance);

    public GameServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true);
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

    /// <summary>What one test client received, decoded as it arrives.</summary>
    private sealed class Inbox
    {
        public int Seq;
        public PlayerSaveData.InventoryData? Inventory;
        public int InventorySeq;
        public bool FreshInventory;
        public string? GroupCode;
        public readonly Dictionary<int, bool> Results = new();
        public readonly List<(int Seq, NetCellChange Cell)> Corrections = [];
        public readonly List<NetCellChange> Broadcast = [];
        public NetPlayerFlags? Status;
        public bool Operator;
        public int? Health;
        public bool Dead;
        public string DeathLine = "";
        public uint EffectMask;
        public VoxelEngine.WorldGen.Biome? SurfaceBiome;
        public byte Heat;
        public byte Cold;
        public byte ColdHits;
        public readonly List<(int Seq, Vector3 Eye)> PlayerCorrections = [];

        /// <summary>The weather of the newest <see cref="NetMessage.TimeSync"/>, read as the client reads it.</summary>
        public WeatherState? Weather;

        /// <summary>The newest <see cref="NetMessage.EntityList"/> received, decoded.</summary>
        public List<NetEntity>? Entities;

        /// <summary>Every blast received, as the client reads them.</summary>
        public readonly List<Blast> Blasts = [];

        /// <summary>Each listed player's movement flags from the newest <see cref="NetMessage.PlayerList"/>, by name.</summary>
        public readonly Dictionary<string, NetPlayerFlags> ListedFlags = new();

        /// <summary>Each listed player's last action from the newest <see cref="NetMessage.PlayerList"/>, by name.</summary>
        public readonly Dictionary<string, NetPlayerAction> ListedActions = new();

        /// <summary>Whether the newest <see cref="NetMessage.PlayerList"/> listed each player dead, by name.</summary>
        public readonly Dictionary<string, bool> ListedDead = new();

        /// <summary>Each listed player's status-effect mask from the newest <see cref="NetMessage.PlayerList"/>, by name.</summary>
        public readonly Dictionary<string, uint> ListedEffects = new();

        /// <summary>The bait on each listed player's held rod from the newest <see cref="NetMessage.PlayerList"/>, by name.</summary>
        public readonly Dictionary<string, ushort> ListedBait = new();

        /// <summary>The mold cell each listed player is pouring into from the newest <see cref="NetMessage.PlayerList"/>,
        /// by name (null for none).</summary>
        public readonly Dictionary<string, (int X, int Y, int Z)?> ListedPour = new();

        /// <summary>The tap hole each listed player's sap extractor drains from the newest
        /// <see cref="NetMessage.PlayerList"/>, by name (null for none).</summary>
        public readonly Dictionary<string, (int X, int Y, int Z, int Face)?> ListedTap = new();

        /// <summary>Each listed player's ledge byte (<see cref="VoxelEngine.Player.Ledge.LedgeClimb.ToWire"/>) from the
        /// newest <see cref="NetMessage.PlayerList"/>, by name.</summary>
        public readonly Dictionary<string, byte> ListedLedge = new();

        /// <summary>What each listed player's staff shows (<see cref="StaffLook"/>) in the newest
        /// <see cref="NetMessage.PlayerList"/>, by name; only the players that list names.</summary>
        public readonly Dictionary<string, StaffLook> ListedStaff = new();

        /// <summary>Each listed player's grappling hook (<see cref="GrappleLook"/>) in the newest
        /// <see cref="NetMessage.PlayerList"/>, by name.</summary>
        public readonly Dictionary<string, GrappleLook> ListedGrapple = new();

        /// <summary>How many <see cref="NetMessage.GrappleRefused"/> messages arrived.</summary>
        public int GrappleRefusals;

        /// <summary>How many player lists arrived.</summary>
        public int PlayerLists;

        /// <summary>The newest reel minigame bar this angler was sent (<see cref="NetMessage.FishingState"/>), null for none
        /// up, and every bar's outcome in arrival order.</summary>
        public FishingBarState? Bar;
        public readonly List<FishingOutcome> BarOutcomes = [];

        /// <summary>The newest <see cref="NetMessage.StationState"/> payload received, raw (message byte included).</summary>
        public byte[]? Stations;

        /// <summary>Every chat line received, decoded by the client's own reader.</summary>
        public readonly List<ChatMessage> Chat = [];

        /// <summary>Every world sound received, decoded by the client's own reader.</summary>
        public readonly List<SoundEvent> Sounds = [];
        public readonly List<SpellFx> SpellFx = [];
        public readonly List<PickupFx> Pickups = [];

        /// <summary>What this client's player was told it picked up itself.</summary>
        public readonly List<PickupNote> OwnPickups = [];
        public readonly List<TreeFell> Fells = [];
        public readonly List<BlockDamageCodec.Cell> Chops = [];

        public void Drain(NetworkClient client)
        {
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                switch (reader.Message)
                {
                    case NetMessage.InventoryState:
                        InventorySeq = reader.ReadInt();
                        Inventory = InventoryNetCodec.Decode(reader.ReadBytes());
                        FreshInventory = true;
                        break;
                    case NetMessage.GroupState:
                        GroupCode = GroupNetCodec.ReadState(reader).Code;
                        break;
                    case NetMessage.IntentResult:
                    {
                        var seq = reader.ReadInt();
                        Results[seq] = reader.ReadBool();
                        break;
                    }
                    case NetMessage.BlockCorrection:
                    {
                        var seq = reader.ReadInt();
                        foreach (var cell in ReadCells(reader))
                            Corrections.Add((seq, cell));
                        break;
                    }
                    case NetMessage.Blasts:
                    {
                        List<Blast> felt = [];
                        BlastCodec.Read(reader, felt);
                        Blasts.AddRange(felt);
                        break;
                    }
                    case NetMessage.BlockChanges:
                        Broadcast.AddRange(ReadCells(reader));
                        break;
                    case NetMessage.PlayerStatus:
                    {
                        var status = PlayerStatusCodec.Read(reader);
                        Status = status.Modes;
                        Operator = status.Operator;
                        Health = status.Health;
                        Dead = status.Dead;
                        DeathLine = status.DeathLine;
                        EffectMask = status.EffectMask;
                        SurfaceBiome = status.SurfaceBiome;
                        Heat = status.Heat;
                        Cold = status.Cold;
                        ColdHits = status.ColdHits;
                        break;
                    }
                    case NetMessage.TimeSync:
                        // ClientSession's TimeSync case: the clock, then the weather
                        reader.ReadDouble();
                        Weather = new WeatherState(reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat(),
                            reader.ReadFloat());
                        break;
                    case NetMessage.PlayerCorrection:
                    {
                        var seq = reader.ReadInt();
                        PlayerCorrections.Add((seq, reader.ReadVector3()));
                        break;
                    }
                    case NetMessage.EntityList:
                    {
                        // The client's own reader (ClientSession's EntityList case)
                        var count = reader.ReadInt();
                        var entities = new List<NetEntity>(count);
                        for (var i = 0; i < count; i++)
                            entities.Add(NetEntityCodec.Read(reader));
                        Entities = entities;
                        break;
                    }
                    case NetMessage.PlayerList:
                    {
                        ListedStaff.Clear();
                        PlayerLists++;
                        foreach (var listed in PlayerListRecord.ReadAll(reader))
                        {
                            ListedFlags[listed.Name] = listed.Flags;
                            ListedActions[listed.Name] = listed.Action;
                            ListedDead[listed.Name] = listed.Dead;
                            ListedEffects[listed.Name] = listed.Effects;
                            ListedBait[listed.Name] = listed.Bait;
                            ListedPour[listed.Name] = listed.Pour;
                            ListedTap[listed.Name] = listed.Tap;
                            ListedLedge[listed.Name] = listed.Ledge;
                            ListedStaff[listed.Name] = listed.Staff;
                            ListedGrapple[listed.Name] = listed.Grapple;
                        }
                        break;
                    }
                    case NetMessage.StationState:
                        Stations = payload;
                        break;
                    case NetMessage.GrappleRefused:
                        GrappleRefusals++;
                        break;
                    case NetMessage.FishingState:
                        Bar = FishingBarState.ReadNet(reader);
                        if (Bar is { } bar) BarOutcomes.Add(bar.Outcome);
                        break;
                    case NetMessage.ChatMessage:
                        Chat.Add(ChatMessageCodec.Read(reader));
                        break;
                    case NetMessage.SoundEvents:
                    {
                        var sounds = new List<SoundEvent>();
                        SoundEventCodec.Read(reader, sounds);
                        Sounds.AddRange(sounds);
                        break;
                    }
                    case NetMessage.SpellFx:
                    {
                        var effects = new List<SpellFx>();
                        SpellFxCodec.Read(reader, effects);
                        SpellFx.AddRange(effects);
                        break;
                    }
                    case NetMessage.OwnPickups:
                    {
                        var notes = new List<PickupNote>();
                        PickupNoteCodec.Read(reader, notes);
                        OwnPickups.AddRange(notes);
                        break;
                    }
                    case NetMessage.PickupFx:
                    {
                        var pickups = new List<PickupFx>();
                        PickupFxCodec.Read(reader, pickups);
                        Pickups.AddRange(pickups);
                        break;
                    }
                    case NetMessage.TreeFelled:
                        Fells.Add(TreeFellCodec.Read(reader));
                        break;
                    case NetMessage.BlockDamage:
                    {
                        var cells = new List<BlockDamageCodec.Cell>();
                        BlockDamageCodec.Read(reader, cells);
                        Chops.AddRange(cells);
                        break;
                    }
                }
            }
        }

        private static List<NetCellChange> ReadCells(PacketReader reader)
        {
            var count = reader.ReadInt();
            var cells = new List<NetCellChange>(count);
            for (var i = 0; i < count; i++)
                cells.Add(NetCellChangeCodec.Read(reader));
            return cells;
        }

        public Inventory Mirror()
        {
            Assert.NotNull(Inventory);
            var mirror = VoxelEngine.UI.InventoryPanel.Inventory.Empty();
            mirror.Import(Inventory!);
            return mirror;
        }
    }

    private Inbox InboxOf(NetworkClient client)
    {
        if (!_inboxes.TryGetValue(client, out var inbox))
            _inboxes[client] = inbox = new Inbox();
        return inbox;
    }

    private void DrainAll()
    {
        foreach (var (client, inbox) in _inboxes)
            inbox.Drain(client);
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
        InboxOf(client);
        return client;
    }

    private void PumpFor(double seconds)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
    }

    /// <summary>One server frame with the world simulating, as the dedicated server runs it.</summary>
    private void Tick(double dt)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        DrainAll();
    }

    private void SendIntent(NetworkClient client, InventoryIntent intent)
    {
        using var writer = new PacketWriter(NetMessage.InventoryRequest);
        writer.Write(++InboxOf(client).Seq);
        InventoryIntentCodec.Write(writer, intent);
        client.Send(writer.ToArray());
    }

    private int SendWorld(NetworkClient client, WorldIntent intent)
    {
        var seq = ++InboxOf(client).Seq;
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, seq, intent);
        client.Send(writer.ToArray());
        return seq;
    }

    /// <summary>Ticks (the world too) until the server answered intent <paramref name="seq"/>.</summary>
    private bool AwaitResult(NetworkClient client, int seq, double dt = 0.01)
    {
        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (!inbox.Results.ContainsKey(seq) && sw.Elapsed.TotalSeconds < 15)
            Tick(dt);
        Assert.True(inbox.Results.ContainsKey(seq), $"intent #{seq} was never answered");
        return inbox.Results[seq];
    }

    // A PlayerState standing at the join spawn (so no move is clamped), with the given mode request
    private static void SendModes(NetworkClient client, NetPlayerFlags flags) =>
        SendState(client, client.Server!.Value.Spawn, flags);

    // A PlayerState at eye with the given mode request, acking the newest correction applied
    private static void SendState(NetworkClient client, Vector3 eye, NetPlayerFlags flags, int correctionAck = 0,
        byte ledge = 0, float yaw = 0f, GrappleLook grapple = default)
    {
        using var writer = new PacketWriter(NetMessage.PlayerState);
        writer.Write(eye);
        writer.Write(yaw);
        writer.Write(0f);
        writer.Write((byte)flags);
        writer.Write(correctionAck);
        writer.Write(ledge);
        writer.Write(float.NaN);
        writer.Write((byte)0);
        GrappleNetCodec.Write(writer, grapple);
        writer.Write((byte)0);
        client.Send(writer.ToArray());
    }

    /// <summary>
    /// Pumps until <paramref name="client"/> has received an inventory snapshot it has not looked
    /// at yet (each intent is answered by one) and returns the newest as the mirror the client imports.
    /// </summary>
    private Inventory AwaitInventory(NetworkClient client)
    {
        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (!inbox.FreshInventory && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(client);
        }

        Assert.True(inbox.FreshInventory, "no inventory snapshot arrived");
        inbox.FreshInventory = false;
        return inbox.Mirror();
    }

    private ServerPlayer PlayerOf(NetworkClient client)
    {
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        return player;
    }

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;

    /// <summary>
    /// A cleared pocket around the spawn eye: a dirt floor one row under the feet and air for four
    /// rows above it, seven blocks across, so every aim below is a clean line of sight. Ticks the
    /// world until the pocket's chunks have streamed in.
    /// </summary>
    private sealed record Arena(Vector3 Eye, int X, int Y, int Z)
    {
        /// <summary>The cell at eye height two blocks along +X, and the aim at its center.</summary>
        public Vector3 Front => new(X + 2, Y + 1, Z);
        public Vector3 AimAtFront => Vector3.Normalize(Front + new Vector3(0.5f) - Eye);

        /// <summary>The floor cell under <see cref="Front"/>'s column, and an aim landing on its top face.</summary>
        public Vector3 FloorAhead => new(X + 2, Y - 1, Z);
        public Vector3 AimAtFloorAhead =>
            Vector3.Normalize(new Vector3(X + 2.5f, Y - 0.001f, Z + 0.5f) - Eye);

        /// <summary>The floor cell under the player's own feet, aimed at straight down.</summary>
        public Vector3 FloorBelow => new(X, Y - 1, Z);
    }

    private Arena PrepareArena(Vector3 eye)
    {
        var manager = _world.GetChunkManager();
        // The feet row, robust to the eye height's float rounding
        var fx = (int)MathF.Floor(eye.X);
        var fy = (int)MathF.Floor(eye.Y - Camera.EyeHeight + 1e-3f);
        var fz = (int)MathF.Floor(eye.Z);

        bool Loaded()
        {
            for (var x = fx - 3; x <= fx + 3; x++)
            for (var y = fy - 1; y <= fy + 4; y++)
            for (var z = fz - 3; z <= fz + 3; z++)
                if (!manager.TryGetCell(x, y, z, out _, out _))
                    return false;
            return true;
        }

        var sw = Stopwatch.StartNew();
        while (!Loaded() && sw.Elapsed.TotalSeconds < 60)
            Tick(0.05);
        Assert.True(Loaded(), "the arena's chunks never loaded");

        for (var x = fx - 3; x <= fx + 3; x++)
        for (var y = fy - 1; y <= fy + 4; y++)
        for (var z = fz - 3; z <= fz + 3; z++)
            SetCell(new Vector3(x, y, z), y == fy - 1 ? Dirt : BlockType.Air);
        return new Arena(eye, fx, fy, fz);
    }

    private void SetCell(Vector3 cell, ushort id, byte state = 0)
    {
        var chunk = _world.GetChunkManager().ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z);
        Assert.NotNull(chunk);
        var (lx, ly, lz) = VoxelCoords.LocalOf((int)cell.X, (int)cell.Y, (int)cell.Z);
        chunk!.SetBlockRaw(lx, ly, lz, id, state);
    }

    private (ushort Id, byte State) CellAt(Vector3 cell)
    {
        Assert.True(_world.GetChunkManager().TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out var state));
        return (id, state);
    }

    /// <summary>Grants <paramref name="id"/> through a creative request and puts it in hand (a grant never lands on
    /// the hotbar by itself), then drops back to survival.</summary>
    private void GrantAsSurvival(NetworkClient client, ushort id, int count)
    {
        _server.Operators.Add(client.PlayerName);
        SendModes(client, NetPlayerFlags.Creative);
        SendIntent(client, InventoryIntent.CreativeGrant(id, count));
        AwaitInventory(client);
        SendIntent(client, InventoryIntent.PickBlock(id));
        AwaitInventory(client);
        SendModes(client, NetPlayerFlags.None);
        for (var i = 0; i < 100 && PlayerOf(client).Creative; i++) PumpFor(0.05);
        Assert.False(PlayerOf(client).Creative);
    }

    /// <summary>Seconds of server time the bare hand needs to mine <paramref name="block"/>.</summary>
    private static double BareHandSeconds(ushort block) =>
        BreakProgress.RequiredSeconds(Mining.HardnessOf(block, 0), Mining.BlockDamage(null), Mining.BlockHitGapSeconds(null));

    [Fact]
    public void ARaisedHeavyBlowIsShownOnlyForABladeWithOneAndItsLoweringAlways()
    {
        using var client = Connect("Knight");
        var player = PlayerOf(client);
        var spawn = client.Server!.Value.Spawn;

        // An empty hand has no heavy blow to raise
        Assert.False(AwaitResult(client, SendWorld(client, WorldIntent.HeavyCharge(spawn, -Vector3.UnitZ, lowered: false))));
        Assert.NotEqual(NetPlayerAction.HeavyCharge, player.LastAction);

        GrantAsSurvival(client, ContentRegistry.RequireItem("bronze_sword").Id, 1);
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.HeavyCharge(spawn, -Vector3.UnitZ, lowered: false))));
        Assert.Equal(NetPlayerAction.HeavyCharge, player.LastAction);
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.HeavyCharge(spawn, -Vector3.UnitZ, lowered: true))));
        Assert.Equal(NetPlayerAction.HeavyChargeLowered, player.LastAction);
    }

    [Fact]
    public void EachPlayerHasAnInventoryOfItsOwn()
    {
        _server.Operators.Add("First");
        _server.Operators.Add("Second");
        using var first = Connect("First");
        using var second = Connect("Second");
        AwaitInventory(first);
        AwaitInventory(second);

        SendModes(first, NetPlayerFlags.Creative);
        SendIntent(first, InventoryIntent.CreativeGrant(Stone, 5));
        var firstMirror = AwaitInventory(first);

        // The grant landed in the sender's inventory, and its mirror is exactly the server's copy
        Assert.Equal(5, PlayerOf(first).Inventory.CountFor(Stone));
        Assert.Equal(PlayerOf(first).Inventory.CountFor(Stone), firstMirror.CountFor(Stone));
        Assert.Equal(PlayerOf(first).Inventory.IdAt(PlayerOf(first).Inventory.SelectedIndex),
            firstMirror.IdAt(firstMirror.SelectedIndex));

        // ...and nowhere else: not the other player, not the world's own inventory
        Assert.Equal(0, PlayerOf(second).Inventory.CountFor(Stone));
        Assert.Equal(0, _world.Inventory.CountFor(Stone));

        // The other player's own intent answers with its own (still empty) inventory
        SendIntent(second, InventoryIntent.Select(3));
        var secondMirror = AwaitInventory(second);
        Assert.Equal(0, secondMirror.CountFor(Stone));
        Assert.Equal(3, secondMirror.SelectedIndex);
        Assert.NotEqual(3, PlayerOf(first).Inventory.SelectedIndex);
    }

    [Fact]
    public void EquippingSomethingNotOwnedIsRefusedAndTheSnapshotCorrectsIt()
    {
        using var client = Connect("Tester");
        AwaitInventory(client);

        // The client equipped stone optimistically; the server owns none of it for this player
        SendIntent(client, InventoryIntent.EquipStackable(2, Stone));
        var mirror = AwaitInventory(client);
        Assert.Equal(0, mirror.IdAt(2));
        Assert.Equal(0, PlayerOf(client).Inventory.IdAt(2));

        // Nor a tool instance that does not exist
        SendIntent(client, InventoryIntent.EquipTool(2, 12345));
        mirror = AwaitInventory(client);
        Assert.Equal(0, mirror.IdAt(2));

        // Once the player owns it, the same equip goes through
        _server.Operators.Add(client.PlayerName);
        SendModes(client, NetPlayerFlags.Creative);
        SendIntent(client, InventoryIntent.CreativeGrant(Stone, 1));
        AwaitInventory(client);
        SendIntent(client, InventoryIntent.EquipStackable(2, Stone));
        mirror = AwaitInventory(client);
        Assert.Equal(Stone, mirror.IdAt(2));
    }

    [Fact]
    public void CreativeGrantsNeedTheServersCreativeFlag()
    {
        using var client = Connect("Tester");
        AwaitInventory(client);

        // A client who is not an operator asking for creative stays survival, and is told so
        SendModes(client, NetPlayerFlags.Creative | NetPlayerFlags.Flying);
        SendIntent(client, InventoryIntent.CreativeGrant(Stone, 5));
        Assert.Equal(0, AwaitInventory(client).CountFor(Stone));
        Assert.False(PlayerOf(client).Creative);
        Assert.Equal(NetPlayerFlags.None, InboxOf(client).Status);

        // Opped, but this player never asked: still refused
        _server.Operators.Add(client.PlayerName);
        SendModes(client, NetPlayerFlags.None);
        SendIntent(client, InventoryIntent.CreativeGrant(Stone, 5));
        Assert.Equal(0, AwaitInventory(client).CountFor(Stone));

        // Opped and asked for: granted, and only then may the catalog clear it again
        SendModes(client, NetPlayerFlags.Creative);
        SendIntent(client, InventoryIntent.CreativeGrant(Stone, 5));
        Assert.Equal(5, AwaitInventory(client).CountFor(Stone));

        SendModes(client, NetPlayerFlags.None);
        SendIntent(client, InventoryIntent.CreativeClear(Stone));
        Assert.Equal(5, AwaitInventory(client).CountFor(Stone));

        SendModes(client, NetPlayerFlags.Creative);
        SendIntent(client, InventoryIntent.CreativeClear(Stone));
        Assert.Equal(0, AwaitInventory(client).CountFor(Stone));
    }

    [Fact]
    public void AnOperatorMayBeCreativeWhileOthersAreRefused()
    {
        _server.Operators.Add("Op");
        using var op = Connect("Op");
        using var guest = Connect("Guest");
        Assert.True(_server.IsOperator("Op"));
        Assert.False(_server.IsOperator("Guest"));

        // Both are told their status at join; forget it, so a status from here on can only be the
        // answer to the mode request
        foreach (var client in new[] { op, guest })
        {
            var inbox = InboxOf(client);
            var sw = Stopwatch.StartNew();
            while (inbox.Health == null && sw.Elapsed.TotalSeconds < 15)
            {
                _server.Pump(0.01);
                Thread.Sleep(5);
                inbox.Drain(client);
            }
            Assert.NotNull(inbox.Health);
            inbox.Status = null;
        }

        // Both ask for creative flight and a creative grant; the state is handled before the grant
        SendModes(op, NetPlayerFlags.Creative | NetPlayerFlags.Flying);
        SendModes(guest, NetPlayerFlags.Creative | NetPlayerFlags.Flying);
        SendIntent(op, InventoryIntent.CreativeGrant(Stone, 5));
        var opGrant = InboxOf(op).Seq;
        SendIntent(guest, InventoryIntent.CreativeGrant(Stone, 5));
        var guestGrant = InboxOf(guest).Seq;
        var opAccepted = AwaitResult(op, opGrant);
        var guestAccepted = AwaitResult(guest, guestGrant);

        // The operator has what it asked for, and was told nothing (there was nothing to refuse)
        Assert.True(PlayerOf(op).Creative);
        Assert.True(PlayerOf(op).Flying);
        Assert.Null(InboxOf(op).Status);
        Assert.True(opAccepted);
        Assert.Equal(5, PlayerOf(op).Inventory.CountFor(Stone));

        // The guest stays in survival, is told so, and its grant is refused
        Assert.False(PlayerOf(guest).Creative);
        Assert.False(PlayerOf(guest).Flying);
        Assert.Equal(NetPlayerFlags.None, InboxOf(guest).Status);
        Assert.False(guestAccepted);
        Assert.Equal(0, PlayerOf(guest).Inventory.CountFor(Stone));
        Assert.Equal(0, InboxOf(guest).Mirror().CountFor(Stone));
    }

    // Sends one chat line from client
    private static void SendLine(NetworkClient client, string text)
    {
        using var chat = new PacketWriter(NetMessage.ChatSend);
        chat.Write(text);
        client.Send(chat.ToArray());
    }

    // Pumps until client holds a system line matching the predicate, and returns the first
    private ChatMessage AwaitSystemLine(NetworkClient client, Func<ChatMessage, bool> matches)
    {
        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (!inbox.Chat.Any(m => m.Kind == ChatKind.System && matches(m)) && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(client);
        }
        var line = inbox.Chat.FirstOrDefault(m => m.Kind == ChatKind.System && matches(m));
        Assert.True(line.Kind == ChatKind.System && matches(line), "the expected system line never arrived");
        return line;
    }

    [Fact]
    public void ASharedWaypointReachesEveryClientCleanedAndAnImpossibleOneNobody()
    {
        using var sharer = Connect("Sharer");
        using var other = Connect("Other");
        void Share(string name, byte color, int x, int y, int z)
        {
            using var writer = new PacketWriter(NetMessage.WaypointShare);
            WaypointNetCodec.Write(writer, new WaypointShare(name, color, x, y, z));
            sharer.Send(writer.ToArray());
        }

        // Out of bounds, of no color, of no name: each dropped, without dropping the player for it
        Share("Nowhere", 0, int.MaxValue, 0, 0);
        Share("Colorless", byte.MaxValue, 0, 0, 0);
        Share(" \n ", 0, 0, 0, 0);
        Share("  Secret\n  base " + new string('x', 300), 2, 120, 71, -45);
        SendLine(sharer, "that is all");

        foreach (var client in new[] { sharer, other })
        {
            var inbox = InboxOf(client);
            var sw = Stopwatch.StartNew();
            while (!inbox.Chat.Any(m => m.Text == "that is all") && sw.Elapsed.TotalSeconds < 15)
            {
                _server.Pump(0.01);
                Thread.Sleep(5);
                inbox.Drain(client);
            }
            Assert.Contains(inbox.Chat, m => m.Text == "that is all");
            var line = Assert.Single(inbox.Chat, m => m.Waypoint != null);
            Assert.Equal((ChatKind.Player, sharer.PlayerName), (line.Kind, line.Sender));
            var waypoint = line.Waypoint!.Value;
            Assert.StartsWith("Secret base x", waypoint.Name);
            Assert.True(waypoint.Name.Length <= WaystoneNames.MaxLength);
            Assert.Equal(((byte)2, 120, 71, -45), (waypoint.Color, waypoint.X, waypoint.Y, waypoint.Z));
            // The words carry it too
            Assert.Contains(waypoint.Name, line.Text);
        }
    }

    [Fact]
    public void AnOperatorsWeatherCommandReachesEveryClientWithTheDayClock()
    {
        using var op = Connect("Rainmaker");
        using var watcher = Connect("Watcher");
        _server.Operators.Add(op.PlayerName);
        SendLine(op, "/weather storm 600");
        AwaitSystemLine(watcher, m => m.Text.Contains("weather", StringComparison.Ordinal));
        // The command fades its storm in over a moment of the day clock: step past it
        _world.Clock.SetLightingTime(_world.Clock.LightingTime + WeatherConfig.TransitionSeconds);

        // The server's own weather holds the storm, and the watcher's mirror of it arrives with the clock
        var sw = Stopwatch.StartNew();
        var inbox = InboxOf(watcher);
        while ((inbox.Weather is not { Storm: > 0.5f }) && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(watcher);
        }
        var served = _world.WeatherNow;
        Assert.True(served.Storm > 0.5f && served.Precipitation > 0.5f, "the server's weather is not the storm");
        Assert.NotNull(inbox.Weather);
        Assert.True(inbox.Weather!.Value.Storm > 0.5f, "the storm never reached the other client");

        // A client world mirrors what it is sent, whatever its own seed would draw
        var mirror = new WeatherClock(WorldSeed.Default + 1);
        mirror.Mirror(inbox.Weather.Value);
        Assert.Equal(inbox.Weather.Value, mirror.At(_world.Clock.LightingTime + 12345.0));
    }

    [Fact]
    public void AnOperatorsMistCommandReachesEveryClientAndAutoHandsBackToTheDrift()
    {
        using var op = Connect("Fogmaker");
        using var watcher = Connect("Walker");
        _server.Operators.Add(op.PlayerName);
        SendLine(op, "/mist 0.75");
        AwaitSystemLine(watcher, m => m.Text.Contains("mist", StringComparison.Ordinal));
        Assert.Equal(0.75f, _world.WeatherNow.Mist);

        // The command sends the clock at once: the watcher's mirror shows the same mist
        var sw = Stopwatch.StartNew();
        var inbox = InboxOf(watcher);
        while (inbox.Weather is not { Mist: > 0.7f } && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(watcher);
        }
        Assert.Equal(0.75f, inbox.Weather!.Value.Mist);

        // Out of range is refused and changes nothing; auto returns to the seeded drift
        SendLine(op, "/mist 3");
        AwaitSystemLine(op, _ => true);
        Assert.Equal(0.75f, _world.WeatherNow.Mist);
        SendLine(op, "/mist auto");
        AwaitSystemLine(watcher, m => m.Text.Contains("drift", StringComparison.Ordinal));
        Assert.Equal(MistCycle.At(WorldGenerationConfig.Seed, _world.Clock.LightingTime), _world.WeatherNow.Mist);
    }

    [Fact]
    public void AnOperatorsSpawnWithoutCoordinatesLandsOnTheGroundTheyLookAtAndReachesTheClient()
    {
        using var op = Connect("Summoner");
        _server.Operators.Add(op.PlayerName);
        var player = PlayerOf(op);
        player.Pitch = -89f;

        SendLine(op, "/spawn goblin");
        AwaitSystemLine(op, m => m.Text.Contains("Spawned", StringComparison.Ordinal));

        // Looking down, the goblin stands on the block under the player's feet, not at the player's own spot
        var goblin = Assert.Single(_world.Populations.Goblins);
        var flat = new Vector2(goblin.Position.X - player.Position.X, goblin.Position.Z - player.Position.Z);
        Assert.True(flat.Length() < 1f, $"spawned {flat.Length()} blocks aside of the look");
        Assert.True(goblin.Position.Y < player.Position.Y);
        var inbox = InboxOf(op);
        var sw = Stopwatch.StartNew();
        while (!(inbox.Entities?.Any(e => e.Kind == NetEntityKind.Goblin) ?? false) && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(op);
        }
        Assert.Contains(inbox.Entities!, e => e.Kind == NetEntityKind.Goblin);
    }

    [Fact]
    public void AnOperatorsKillMobsKillsOnlyTheNamedKindAndTheClientSeesItGo()
    {
        using var op = Connect("Butcher");
        _server.Operators.Add(op.PlayerName);
        var feet = op.Server!.Value.Spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        Assert.True(_world.Director.SpawnEntity("goblin", feet + new Vector3(3f, 0f, 0f)));
        Assert.True(_world.Director.SpawnEntity("slime", feet + new Vector3(-3f, 0f, 0f)));
        var inbox = InboxOf(op);
        var sw = Stopwatch.StartNew();
        while (!(inbox.Entities?.Any(e => e.Kind == NetEntityKind.Goblin) ?? false) && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(op);
        }
        Assert.Contains(inbox.Entities!, e => e.Kind == NetEntityKind.Goblin);

        SendLine(op, "/killmobs goblin");
        AwaitSystemLine(op, m => m.Text.Contains("Killed", StringComparison.Ordinal));

        // The goblin dies on the server and reaches the client dead (or gone); the slime lives on in both
        Assert.All(_world.Populations.Goblins, goblin => Assert.True(goblin.IsDead || goblin.IsDying));
        Assert.Contains(_world.Populations.Slimes, slime => !slime.IsDead);
        static bool GoblinAlive(NetEntity e) => e.Kind == NetEntityKind.Goblin && e.Health > 0;
        sw.Restart();
        while (inbox.Entities!.Any(GoblinAlive) && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(op);
        }
        Assert.DoesNotContain(inbox.Entities!, GoblinAlive);
        Assert.Contains(inbox.Entities!, e => e.Kind == NetEntityKind.Slime && e.Health > 0);
    }

    [Fact]
    public void AKillOnAnotherPlayerNamesTheCommandInChatAndOnItsDeathScreenNotTheLastAttacker()
    {
        using var op = Connect("Judge");
        using var victim = Connect("Defendant");
        _server.Operators.Add(op.PlayerName);
        PlayerOf(victim).Status.TakeDamage(1, DamageSource.Mob, "Goblin");

        SendLine(op, "/kill Defendant");
        var line = AwaitSystemLine(op, m => DeathMessages.CommandPhrases.Any(phrase => m.Text == $"Defendant {phrase}"));
        Assert.DoesNotContain(InboxOf(op).Chat, m => m.Text.Contains("Goblin", StringComparison.Ordinal));

        var inbox = InboxOf(victim);
        var sw = Stopwatch.StartNew();
        while (!inbox.Dead && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(victim);
        }
        Assert.True(inbox.Dead);
        Assert.Equal(line.Text, inbox.DeathLine);
    }

    [Theory]
    [InlineData(VoxelEngine.Entities.Wildlife.Firefly.FireflyName, NetEntityKind.Firefly)]
    [InlineData(VoxelEngine.Entities.Wildlife.Crab.EntityName, NetEntityKind.Crab)]
    [InlineData(VoxelEngine.Entities.Wildlife.Moth.MothName, NetEntityKind.Moth)]
    [InlineData(VoxelEngine.Entities.Wildlife.Moth.AshName, NetEntityKind.AshMoth)]
    [InlineData(VoxelEngine.Entities.Wildlife.Beetle.ScarabName, NetEntityKind.Scarab)]
    [InlineData(VoxelEngine.Entities.Wildlife.Firefly.EmberName, NetEntityKind.EmberFly)]
    [InlineData(VoxelEngine.Entities.Wildlife.ShellCritter.SnailName, NetEntityKind.Snail)]
    [InlineData(VoxelEngine.Entities.Wildlife.ShellCritter.SkullCrabName, NetEntityKind.SkullCrab)]
    [InlineData(VoxelEngine.Entities.Wildlife.SkittishCritter.JerboaName, NetEntityKind.Jerboa)]
    [InlineData(VoxelEngine.Entities.Wildlife.Frog.DartName, NetEntityKind.DartFrog)]
    [InlineData(VoxelEngine.Entities.Wildlife.Deer.PenguinName, NetEntityKind.Penguin)]
    [InlineData(VoxelEngine.Entities.Wildlife.Rat.PlagueName, NetEntityKind.PlagueRat)]
    [InlineData(VoxelEngine.Entities.Wildlife.Bird.OwlName, NetEntityKind.Owl)]
    [InlineData(VoxelEngine.Entities.Wildlife.Bird.ParrotName, NetEntityKind.Parrot)]
    [InlineData(VoxelEngine.Entities.Wildlife.Bat.CaveBatName, NetEntityKind.CaveBat)]
    [InlineData(VoxelEngine.Entities.Wildlife.WindSeed.EntityName, NetEntityKind.WindSeed)]
    [InlineData(VoxelEngine.Entities.Wildlife.Bird.DuckName, NetEntityKind.Duck)]
    [InlineData(VoxelEngine.Entities.Wildlife.WaterStrider.EntityName, NetEntityKind.WaterStrider)]
    [InlineData(VoxelEngine.Entities.Wildlife.Earthworm.EntityName, NetEntityKind.Earthworm)]
    [InlineData(VoxelEngine.Entities.Wildlife.Tumbleweed.EntityName, NetEntityKind.Tumbleweed)]
    [InlineData(VoxelEngine.Entities.Wildlife.Squirrel.EntityName, NetEntityKind.Squirrel)]
    [InlineData(VoxelEngine.Entities.Wildlife.Deer.CamelName, NetEntityKind.Camel)]
    [InlineData(VoxelEngine.Entities.Wildlife.Deer.CowName, NetEntityKind.Cow)]
    [InlineData(VoxelEngine.Entities.Wildlife.GiantWasp.EntityName, NetEntityKind.GiantWasp)]
    [InlineData(VoxelEngine.Entities.Wildlife.Boar.BuffaloName, NetEntityKind.Buffalo)]
    [InlineData(VoxelEngine.Entities.Wildlife.Boar.MooseName, NetEntityKind.Moose)]
    [InlineData(VoxelEngine.Entities.Wildlife.Deer.OstrichName, NetEntityKind.Ostrich)]
    [InlineData(VoxelEngine.Entities.Wildlife.Fish.TroutName, NetEntityKind.Trout)]
    [InlineData(VoxelEngine.Entities.Wildlife.Fish.CatfishName, NetEntityKind.Catfish)]
    [InlineData(VoxelEngine.Entities.Wildlife.KingCrab.EntityName, NetEntityKind.KingCrab)]
    [InlineData(VoxelEngine.Entities.Wildlife.Vulture.EntityName, NetEntityKind.Vulture)]
    [InlineData(VoxelEngine.Entities.Wildlife.GiantScarab.EntityName, NetEntityKind.GiantScarab)]
    [InlineData(VoxelEngine.Entities.Wildlife.Sky.SkyManta.EntityName, NetEntityKind.SkyManta)]
    [InlineData(VoxelEngine.Entities.Wildlife.Sky.CloudSheep.EntityName, NetEntityKind.CloudSheep)]
    [InlineData(VoxelEngine.Entities.Wildlife.Sky.ShrineFox.EntityName, NetEntityKind.ShrineFox)]
    [InlineData(VoxelEngine.Entities.Dinosaurs.Triceratops.EntityName, NetEntityKind.Triceratops)]
    [InlineData(VoxelEngine.Entities.Dinosaurs.TRex.EntityName, NetEntityKind.TRex)]
    public void AWildAnimalOnTheServerReachesAClientAsItsOwnKind(string name, NetEntityKind kind)
    {
        using var client = Connect("Watcher");
        var eye = PlayerOf(client).Position;
        Assert.True(_world.Director.SpawnEntity(name, eye + new Vector3(2f, 1f, 0f)));

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (!(inbox.Entities?.Any(e => e.Kind == kind) ?? false) && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(client);
        }
        Assert.Contains(inbox.Entities!, e => e.Kind == kind);
    }

    [Fact]
    public void TheDesertsVultureAndGiantScarabReachAClientWithTheirPostureAndHealth()
    {
        using var client = Connect("Watcher");
        var eye = PlayerOf(client).Position;
        Assert.True(_world.Director.SpawnEntity(VoxelEngine.Entities.Wildlife.Vulture.EntityName, eye + new Vector3(2f, 6f, 0f)));
        Assert.True(_world.Director.SpawnEntity(VoxelEngine.Entities.Wildlife.GiantScarab.EntityName, eye + new Vector3(-3f, 1f, 0f)));

        var inbox = InboxOf(client);
        bool Both() => inbox.Entities is { } entities && entities.Any(e => e.Kind == NetEntityKind.Vulture)
                                                      && entities.Any(e => e.Kind == NetEntityKind.GiantScarab);
        var sw = Stopwatch.StartNew();
        while (!Both() && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(client);
        }
        Assert.True(Both(), "both desert creatures should be in the client's entity snapshot");

        // Each arrives as the server holds it: the same health, and what a mirror plays from (its posture)
        foreach (var animal in _world.Populations.Wildlife)
        {
            var entry = inbox.Entities!.Single(e => e.Kind == NetEntity.KindOf(animal.Kind));
            Assert.InRange(entry.Health, 1, animal.MaxHealth);
            Assert.True(NetEntity.TryGetWildlife(entry.Kind, out var species));
            Assert.Equal(animal.Kind, species);
        }
    }

    [Fact]
    public void AGuestCannotChangeTheWeather()
    {
        using var guest = Connect("Guest");
        var before = _world.WeatherNow;
        SendLine(guest, "/weather storm 600");
        AwaitSystemLine(guest, _ => true);
        Assert.Equal(before.Storm, _world.WeatherNow.Storm, 3);
    }

    [Fact]
    public void ALocateCommandAnswersItsSenderWithATeleportLink()
    {
        using var client = Connect("Seeker");
        _server.Operators.Add(client.PlayerName);
        SendLine(client, "/locate tower");

        var answer = AwaitSystemLine(client, m => m.Link != null);
        var parts = answer.Link!.Value.Command.Split(' ');
        Assert.Equal("/tp", parts[0]);
        var landX = (int)MathF.Floor(float.Parse(parts[1], CultureInfo.InvariantCulture));
        var landZ = (int)MathF.Floor(float.Parse(parts[3], CultureInfo.InvariantCulture));

        // Searched from where the sender stands, so it lands beside the tower nearest that player
        var eye = PlayerOf(client).Position;
        Assert.True(StructureLocator.TryFindTower((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z),
            WorldGenerationConfig.TowerLocateRings, out var location));
        Assert.Equal((location.LandX, location.LandZ), (landX, landZ));
    }

    [Fact]
    public void ALocateCommandIsRefusedToAPlayerWhoIsNoOperator()
    {
        using var guest = Connect("Guest");
        SendLine(guest, "/locate tower");

        AwaitSystemLine(guest, m => m.Text == CommandDispatcher.OperatorsOnly && m.Link == null);
    }

    [Fact]
    public void TheTerminalSpeaksToEveryoneAsTheServerAndAnswersOnlyItselfWhenALineNeedsAPlayer()
    {
        using var client = Connect("Listener");
        var replies = new List<string>();
        var warnings = new List<string>();
        void Type(string line) => _server.RunConsoleLine(line, replies.Add, warnings.Add);

        Type("locate tower");
        Type("tp Listener ~ ~5 ~");
        Assert.Equal([CommandContext.NeedsPlayer, CommandContext.NeedsPlayer], warnings);

        // With and without the slash, and the whole rest of the line
        Type("say back in five minutes");
        Type("/say bye");
        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (inbox.Chat.Count(m => m.Kind == ChatKind.Server) < 2 && sw.Elapsed.TotalSeconds < 15)
        {
            PumpFor(0.02);
            inbox.Drain(client);
        }
        Assert.Equal(["back in five minutes", "bye"], inbox.Chat.Where(m => m.Kind == ChatKind.Server).Select(m => m.Text));
        Assert.DoesNotContain(inbox.Chat, m => m.Text == CommandContext.NeedsPlayer);
        Assert.Equal(2, warnings.Count);
    }

    [Fact]
    public void OnlyTheTerminalStopsTheServer()
    {
        var stops = 0;
        _server.StopRequested = () => stops++;
        _server.Operators.Add("Admin");
        using var admin = Connect("Admin");

        SendLine(admin, "/quit");
        AwaitSystemLine(admin, m => m.Text == CommandDispatcher.ConsoleOnly);
        Assert.Equal(0, stops);

        _server.RunConsoleLine("stop", _ => { }, _ => { });
        _server.RunConsoleLine("quit", _ => { }, _ => { });
        Assert.Equal(2, stops);
    }

    [Fact]
    public void ASeedCommandAnswersAClientWithTheServersSeed()
    {
        using var client = Connect("Curious");
        SendLine(client, "/seed");

        AwaitSystemLine(client, m => m.Text == SeedCommand.Line(WorldGenerationConfig.Seed));
    }

    [Fact]
    public void AnOperatorCommandIsRefusedToAPlayerWhoIsNoOperator()
    {
        using var guest = Connect("Guest");
        PumpFor(0.1);
        DrainAll();
        Assert.False(InboxOf(guest).Operator);

        SendLine(guest, "/give stone 5");

        AwaitSystemLine(guest, m => m.Text == CommandDispatcher.OperatorsOnly);
        Assert.Equal(0, PlayerOf(guest).Inventory.CountFor(Stone));
    }

    [Fact]
    public void AnOperatorTeleportsItselfToAnotherPlayer()
    {
        _server.Operators.Add("Op");
        using var op = Connect("Op");
        using var other = Connect("Other");
        PumpFor(0.1);
        DrainAll();
        Assert.True(InboxOf(op).Operator);
        Assert.False(InboxOf(other).Operator);
        PlayerOf(other).Teleport(PlayerOf(op).Position + new Vector3(40f, 3f, -25f));

        SendLine(op, "/tp Other");

        AwaitSystemLine(op, m => m.Text.StartsWith("Teleported", StringComparison.Ordinal));
        Assert.True(Vector3.Distance(PlayerOf(op).Position, PlayerOf(other).Position) < 0.01f);
        // The client is told where it now stands
        Assert.Contains(InboxOf(op).PlayerCorrections, c => Vector3.Distance(c.Eye, PlayerOf(other).Position) < 0.01f);
    }

    [Fact]
    public void ARightClickOnTheMapTeleportsACreativePlayerAtItsHeightAndRefusesASurvivalOne()
    {
        // Even an operator needs creative for the map's click
        _server.Operators.Add("Op");
        using var op = Connect("Op");
        PumpFor(0.1);
        var player = PlayerOf(op);
        var from = player.Position;
        var (x, z) = ((int)from.X + 120, (int)from.Z - 80);

        Assert.False(AwaitResult(op, SendWorld(op, WorldIntent.MapTeleport(from, -Vector3.UnitZ, x, z))));
        Assert.True(Vector3.Distance(from, player.Position) < 1f);

        SendModes(op, NetPlayerFlags.Creative);
        for (var i = 0; i < 100 && !player.Creative; i++) PumpFor(0.05);
        Assert.True(player.Creative);
        from = player.Position;
        Assert.True(AwaitResult(op, SendWorld(op, WorldIntent.MapTeleport(from, -Vector3.UnitZ, x, z))));
        Assert.True(MathF.Abs(from.Y - player.Position.Y) < 0.5f);
        Assert.Equal((x, z), (MathUtils.FloorToInt(player.Position.X), MathUtils.FloorToInt(player.Position.Z)));
        // The client is told where it now stands
        Assert.Contains(InboxOf(op).PlayerCorrections, c => Vector3.Distance(c.Eye, player.Position) < 0.01f);
    }

    [Fact]
    public void GameModeGivesCreativeOnlyToAPlayerWhoMayBeCreative()
    {
        _server.Operators.Add("Op");
        using var op = Connect("Op");
        using var guest = Connect("Guest");

        SendLine(op, "/gamemode creative Guest");
        AwaitSystemLine(op, m => m.Text.Contains("may not be creative", StringComparison.Ordinal));
        Assert.False(PlayerOf(guest).Creative);

        SendLine(op, "/gamemode creative");
        AwaitSystemLine(op, m => m.Text.Contains("now in creative", StringComparison.Ordinal));
        Assert.True(PlayerOf(op).Creative);
        // The client learns its new mode from its status
        Assert.Equal(NetPlayerFlags.Creative, InboxOf(op).Status);
    }

    [Fact]
    public void OpGrantsOperatorRightsAndDeopTakesThemWithCreative()
    {
        _server.Operators.Add("Op");
        using var op = Connect("Op");
        using var guest = Connect("Guest");
        PumpFor(0.1);
        DrainAll();
        Assert.False(InboxOf(guest).Operator);

        SendLine(op, "/op Guest");
        AwaitSystemLine(op, m => m.Text.Contains("now an operator", StringComparison.Ordinal));
        Assert.True(_server.IsOperator("Guest"));
        // The guest's client learns it at once, without rejoining
        PumpFor(0.1);
        DrainAll();
        Assert.True(InboxOf(guest).Operator);
        SendLine(guest, "/gamemode creative");
        AwaitSystemLine(guest, m => m.Text.Contains("now in creative", StringComparison.Ordinal));
        Assert.True(PlayerOf(guest).Creative);

        SendLine(op, "/deop Guest");
        AwaitSystemLine(op, m => m.Text.Contains("no longer an operator", StringComparison.Ordinal));
        Assert.False(_server.IsOperator("Guest"));
        // Creative is an operator's right: it ends with the deop, and the client is told
        Assert.False(PlayerOf(guest).Creative);
        PumpFor(0.1);
        DrainAll();
        Assert.False(InboxOf(guest).Operator);
        Assert.Equal(NetPlayerFlags.None, InboxOf(guest).Status);

        // A player who is no operator cannot op anyone, itself included
        SendLine(guest, "/op Guest");
        AwaitSystemLine(guest, m => m.Text == CommandDispatcher.OperatorsOnly);
        Assert.False(_server.IsOperator("Guest"));
    }

    [Fact]
    public void TheHostingPlayerIsAnOperatorNobodyCanDeop()
    {
        _server.HostPlayer = "Host";
        using var host = Connect("Host");
        Assert.True(_server.IsOperator("Host"));
        // The host's rights come from hosting, so they are never written to the world's operator file
        Assert.False(_server.Operators.Contains("Host"));

        SendLine(host, "/deop Host");
        AwaitSystemLine(host, m => m.Text.Contains("stays an operator", StringComparison.Ordinal));
        Assert.True(_server.IsOperator("Host"));

        SendLine(host, "/op host");
        AwaitSystemLine(host, m => m.Text.Contains("already an operator", StringComparison.Ordinal));
        Assert.Equal(0, _server.Operators.Count);
    }

    [Fact]
    public void CraftingSpendsOnlyTheCraftingPlayersIngredients()
    {
        var (recipe, members, grants) = FirstGrantableRecipe();
        _server.Operators.Add("Crafter");
        _server.Operators.Add("Bystander");
        using var crafter = Connect("Crafter");
        using var bystander = Connect("Bystander");
        AwaitInventory(crafter);
        AwaitInventory(bystander);

        foreach (var client in new[] { crafter, bystander })
        {
            SendModes(client, NetPlayerFlags.Creative);
            foreach (var (id, count) in grants)
            {
                SendIntent(client, InventoryIntent.CreativeGrant(id, count));
                AwaitInventory(client);
            }
        }

        SendIntent(crafter, InventoryIntent.Craft(recipe.Name, 1, members));
        var mirror = AwaitInventory(crafter);

        var crafted = PlayerOf(crafter).Inventory;
        var untouched = PlayerOf(bystander).Inventory;
        Assert.True(crafted.CountFor(recipe.ResultId) > untouched.CountFor(recipe.ResultId),
            "the crafter got no result");
        foreach (var (id, _) in grants)
            Assert.True(crafted.CountFor(id) < untouched.CountFor(id), $"the crafter spent no {id}");
        Assert.Equal(crafted.CountFor(recipe.ResultId), mirror.CountFor(recipe.ResultId));

        // A craft fed with a member the ingredient does not accept is refused and spends nothing
        var wrong = (ushort[])members.Clone();
        wrong[0] = 1;
        while (recipe.Ingredients[0].Accepts(wrong[0]))
            wrong[0]++;
        SendIntent(bystander, InventoryIntent.Craft(recipe.Name, 1, wrong));
        AwaitInventory(bystander);
        foreach (var (id, count) in grants)
            Assert.Equal(count, untouched.CountFor(id));
        Assert.Equal(0, untouched.CountFor(recipe.ResultId));
    }

    /// <summary>
    /// A recipe a creative player can afford from scratch: every ingredient fed with its first
    /// accepted member, the result not itself an ingredient, and one craft fitting an inventory that
    /// holds exactly the granted ingredients.
    /// </summary>
    private static (CraftingRecipe Recipe, ushort[] Members, List<(ushort Id, int Count)> Grants) FirstGrantableRecipe()
    {
        foreach (var recipe in ContentRegistry.CraftingRecipes)
        {
            var members = new ushort[recipe.Ingredients.Length];
            var totals = new Dictionary<ushort, int>();
            for (var i = 0; i < members.Length; i++)
            {
                var ingredient = recipe.Ingredients[i];
                members[i] = ingredient.AcceptedIds[0];
                totals[members[i]] = totals.GetValueOrDefault(members[i]) + ingredient.Count;
            }
            if (totals.ContainsKey(recipe.ResultId))
                continue;

            var dryRun = Inventory.Empty();
            var grants = new List<(ushort, int)>();
            var granted = true;
            foreach (var (id, count) in totals)
            {
                granted &= dryRun.Add(id, count) && dryRun.CountFor(id) == count;
                grants.Add((id, count));
            }
            if (granted && dryRun.CanCraftBatch(recipe, 1, (index, _) => members[index]))
                return (recipe, members, grants);
        }

        throw new InvalidOperationException("no crafting recipe can be afforded from creative grants");
    }

    [Fact]
    public void AWorkbenchRecipeCraftsOnTheServerOnlyBesideAWorkbench()
    {
        using var smith = Connect("Smith");
        var arena = PrepareArena(smith.Server!.Value.Spawn);
        AwaitInventory(smith);
        var bench = ContentRegistry.RequireBlock("workbench");
        var recipe = ContentRegistry.CraftingRecipes.First(r => r.StationId == bench.Id && !r.NeedsUpgrade
            && r.Ingredients.All(i => !i.IsTag));
        var members = recipe.Ingredients.Select(i => i.Id).ToArray();
        var player = PlayerOf(smith);
        foreach (var ingredient in recipe.Ingredients)
            player.Inventory.Add(ingredient.Id, ingredient.Count * 2);

        // No workbench in reach: the server refuses, whatever the client believes
        SendIntent(smith, InventoryIntent.Craft(recipe.Name, 1, members));
        AwaitInventory(smith);
        Assert.Equal(0, player.Inventory.CountFor(recipe.ResultId));

        // One beside the player (either half counts): crafted
        SetCell(arena.Front, bench.SideHalfId);
        SendIntent(smith, InventoryIntent.Craft(recipe.Name, 1, members));
        AwaitInventory(smith);
        Assert.Equal(recipe.ResultCount, player.Inventory.CountFor(recipe.ResultId));
    }

    [Fact]
    public void AnUpgradeIsSetOnTheServerSeenByEveryClientAndGatesItsRecipesThere()
    {
        using var smith = Connect("Smith");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(smith.Server!.Value.Spawn);
        AwaitInventory(smith);
        var bench = ContentRegistry.RequireBlock("workbench");
        var upgrade = bench.Upgrades[0];
        var recipe = ContentRegistry.CraftingRecipes.First(r => r.StationId == bench.Id
            && r.UpgradeIndex == upgrade.Index && r.Ingredients.All(i => !i.IsTag));
        GrantAsSurvival(smith, upgrade.ItemId, 1);
        var members = recipe.Ingredients.Select(i => i.Id).ToArray();
        var player = PlayerOf(smith);
        foreach (var ingredient in recipe.Ingredients)
            player.Inventory.Add(ingredient.Id, ingredient.Count * 2);

        // A plain bench in reach (facing south, its side half one cell further along +X): the server refuses
        const byte south = 1;
        var side = arena.Front + TallBlock.SideOffset(south);
        SetCell(arena.Front, bench.Id, south);
        SetCell(side, bench.SideHalfId, south);
        SendIntent(smith, InventoryIntent.Craft(recipe.Name, 1, members));
        AwaitInventory(smith);
        Assert.Equal(0, player.Inventory.CountFor(recipe.ResultId));

        // A right-click with the upgrade's item sets it on both halves and spends the item
        var watched = InboxOf(watcher).Broadcast.Count;
        // Aimed at the bench top, which its hitbox covers wall to wall
        var aim = Vector3.Normalize(arena.Front + new Vector3(0.5f, 0.9f, 0.5f) - arena.Eye);
        var seq = SendWorld(smith, WorldIntent.Use(arena.Eye, aim, arena.Front));
        Assert.True(AwaitResult(smith, seq), "setting the upgrade was refused");
        Assert.True(upgrade.IsSet(CellAt(arena.Front).State) && upgrade.IsSet(CellAt(side).State));
        Assert.Equal(0, player.Inventory.CountFor(upgrade.ItemId));

        // The other client is told at once
        var inbox = InboxOf(watcher);
        bool Seen() => inbox.Broadcast.Skip(watched).Any(c => c.X == (int)arena.Front.X && c.Y == (int)arena.Front.Y
            && c.Z == (int)arena.Front.Z && c.Id == bench.Id && upgrade.IsSet(c.State));
        var sw = Stopwatch.StartNew();
        while (!Seen() && sw.Elapsed.TotalSeconds < 10)
            Tick(0.01);
        Assert.True(Seen(), "the other client never saw the upgrade");

        // Now the server crafts it (the Use's own snapshot already came; wait for the craft's)
        inbox = InboxOf(smith);
        inbox.FreshInventory = false;
        SendIntent(smith, InventoryIntent.Craft(recipe.Name, 1, members));
        AwaitInventory(smith);
        Assert.Equal(recipe.ResultCount, player.Inventory.CountFor(recipe.ResultId));
    }

    [Fact]
    public void ARemotePlayerTurnsACrankAndEveryClientGetsItsNetworksSpeed()
    {
        using var turner = Connect("Turner");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(turner.Server!.Value.Spawn);
        var crank = ContentRegistry.RequireBlock("hand_crank");
        var shaft = ContentRegistry.RequireBlock("shaft");
        // A crank on the end of a west-east shaft run, at eye height ahead
        const byte alongX = 2;
        SetCell(arena.Front, crank.Id, alongX);
        SetCell(arena.Front + Vector3.UnitX, shaft.Id, alongX);
        SetCell(arena.Front + 2 * Vector3.UnitX, shaft.Id, alongX);
        Tick(PowerConfig.SweepSeconds + 0.1);

        var seq = SendWorld(turner, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(turner, seq), "the crank turn was refused");
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        Assert.True(_world.Stations.Power.SpeedAt(key) > 0f || TickUntilTurning(key), "the server's network never turned");

        var inbox = InboxOf(watcher);
        bool Turning()
        {
            if (inbox.Stations is not { } stations) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Power.MirroredSpeedOf(key) > 0f;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        var sw = Stopwatch.StartNew();
        while (!Turning() && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Turning(), "the watcher never got the turning network's speed");
    }

    [Fact]
    public void AGeneratedIngotPileIsFilledByTheServerAndReachesTheClient()
    {
        using var client = Connect("Smith");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var copper = ContentRegistry.RequireItem("copper_ingot");
        var (x, y, z) = (arena.X + 2, arena.Y, arena.Z);
        SetCell(new Vector3(x, y, z), copper.IngotBlockId);

        IReadOnlyList<ushort>? Mirrored()
        {
            if (InboxOf(client).Stations is not { } stations) return null;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.IngotPiles.IngotsAt(x, y, z);
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        var sw = Stopwatch.StartNew();
        while (Mirrored() == null && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.NotEmpty(_world.Stations.IngotPiles.IngotsAt(x, y, z)!);
        Assert.Equal(_world.Stations.IngotPiles.IngotsAt(x, y, z), Mirrored());
    }

    [Fact]
    public void AConqueredPyramidOpensForEveryClientIncludingOneThatJoinsLater()
    {
        using var early = Connect("Early");
        // A pyramid well away from the spawn: its bricks are site-locked until its pharaoh falls on the server
        var site = new PyramidSite(9, 9, 9000, 9000, 20, PyramidConfig.MinHalfWidth, 0, 0, 0x9A9Aul);
        var inside = (site.CenterX, site.BaseY + 2, site.CenterZ);
        var record = _world.Landmarks.Pyramids.Track(site);
        Assert.True(MirroredLock(early, inside) ?? true, "a client saw the pyramid open before its pharaoh fell");

        _world.Landmarks.Pyramids.Conquer(record);
        using var late = Connect("Late");
        foreach (var player in new[] { early, late })
        {
            var sw = Stopwatch.StartNew();
            while (MirroredLock(player, inside) != false && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
            Assert.False(MirroredLock(player, inside), "a client never saw the conquered pyramid open");
        }
    }

    [Fact]
    public void AConqueredGardenOpensForEveryClientIncludingOneThatJoinsLater()
    {
        using var early = Connect("Early");
        // A garden far off over the land: its rooms refuse building and its walls are locked until it is conquered
        var site = new GardenSite(9, 9, 0, 9000, 9000, WorldGenerationConfig.SkyIslandBottomY + 80, 1, 0x9A9Aul);
        var hall = site.Layout.BossHall;
        var (x, z) = site.ToWorld(hall.Box.CenterU, hall.Box.CenterV);
        var y = hall.FloorY + 1;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        bool Shut(World mirror) => mirror.Landmarks.Gardens.RefusesPlacing(x, y, z, stone) && mirror.GetChunkManager().SiteLock!(x, y, z);
        bool Open(World mirror) => !mirror.Landmarks.Gardens.RefusesPlacing(x, y, z, stone) && !mirror.GetChunkManager().SiteLock!(x, y, z);

        void Await(NetworkClient player, Func<World, bool> state, string what)
        {
            var sw = Stopwatch.StartNew();
            while (Mirrored(player, state) != true && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
            Assert.True(Mirrored(player, state), what);
        }

        var record = _world.Landmarks.Gardens.Track(site);
        Await(early, Shut, "a client never heard of the garden it stands by");

        _world.Landmarks.Gardens.Conquer(record);
        using var late = Connect("Late");
        foreach (var player in new[] { early, late }) Await(player, Open, "a client never saw the conquered garden open");
    }

    [Fact]
    public void AGardensProgressReachesEveryClientIncludingOneThatJoinsLater()
    {
        using var early = Connect("Early");
        var site = new GardenSite(9, 9, 0, 9000, 9000, WorldGenerationConfig.SkyIslandBottomY + 80, 1,
            TestGardens.HashWithKeysInTheOpen(0x9A9Aul));
        var progress = _world.Landmarks.Gardens.Track(site).Progress;
        var keyRoom = site.Layout.RoomsOf(1).First(r => r.Purpose == GardenRoomPurpose.Key).Index;
        Assert.True(progress.TryTakeKey(keyRoom));

        using var late = Connect("Late");
        foreach (var player in new[] { early, late })
        {
            bool Knows(World mirror) => mirror.Landmarks.Gardens.Find(site.Key) is { Progress: { } known }
                                        && known.IsFinished(keyRoom) && known.KeysOn(1) == progress.KeysOn(1)
                                        && known.RoomsOn(1) == progress.RoomsOn(1);
            var sw = Stopwatch.StartNew();
            while (Mirrored(player, Knows) != true && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
            Assert.True(Mirrored(player, Knows), "a client never heard of the key and the finished room");
        }
    }

    // Whether the cell is site-locked in a client mirror of the player's newest station snapshot; null before one came
    private bool? MirroredLock(NetworkClient player, (int X, int Y, int Z) cell) =>
        Mirrored(player, mirror => mirror.Landmarks.Pyramids.IsLocked(cell.X, cell.Y, cell.Z));

    // What a client mirror of the player's newest station snapshot answers; null before one came
    private bool? Mirrored(NetworkClient player, Func<World, bool> ask)
    {
        if (InboxOf(player).Stations is not { } stations) return null;
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(stations);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            return ask(mirror);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ARemotePlayerFeedsAPoweredSawmillAndEveryClientSeesWhatItSaws()
    {
        using var miller = Connect("Miller");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(miller.Server!.Value.Spawn);
        // A sawmill at eye height ahead, driven by a crank two cells along a west-east shaft and another beside it
        const byte alongX = 2;
        var sawmillCell = arena.Front;
        SetCell(sawmillCell, ContentRegistry.RequireBlock("sawmill").Id, alongX);
        SetCell(sawmillCell + 3 * Vector3.UnitX, ContentRegistry.RequireBlock("hand_crank").Id, alongX);
        SetCell(sawmillCell + Vector3.UnitX, ContentRegistry.RequireBlock("shaft").Id, alongX);
        SetCell(sawmillCell + 2 * Vector3.UnitX, ContentRegistry.RequireBlock("hand_crank").Id, alongX);
        Tick(PowerConfig.SweepSeconds + 0.1);

        var recipe = ContentRegistry.SawRecipes[0];
        GrantAsSurvival(miller, recipe.InputId, 1);
        Assert.True(AwaitResult(miller, SendWorld(miller, WorldIntent.Use(arena.Eye, arena.AimAtFront, sawmillCell))),
            "the sawmill refused the log");
        var key = ((int)sawmillCell.X, (int)sawmillCell.Y, (int)sawmillCell.Z);
        Assert.Equal(1, _world.Stations.Machines.StateAt(key)?.Count);

        // The watcher's mirror learns what the sawmill holds from the station snapshot, for its look-at label
        var inbox = InboxOf(watcher);
        bool MirrorHoldsOre()
        {
            if (inbox.Stations is not { } stations) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Machines.StateAt(key) is { Count: 1 } held && held.InputId == recipe.InputId;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        var wait = Stopwatch.StartNew();
        while (!MirrorHoldsOre() && wait.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(MirrorHoldsOre(), "the watcher never saw what the sawmill holds");

        // The cranks are turned on the server as a player's turn would; the sawmill works the log while they spin
        var crankKey = (key.Item1 + 2, key.Item2, key.Item3);
        var sw = Stopwatch.StartNew();
        while (!_world.Drops.Any(d => d.BlockId == recipe.ResultId) && sw.Elapsed.TotalSeconds < 20)
        {
            _world.Stations.Power.Crank(_world.GetChunkManager(), crankKey);
            _world.Stations.Power.Crank(_world.GetChunkManager(), (key.Item1 + 3, key.Item2, key.Item3));
            Tick(0.25);
        }
        Assert.Contains(_world.Drops, d => d.BlockId == recipe.ResultId);
        Assert.Null(_world.Stations.Machines.StateAt(key));

        sw.Restart();
        while (!(inbox.Entities?.Any(e => e.Kind == NetEntityKind.Drop && e.ItemId == recipe.ResultId) ?? false)
               && sw.Elapsed.TotalSeconds < 10)
            Tick(0.1);
        Assert.Contains(inbox.Entities!, e => e.Kind == NetEntityKind.Drop && e.ItemId == recipe.ResultId);
    }

    [Theory]
    [InlineData("spring_coiler")]
    [InlineData("cutter")]
    public void ARemotePlayerFeedsAWireMachineAndEveryClientSeesItWork(string machine)
    {
        using var smith = Connect("Smith");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(smith.Server!.Value.Spawn);
        const byte alongX = 2;
        var type = ContentRegistry.RequireBlock(machine);
        SetCell(arena.Front, type.Id, alongX);
        SetCell(arena.Front + Vector3.UnitX, ContentRegistry.RequireBlock("shaft").Id, alongX);
        for (var i = 2; i <= 3; i++)
            SetCell(arena.Front + i * Vector3.UnitX, ContentRegistry.RequireBlock("hand_crank").Id, alongX);
        Tick(PowerConfig.SweepSeconds + 0.1);

        var recipe = MachineRecipes.For(type.Power!.Machine)[0];
        var input = recipe.InputIds[0];
        GrantAsSurvival(smith, input, recipe.InputCount);
        Assert.True(AwaitResult(smith, SendWorld(smith, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front))),
            $"the {machine} refused its input");
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);

        // While it turns the watcher's mirror shows what it holds and how far the unit is: its label and its moving parts
        bool TurnUntil(Func<bool> done)
        {
            var sw = Stopwatch.StartNew();
            while (!done() && sw.Elapsed.TotalSeconds < 20)
            {
                for (var i = 2; i <= 3; i++) _world.Stations.Power.Crank(_world.GetChunkManager(), (key.Item1 + i, key.Item2, key.Item3));
                Tick(0.1);
            }
            return done();
        }
        Assert.True(TurnUntil(() => Mirrored(watcher, mirror =>
                mirror.Stations.Machines.StateAt(key) is { Progress: > 0f } held && held.InputId == input) == true),
            $"the watcher never saw the {machine} at work");
        var inbox = InboxOf(watcher);
        Assert.True(TurnUntil(() => inbox.Entities?.Any(e => e.Kind == NetEntityKind.Drop && e.ItemId == recipe.ResultId) ?? false),
            $"the watcher never saw what the {machine} made");
        Assert.Null(_world.Stations.Machines.StateAt(key));
    }

    [Fact]
    public void AClientsCraftWearsTheBenchsToolAndOnlyOneOfTwoClientsTakesItOff()
    {
        using var smith = Connect("Smith");
        using var rival = Connect("Rival");
        var arena = PrepareArena(smith.Server!.Value.Spawn);
        var bench = ContentRegistry.RequireBlock("workbench");
        var upgrade = bench.Upgrades.First(u => u.Assembler);
        SetCell(arena.Front, bench.Id, upgrade.StateBit);
        var recipe = ContentRegistry.CraftingRecipes.First(r => r.Upgrade == upgrade);
        var members = recipe.Ingredients.Select(i => i.AcceptedIds[0]).ToArray();
        foreach (var (ingredient, id) in recipe.Ingredients.Zip(members)) GrantAsSurvival(smith, id, ingredient.Count);
        var cell = arena.Front.BlockCell();
        var unworn = _world.Stations.StationTools.ToolAt(cell, upgrade).Get<DurabilityComponent>().UsesLeft;

        Tick(0.5);
        SendIntent(smith, InventoryIntent.Craft(recipe.Name, 1, members));
        Assert.Equal(recipe.ResultCount, AwaitInventory(smith).CountFor(recipe.ResultId));

        // Both click it in their windows: one gets it, as worn as it is, and the other is refused
        var first = SendWorld(smith, WorldIntent.TakeStationTool(arena.Eye, arena.AimAtFront, cell, upgrade.Index));
        var second = SendWorld(rival, WorldIntent.TakeStationTool(arena.Eye, arena.AimAtFront, cell, upgrade.Index));
        Assert.True(AwaitResult(smith, first) ^ AwaitResult(rival, second));
        Assert.False(upgrade.IsSet(CellAt(arena.Front).State));
        var tool = Assert.Single(PlayerOf(smith).Inventory.Tools.Concat(PlayerOf(rival).Inventory.Tools),
            t => t.DefinitionId == upgrade.ItemId);
        Assert.Equal(unworn - 1, tool.Get<DurabilityComponent>().UsesLeft);
    }

    [Fact]
    public void AQuernUnderATurningCrankGrindsOnTheServerAndEveryClientSeesItsTopTurn()
    {
        using var miller = Connect("Miller");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(miller.Server!.Value.Spawn);
        // A quern at eye height ahead with an upright crank standing on it
        var quernCell = arena.Front;
        SetCell(quernCell, ContentRegistry.RequireBlock("quern").Id);
        SetCell(quernCell + Vector3.UnitY, ContentRegistry.RequireBlock("hand_crank").Id, Placement.UprightHollow);
        var key = ((int)quernCell.X, (int)quernCell.Y, (int)quernCell.Z);
        _world.Stations.Querns.Ensure(key.Item1, key.Item2, key.Item3);
        Tick(PowerConfig.SweepSeconds + 0.1);
        Assert.False(_world.Stations.Querns.IsSpinning(key.Item1, key.Item2, key.Item3), "a still crank turned the quern");

        var inbox = InboxOf(watcher);
        bool MirrorSpins()
        {
            if (inbox.Stations is not { } stations) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Querns.IsSpinning(key.Item1, key.Item2, key.Item3);
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }

        // The crank is turned on the server as a player's turn would; the quern grinds by itself while it spins
        var crankKey = (key.Item1, key.Item2 + 1, key.Item3);
        var sw = Stopwatch.StartNew();
        while (!MirrorSpins() && sw.Elapsed.TotalSeconds < 10)
        {
            _world.Stations.Power.Crank(_world.GetChunkManager(), crankKey);
            _world.Stations.Power.Crank(_world.GetChunkManager(), (key.Item1 + 3, key.Item2, key.Item3));
            Tick(0.1);
        }
        Assert.True(MirrorSpins(), "the watcher never saw the powered quern's top turn");
    }

    [Fact]
    public void ATurningBellowsStrokeReachesEveryClientSoItsBagMovesWithTheServers()
    {
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(watcher.Server!.Value.Spawn);
        // A mechanical bellows at eye height ahead on the end of a west-east shaft, a crank behind it
        const byte alongX = 2;
        var bellows = ContentRegistry.RequireBlock("mechanical_bellows");
        SetCell(arena.Front, bellows.Id, alongX);
        SetCell(arena.Front + Vector3.UnitX, ContentRegistry.RequireBlock("shaft").Id, alongX);
        SetCell(arena.Front + 2 * Vector3.UnitX, ContentRegistry.RequireBlock("hand_crank").Id, alongX);
        Tick(PowerConfig.SweepSeconds + 0.1);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        var crankKey = (key.Item1 + 2, key.Item2, key.Item3);

        // The stroke a client's mirror reads out of the station snapshot: what its bellows' bag is posed by
        var inbox = InboxOf(watcher);
        float? MirroredStroke()
        {
            if (inbox.Stations is not { } stations) return null;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Machines.WorkCycle(key, bellows.Power!, mirror.GetChunkManager());
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }

        var sw = Stopwatch.StartNew();
        while (MirroredStroke() is not > 0f && sw.Elapsed.TotalSeconds < 10)
        {
            _world.Stations.Power.Crank(_world.GetChunkManager(), crankKey);
            Tick(0.1);
        }
        var mirrored = MirroredStroke();
        Assert.True(mirrored is > 0f, "the watcher never got the bellows' stroke");
        // The snapshot is at most a broadcast old: the client is on the server's stroke, not one of its own
        var ahead = _world.Stations.Machines.WorkCycle(key, bellows.Power!, _world.GetChunkManager())!.Value - mirrored.Value;
        ahead -= MathF.Round(ahead);
        Assert.True(MathF.Abs(ahead) < 0.25f, $"the watcher's stroke is {ahead} of a stroke off the server's");
    }

    [Fact]
    public void ABellIsRungByTheServerAndEveryClientSeesTheStroke()
    {
        using var ringer = Connect("Ringer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(ringer.Server!.Value.Spawn);
        var bell = BlockType.Types.Values.First(t => t.IsBell).Id;
        SetCell(arena.Front + Vector3.UnitY, ContentRegistry.RequireBlock("stone").Id);
        SetCell(arena.Front, bell);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);

        Assert.True(AwaitResult(ringer, SendWorld(ringer, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front))),
            "the ring was refused");
        var (id, struck) = CellAt(arena.Front);
        Assert.Equal(bell, id);
        Assert.NotEqual(0, struck);

        // The stroke itself is what the watcher is sent, so its side can swing and sound the same bell
        var inbox = InboxOf(watcher);
        bool Seen() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == key && c.Id == bell && c.State == struck);
        var sw = Stopwatch.StartNew();
        while (!Seen() && sw.Elapsed.TotalSeconds < 10) Tick(0.05);
        Assert.True(Seen(), "the watcher never saw the bell struck");
    }

    [Fact]
    public void ARemotePlayerDisengagesAClutchAndEveryClientSeesTheRunCut()
    {
        using var fitter = Connect("Fitter");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(fitter.Server!.Value.Spawn);
        // crank, clutch, shaft north to south across the look; the clutch at eye height ahead
        const byte alongZ = 0;
        SetCell(arena.Front - Vector3.UnitZ, ContentRegistry.RequireBlock("hand_crank").Id, alongZ);
        SetCell(arena.Front, ContentRegistry.RequireBlock("clutch").Id, alongZ);
        SetCell(arena.Front + Vector3.UnitZ, ContentRegistry.RequireBlock("shaft").Id, alongZ);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        var shaft = (key.Item1, key.Item2, key.Item3 + 1);
        var crank = (key.Item1, key.Item2, key.Item3 - 1);
        Tick(PowerConfig.SweepSeconds + 0.1);
        Assert.Same(_world.Stations.Power.NetworkAt(crank), _world.Stations.Power.NetworkAt(shaft));

        Assert.True(AwaitResult(fitter, SendWorld(fitter, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front))),
            "the clutch click was refused");
        Assert.True(_world.GetChunkManager().TryGetCell(key.Item1, key.Item2, key.Item3, out _, out var state));
        Assert.NotEqual(0, state & PowerProfile.ClutchOpenBit);
        Tick(PowerConfig.SweepSeconds + 0.1);
        Assert.NotSame(_world.Stations.Power.NetworkAt(crank), _world.Stations.Power.NetworkAt(shaft));

        // The watcher sees the clutch open (a cell change) and the crank's own network turn
        _world.Stations.Power.Crank(_world.GetChunkManager(), crank);
        var inbox = InboxOf(watcher);
        bool Open() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == key && (c.State & PowerProfile.ClutchOpenBit) != 0);
        bool Turning()
        {
            if (inbox.Stations is not { } stations) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Power.MirroredSpeedOf(crank) > 0f;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        var sw = Stopwatch.StartNew();
        while (!(Open() && Turning()) && sw.Elapsed.TotalSeconds < 10)
        {
            _world.Stations.Power.Crank(_world.GetChunkManager(), crank);
            Tick(0.1);
        }
        Assert.True(Open(), "the watcher never saw the clutch disengage");
        Assert.True(Turning(), "the watcher never got the crank's network");
    }

    [Fact]
    public void ARemotePlayersWrenchPicksASawmillsRecipeForEveryClient()
    {
        using var fitter = Connect("Fitter");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(fitter.Server!.Value.Spawn);
        SetCell(arena.Front, ContentRegistry.RequireBlock("sawmill").Id, 2);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        var pick = MachineRecipes.For(MachineKind.Saw).Count - 1;

        // Bare-handed the pick is refused
        Assert.False(AwaitResult(fitter, SendWorld(fitter, WorldIntent.PickRecipe(arena.Eye, arena.AimAtFront, arena.Front, pick))));
        Assert.Equal(MachineRecipes.Auto, _world.Stations.Machines.PickAt(key, MachineKind.Saw));

        GrantAsSurvival(fitter, ContentRegistry.RequireItem("wrench").Id, 1);
        Assert.True(AwaitResult(fitter, SendWorld(fitter, WorldIntent.PickRecipe(arena.Eye, arena.AimAtFront, arena.Front, pick))));
        Assert.Equal(pick, _world.Stations.Machines.PickAt(key, MachineKind.Saw));

        var inbox = InboxOf(watcher);
        bool Mirrored()
        {
            if (inbox.Stations is not { } stations) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Machines.PickAt(key, MachineKind.Saw) == pick;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        var sw = Stopwatch.StartNew();
        while (!Mirrored() && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Mirrored(), "the watcher never got the sawmill's recipe");
    }

    [Fact]
    public void ARemotePlayerFitsAFoundPartIntoItsShellAndEveryClientSeesTheStructure()
    {
        using var builder = Connect("Builder");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(builder.Server!.Value.Spawn);
        var bloomery = BlockType.Types.Values.First(t => t.MultiblockFitting != null && t.CubeSize() == 2);
        // The cube's -X face at eye height ahead
        for (var dx = 0; dx < 2; dx++)
        for (var dy = 0; dy < 2; dy++)
        for (var dz = 0; dz < 2; dz++)
            SetCell(arena.Front + new Vector3(dx, dy - 1, dz), bloomery.CubeSource());
        var aim = Vector3.Normalize(arena.Front + new Vector3(0f, 0.5f, 0.5f) - arena.Eye);

        // Bare-handed the shell stays bricks
        SendWorld(builder, WorldIntent.Use(arena.Eye, aim, arena.Front));
        PumpFor(0.2);
        Assert.Equal(bloomery.CubeSource(), CellAt(arena.Front).Id);

        var part = bloomery.MultiblockFitting!.ItemId;
        GrantAsSurvival(builder, part, 1);
        Assert.True(AwaitResult(builder, SendWorld(builder, WorldIntent.Use(arena.Eye, aim, arena.Front))),
            "fitting the part was refused");
        Assert.Contains(CellAt(arena.Front).Id, new[] { bloomery.Id, bloomery.MultiblockPartId });
        Assert.Equal(0, PlayerOf(builder).Inventory.CountFor(part));

        // The other client sees the bricks become the structure
        var inbox = InboxOf(watcher);
        bool Seen() => inbox.Broadcast.Any(c => c.Id == bloomery.Id);
        var sw = Stopwatch.StartNew();
        while (!Seen() && sw.Elapsed.TotalSeconds < 10) Tick(0.01);
        Assert.True(Seen(), "the watcher never saw the structure");
    }

    [Fact]
    public void ARemotePlayerBuildsLoadsLightsAndEmptiesACokeOvenAndEveryClientSeesIt()
    {
        using var collier = Connect("Collier");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(collier.Server!.Value.Spawn);
        var type = BlockType.Types.Values.Single(t => t.CokeOven != null);
        // The tower stands on the floor with its opening toward the player, its cells at eye height the chamber
        const int west = 2;
        var origin = arena.Front - Vector3.UnitY;
        var (ax, ay, az) = type.Multiblock!.AnchorAt(west);
        var anchor = origin + new Vector3(ax, ay, az);
        foreach (var cell in type.Multiblock.CellsAt(west)) SetCell(anchor + cell.Offset, cell.Cell.Id);
        var chamber = Vector3.Normalize(arena.Front + new Vector3(0f, 0.5f, 0.5f) - arena.Eye);
        var firebox = Vector3.Normalize(origin + new Vector3(0f, 0.8f, 0.5f) - arena.Eye);
        bool Use(Vector3 aim, Vector3 cell) => AwaitResult(collier, SendWorld(collier, WorldIntent.Use(arena.Eye, aim, cell)));

        Assert.True(Use(chamber, arena.Front), "building the oven was refused");
        Assert.Equal(type.Id, CellAt(anchor).Id);

        var coal = ContentRegistry.RequireItem("coal").Id;
        var recipe = ContentRegistry.DryBurnRecipeForInput(coal)!;
        GrantAsSurvival(collier, coal, 2 * recipe.InputCount + 1);
        Assert.True(Use(chamber, arena.Front), "loading was refused");
        Assert.True(Use(firebox, origin), "feeding the firebox was refused");
        var state = _world.Stations.Smithing.CokeOvens.StateAt(anchor)!;
        Assert.Equal((recipe.InputCount, 1), (state.Load, state.Fuel));

        // Struck and burnt to the end; the fire itself is the simulation's
        Assert.True(_world.Stations.Smithing.CokeOvens.Ignite(anchor));
        Assert.True(Seen(o => o.Lit && o.Load == recipe.InputCount), "the watcher never saw the oven burn");
        state.Progress = state.BatchSeconds - 0.01f;
        Assert.True(Seen(o => o.ResultId == recipe.ResultId && o.ResultCount == recipe.ResultCount && o.LiquidMl == recipe.LiquidMl),
            "the watcher never saw the coke");

        // Emptied with a bare hand
        var player = PlayerOf(collier);
        player.Inventory.Remove(coal, player.Inventory.CountFor(coal));
        Assert.True(Use(chamber, arena.Front), "collecting was refused");
        Assert.Equal(recipe.ResultCount, player.Inventory.CountFor(recipe.ResultId));
        Assert.True(Seen(o => o.ResultCount == 0), "the watcher never saw the oven emptied");

        bool Seen(Func<CokeOvenState, bool> holds)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 10)
            {
                Tick(0.05);
                if (InboxOf(watcher).Stations is not { } snapshot) continue;
                var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
                try
                {
                    mirror.GetChunkManager().Headless = true;
                    using var reader = new PacketReader(snapshot);
                    Assert.Equal(NetMessage.StationState, reader.Message);
                    mirror.ClientMirror.ApplyNetworkStations(reader);
                    if (mirror.Stations.Smithing.CokeOvens.StateAt(anchor) is { } oven && holds(oven)) return true;
                }
                finally
                {
                    mirror.SaveAndDispose();
                }
            }
            return false;
        }
    }

    [Fact]
    public void ARemotePlayersSecondInputBesideTheAnvilsStackReachesEveryClient()
    {
        using var smith = Connect("Smith");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(smith.Server!.Value.Spawn);
        var anvil = ContentRegistry.RequireBlock("anvil");
        var recipe = ContentRegistry.WorkRecipes.First(r => r.ExtraId != 0 && r.Station == anvil.WorkStation!.Recipes);
        SetCell(arena.Front, anvil.Id);
        var stations = _world.Stations.Smithing.WorkStations;
        stations.Ensure(arena.Front, anvil.Id);
        for (var i = 0; i < recipe.InputCount; i++)
            Assert.True(stations.TryStack(arena.Front, recipe.TakenId));

        GrantAsSurvival(smith, recipe.ExtraId, 1);
        var aim = Vector3.Normalize(arena.Front + new Vector3(0.5f, 0.9f, 0.5f) - arena.Eye);
        Assert.True(AwaitResult(smith, SendWorld(smith, WorldIntent.Use(arena.Eye, aim, arena.Front))),
            "laying the second input was refused");
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        Assert.Equal((recipe.ExtraId, 1), (stations.StateAt(key.Item1, key.Item2, key.Item3)!.ExtraId,
            stations.StateAt(key.Item1, key.Item2, key.Item3)!.ExtraCount));

        var inbox = InboxOf(watcher);
        bool Mirrored()
        {
            if (inbox.Stations is not { } snapshot) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(snapshot);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Smithing.WorkStations.StateAt(key.Item1, key.Item2, key.Item3) is { } state
                       && state.ExtraId == recipe.ExtraId && state.ExtraCount == 1 && state.InputCount == recipe.InputCount;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        var sw = Stopwatch.StartNew();
        while (!Mirrored() && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Mirrored(), "the watcher never got the anvil's second input");
    }

    [Fact]
    public void ARemotePlayersWrenchPointsAPipeSideAtAStationPortForEveryClient()
    {
        using var fitter = Connect("Fitter");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(fitter.Server!.Value.Spawn);
        // A pipe at eye height ahead with a campfire east of it
        SetCell(arena.Front, ContentRegistry.RequireBlock("item_pipe").Id);
        SetCell(arena.Front + Vector3.UnitX, ContentRegistry.RequireBlock("branch_pile").Id);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        const int east = 3;
        var port = StationPortCatalog.PortsOf(ContentRegistry.RequireBlock("branch_pile").Id).Count - 1;

        GrantAsSurvival(fitter, ContentRegistry.RequireItem("wrench").Id, 1);
        Assert.True(AwaitResult(fitter, SendWorld(fitter,
            WorldIntent.SideConfig(arena.Eye, arena.AimAtFront, arena.Front, east, SideRole.Input, connected: true, port))));
        Assert.Equal(port, _world.Stations.Pipes.Ports.PortOf(key, east));

        var inbox = InboxOf(watcher);
        bool Mirrored()
        {
            if (inbox.Stations is not { } stations) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Pipes.Ports.PortOf(key, east) == port;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        var sw = Stopwatch.StartNew();
        while (!Mirrored() && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Mirrored(), "the watcher never got the pipe side's port");
    }

    [Fact]
    public void ARemotePlayersWrenchSetsAPipesRoleAndCutsASideForEveryClient()
    {
        using var fitter = Connect("Fitter");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(fitter.Server!.Value.Spawn);
        SetCell(arena.Front, ContentRegistry.RequireBlock("item_pipe").Id);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        const int west = 2, east = 3;

        // Bare-handed the change is refused
        Assert.False(AwaitResult(fitter, SendWorld(fitter,
            WorldIntent.SideConfig(arena.Eye, arena.AimAtFront, arena.Front, east, SideRole.Input, connected: true))));
        Assert.Equal(SideRole.Output, _world.Stations.Pipes.Ports.RoleOf(key, east));

        GrantAsSurvival(fitter, ContentRegistry.RequireItem("wrench").Id, 1);
        Assert.True(AwaitResult(fitter, SendWorld(fitter,
            WorldIntent.SideConfig(arena.Eye, arena.AimAtFront, arena.Front, east, SideRole.Input, connected: true))));
        Assert.True(AwaitResult(fitter, SendWorld(fitter,
            WorldIntent.SideConfig(arena.Eye, arena.AimAtFront, arena.Front, west, SideRole.Output, connected: false))));
        Assert.Equal(SideRole.Input, _world.Stations.Pipes.Ports.RoleOf(key, east));
        Assert.True(_world.GetChunkManager().TryGetCell(key.Item1, key.Item2, key.Item3, out _, out var state));
        Assert.True(PipeShape.IsOff(state, west));

        // The watcher's mirror shows the role (station snapshot) and the cut side (a cell change)
        var inbox = InboxOf(watcher);
        bool Mirrored()
        {
            if (inbox.Stations is not { } stations) return false;
            var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            try
            {
                mirror.GetChunkManager().Headless = true;
                using var reader = new PacketReader(stations);
                Assert.Equal(NetMessage.StationState, reader.Message);
                mirror.ClientMirror.ApplyNetworkStations(reader);
                return mirror.Stations.Pipes.Ports.RoleOf(key, east) == SideRole.Input;
            }
            finally
            {
                mirror.SaveAndDispose();
            }
        }
        bool Cut() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == key && PipeShape.IsOff(c.State, west));
        var sw = Stopwatch.StartNew();
        while (!(Mirrored() && Cut()) && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Mirrored(), "the watcher never got the pipe's role");
        Assert.True(Cut(), "the watcher never saw the side cut");
    }

    [Fact]
    public void ARemotePlayersWrenchSetsAFluidPipeToPullAndEveryClientSeesTheWaterPouredOut()
    {
        using var fitter = Connect("Plumber");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(fitter.Server!.Value.Spawn);
        var water = ContentRegistry.RequireBlock("water").Id;
        // A water source west of a fluid pipe at eye height, and an outlet east of it over air
        SetCell(arena.Front - Vector3.UnitX, water, VoxelEngine.Simulation.Fluids.FluidState.Source);
        SetCell(arena.Front, ContentRegistry.RequireBlock("fluid_pipe").Id);
        SetCell(arena.Front + Vector3.UnitX, ContentRegistry.RequireBlock("fluid_outlet").Id);
        SetCell(arena.Front + Vector3.UnitX - Vector3.UnitY, 0);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        var below = (key.Item1 + 1, key.Item2 - 1, key.Item3);
        const int west = 2;

        GrantAsSurvival(fitter, ContentRegistry.RequireItem("wrench").Id, 1);
        Assert.True(AwaitResult(fitter, SendWorld(fitter,
            WorldIntent.SideConfig(arena.Eye, arena.AimAtFront, arena.Front, west, SideRole.Input, connected: true))));
        Assert.Equal(SideRole.Input, _world.Stations.FluidPipes.Ports.RoleOf(key, west));

        var inbox = InboxOf(watcher);
        bool Poured() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == below && c.Id == water);
        var sw = Stopwatch.StartNew();
        while (!Poured() && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Poured(), "the watcher never saw the water poured out under the outlet");
    }

    [Fact]
    public void ARemotePlayersOilBucketPoursOilOnTheServerThatTheOtherClientSees()
    {
        using var pourer = Connect("Driller");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(pourer.Server!.Value.Spawn);
        var oilBucket = ContentRegistry.RequireItem("oil_bucket");
        GrantAsSurvival(pourer, oilBucket.Id, 1);

        Assert.True(AwaitResult(pourer, SendWorld(pourer,
            WorldIntent.Use(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead))), "the pour was refused");
        var poured = arena.FloorAhead + Vector3.UnitY;
        Assert.Equal(oilBucket.UseFluidId, CellAt(poured).Id);
        Assert.Equal(oilBucket.UseResultId, PlayerOf(pourer).Inventory.SelectedBlockId);

        var inbox = InboxOf(watcher);
        var key = ((int)poured.X, (int)poured.Y, (int)poured.Z);
        bool Seen() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == key && c.Id == oilBucket.UseFluidId);
        var sw = Stopwatch.StartNew();
        while (!Seen() && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Seen(), "the watcher never saw the poured oil");
    }

    // Ticks until the network keyed at the cell turns, or a few seconds have passed
    private bool TickUntilTurning((int X, int Y, int Z) cell)
    {
        var sw = Stopwatch.StartNew();
        while (_world.Stations.Power.SpeedAt(cell) <= 0f && sw.Elapsed.TotalSeconds < 5) Tick(0.05);
        return _world.Stations.Power.SpeedAt(cell) > 0f;
    }

    [Fact]
    public void AMalformedFrameDropsItsSenderAndTheServerKeepsServing()
    {
        // A one-byte ClientHello: the version read runs off the end of the payload
        using var raw = new TcpClient();
        raw.Connect("127.0.0.1", _server.BoundPort);
        var stream = raw.GetStream();
        var frame = new byte[5];
        BinaryPrimitives.WriteInt32LittleEndian(frame, 1);
        frame[4] = (byte)NetMessage.ClientHello;
        stream.Write(frame);
        stream.Flush();

        // Pump until the server has handled the frame and closed the socket (a readable socket
        // with nothing buffered is a closed one), bounded so a hang fails instead of blocking
        var sw = Stopwatch.StartNew();
        while (!raw.Client.Poll(0, SelectMode.SelectRead) && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }

        // The bad peer was closed: its read ends instead of blocking
        stream.ReadTimeout = 2000;
        int read;
        try
        {
            read = stream.Read(new byte[16]);
        }
        catch (System.IO.IOException e) when (e.InnerException is SocketException { SocketErrorCode: not SocketError.TimedOut })
        {
            read = 0; // a reset is a close too
        }
        Assert.Equal(0, read);

        using var good = Connect("Tester");
        Assert.Equal(1, _server.ClientCount);
    }

    [Fact]
    public void AMovingPlayerBecomesAStreamingFocusAndALaterJoinerStillSpawnsAtTheWorldSpawn()
    {
        using var first = Connect("First");
        var spawn = first.Server!.Value.Spawn;
        var camera = _world.Camera.Position;

        // The first player moves two chunks off. It flies (noclip), so the move is never judged
        // against whatever terrain stands beside the spawn, and the speed cap only paces it.
        _server.Operators.Add("First");
        PumpFor(0.1);
        var moved = spawn + new Vector3(2f * Chunk.Size, 0f, 0f);
        var movedChunk = (moved / Chunk.Size).Floor();
        Assert.NotEqual((spawn / Chunk.Size).Floor(), movedChunk);

        var sw = Stopwatch.StartNew();
        while (PlayerOf(first).Position != moved && sw.Elapsed.TotalSeconds < 15)
        {
            SendState(first, moved, NetPlayerFlags.Creative | NetPlayerFlags.Flying);
            Tick(0.05);
        }
        Assert.Equal(moved, PlayerOf(first).Position);

        for (var i = 0; i < 5; i++)
            Tick(0.05);

        // Chunks now stream around the player alone, while the server camera stays put: it is the
        // focus only while nobody is online. (The spawn search may still settle the camera
        // vertically, so only its horizontal position is compared.)
        Assert.Equal(new[] { movedChunk }, _world.Streaming.Focus.Chunks);
        Assert.Equal(camera.X, _world.Camera.Position.X);
        Assert.Equal(camera.Z, _world.Camera.Position.Z);

        using var second = Connect("Second");
        Assert.Equal(spawn, second.Server!.Value.Spawn);
    }

    [Fact]
    public void AClientGetsTheOutermostRingOnceTheServerHasMadeItsTile()
    {
        using var client = Connect("Tester");
        while (client.Inbound.TryDequeue(out _)) { }
        const int level = LodRegion.DistantLevel;
        // Far from everyone, so the server's own threads never make this one
        const int rx = 5000;
        var transfer = new LodRegionTransferReader(client.Send);
        LodMeshData? region = null;
        var changed = false;

        void Request(int nonce)
        {
            using var writer = new PacketWriter(NetMessage.LodRegionRequest);
            writer.Write(level);
            writer.Write(rx);
            writer.Write(0);
            writer.Write(nonce);
            client.Send(writer.ToArray());
        }

        void PumpUntil(Func<bool> done)
        {
            var sw = Stopwatch.StartNew();
            while (!done() && sw.Elapsed.TotalSeconds < 30)
            {
                _server.Pump(0.01);
                _world.Streaming.Lod.Update(_world.GetChunkManager());
                Thread.Sleep(5);
                while (client.Inbound.TryDequeue(out var payload))
                {
                    using var reader = new PacketReader(payload);
                    var message = reader.Message;
                    if (message == NetMessage.LodRegionInvalidate)
                        changed |= reader.ReadInt() == level && reader.ReadInt() == rx;
                    else region = transfer.Accept(message, reader) ?? region;
                }
            }
        }

        Request(1);
        PumpUntil(() => transfer.Refused > 0);
        Assert.Equal(1, transfer.Refused);

        var stone = LodChunkCells.FromBlocks(ChunkBlocks.Uniform(LodTestRegions.Id("stone")));
        var tile = new DistantTile.Builder(rx, 0);
        for (var i = 0; i < DistantTile.Columns * DistantTile.Columns; i++) tile.Add(new LodColumnRecord(0, 0, 0, [stone]));
        _world.Streaming.Lod.Tiles.Put(tile.Build());
        PumpUntil(() => changed);
        Assert.True(changed, "the client never heard of the finished tile");
        Request(2);
        PumpUntil(() => region != null);

        Assert.NotNull(region);
        Assert.Equal((level, rx, 0), (region.Level, region.X, region.Z));
        Assert.NotEmpty(region.Vertices);
    }

    [Fact]
    public void LodRequestsAreBuiltOneAtATimeAndARepeatOnce()
    {
        using var client = Connect("Tester");
        while (client.Inbound.TryDequeue(out _)) { }

        const int distinct = 6;
        // Recorded up front, so every request builds instead of waiting for the scanner
        for (var rx = 0; rx < distinct; rx++)
            LodTestRegions.RecordStoneRegion(_world.Streaming.Lod.Cells, 0, rx, 0);
        void Request(int rx)
        {
            using var writer = new PacketWriter(NetMessage.LodRegionRequest);
            writer.Write(0);
            writer.Write(rx);
            writer.Write(0);
            writer.Write(rx + 1);
            client.Send(writer.ToArray());
        }

        // Region 0 asked three times while it is still queued
        Request(0);
        Request(0);
        for (var rx = 1; rx < distinct; rx++)
            Request(rx);
        Request(0);
        Thread.Sleep(300);

        var received = new List<int>();
        var transfer = new LodRegionTransferReader(client.Send);
        void Drain()
        {
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                var answer = transfer.Accept(reader.Message, reader);
                if (answer != null) received.Add(answer.X);
            }
        }

        _server.Pump(0.01);
        Thread.Sleep(200);
        Drain();
        Assert.True(received.Count <= 1, $"{received.Count} regions sent by one Pump");

        var sw = Stopwatch.StartNew();
        while (received.Count < distinct && sw.Elapsed.TotalSeconds < 60)
        {
            _server.Pump(0.01);
            Thread.Sleep(20);
            Drain();
        }
        PumpFor(0.2);
        Drain();

        Assert.Equal(distinct, received.Count);
        Assert.Single(received, rx => rx == 0);
    }

    [Fact]
    public void ABreakWithoutTheToolTheBlockNeedsIsRefusedAndTheBlockRestored()
    {
        using var client = Connect("Miner");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        SetCell(arena.Front, Stone);
        Assert.False(Mining.CanMine(Stone, null));

        // Bare-handed, however long the mining took
        var start = SendWorld(client, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, start));
        for (var i = 0; i < 20; i++)
            Tick(0.5);
        var complete = SendWorld(client, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.False(AwaitResult(client, complete));

        // The stone stands, and the client was told so for that very intent
        Assert.Equal(Stone, CellAt(arena.Front).Id);
        Assert.Contains(InboxOf(client).Corrections,
            c => c.Seq == complete && c.Cell.X == (int)arena.Front.X && c.Cell.Y == (int)arena.Front.Y
                 && c.Cell.Z == (int)arena.Front.Z && c.Cell.Id == Stone);
    }

    [Fact]
    public void BreakingFasterThanTheHitsAllowIsRefusedAndAtPaceBreaks()
    {
        using var client = Connect("Miner");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        SetCell(arena.Front, Dirt);
        var required = BareHandSeconds(Dirt);
        Assert.True(required > NetworkConfig.NetBreakSlackSeconds, "dirt must take several hits");

        // Start and completion together: far fewer hits than the hardness needs
        SendWorld(client, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        var hurried = SendWorld(client, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.False(AwaitResult(client, hurried));
        Assert.Equal(Dirt, CellAt(arena.Front).Id);

        // The same break after the time its hits take goes through
        var start = SendWorld(client, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, start));
        for (var waited = 0.0; waited < required + 0.05; waited += 0.25)
            Tick(0.25);
        var complete = SendWorld(client, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, complete));
        Assert.Equal(0, CellAt(arena.Front).Id);
    }

    [Fact]
    public void ABreakReachesEveryClientMarkedAsOneAndAPlainEditDoesNot()
    {
        using var miner = Connect("Miner");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(miner.Server!.Value.Spawn);
        SetCell(arena.Front, Dirt);
        Tick(0.1);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);

        Assert.True(AwaitResult(miner, SendWorld(miner, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front))));
        for (var waited = 0.0; waited < BareHandSeconds(Dirt) + 0.05; waited += 0.25)
            Tick(0.25);
        Assert.True(AwaitResult(miner, SendWorld(miner, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front))));

        var inbox = InboxOf(watcher);
        bool Seen() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == key && c.Id == BlockType.Air);
        var sw = Stopwatch.StartNew();
        while (!Seen() && sw.Elapsed.TotalSeconds < 15) Tick(1.0 / 30);
        // The cell was set and dug on one journal: only its going is a break
        Assert.All(inbox.Broadcast.Where(c => (c.X, c.Y, c.Z) == key), c => Assert.Equal(c.Id == BlockType.Air, c.Broken));
        Assert.True(Seen());
    }

    [Fact]
    public void ABronzeAxeDigsSandAtTheBareHandsPaceAndAnEarlierBreakIsRefused()
    {
        using var client = Connect("Digger");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var axe = ContentRegistry.RequireItem("bronze_axe");
        var sand = ContentRegistry.RequireBlock("sand").Id;
        GrantAsSurvival(client, axe.Id, 1);
        Assert.Equal(axe.Id, PlayerOf(client).Inventory.SelectedBlockId);
        SetCell(arena.Front, sand);

        // The axe is no tool for sand: its own blow would break it at once, the client's loop counts the hand's hits
        var required = BareHandSeconds(sand);
        Assert.Equal(required, BreakProgress.RequiredSeconds(Mining.HardnessOf(sand, 0), Mining.BlockDamage(axe, sand),
            Mining.BlockHitGapSeconds(axe, sand, 1f)), 5);
        Assert.True(required > 3 * NetworkConfig.NetBreakSlackSeconds, "sand must take several hand hits");

        // A completion well short of the hand's time is refused, though the axe's own numbers would allow it
        var start = SendWorld(client, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, start));
        var hurried = SendWorld(client, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.False(AwaitResult(client, hurried));
        Assert.Equal(sand, CellAt(arena.Front).Id);

        // At the hand's pace it breaks
        start = SendWorld(client, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, start));
        for (var waited = 0.0; waited < required + 0.05; waited += 0.25)
            Tick(0.25);
        var complete = SendWorld(client, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, complete));
        Assert.Equal(0, CellAt(arena.Front).Id);
    }

    [Fact]
    public void GlovesShortenAHandBreakOnTheServerByTheNumbersItsClientCounts()
    {
        using var client = Connect("Digger");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var planks = ContentRegistry.RequireBlock("oak_planks").Id;
        Assert.True(Mining.CanMine(planks, null));
        SetCell(arena.Front, planks);
        var player = PlayerOf(client);
        var gloves = ContentRegistry.RequireItem("magmasteel_gloves").Id;
        Assert.True(player.Inventory.Add(gloves));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(e => e.ItemId == gloves).InstanceId));

        // What the client's loop counts with the same worn gloves: quicker than the bare hand by more than the slack
        var gloved = BreakProgress.RequiredSeconds(Mining.HardnessOf(planks, 0),
            Mining.BlockDamage(null, planks, player.Inventory.Equipment.HandBlockBonus), Mining.BlockHitGapSeconds(null));
        Assert.True(gloved + 2 * NetworkConfig.NetBreakSlackSeconds < BareHandSeconds(planks),
            "the gloves should take a hit off the planks");

        // A completion at the gloved time, well short of the bare hand's, breaks the planks on the server
        var start = SendWorld(client, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, start));
        for (var waited = 0.0; waited < gloved + 0.02; waited += 0.02)
            Tick(0.02);
        var complete = SendWorld(client, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, complete), "the server refused a break its client timed with the gloves");
        Assert.Equal(0, CellAt(arena.Front).Id);
    }

    [Fact]
    public void AGlovedBareFistHitsHarderOnTheServerAndItsBurnReachesTheClient()
    {
        using var client = Connect("Brawler");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var player = PlayerOf(client);
        var gloves = ContentRegistry.RequireItem("magmasteel_gloves").Id;
        Assert.True(player.Inventory.Add(gloves));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(e => e.ItemId == gloves).InstanceId));
        var fists = player.Inventory.Equipment.BareFists;
        Assert.NotNull(fists);
        var factor = player.Inventory.Equipment.Stats.DamageFactor;
        var burning = StatusEffectRegistry.Require("burning");
        // A fresh goblin at the front each round, punched before it can wander off the aim (the brawler, whom it may have
        // hit and shoved, healed and put back, and the main hand emptied of the loot the slain ones dropped), until a blow
        // sets one alight (a chance per blow)
        var landed = 0;
        Goblin? lit = null;
        for (var i = 0; i < 80 && lit == null; i++)
        {
            player.Status.Restore(player.Status.Max);
            player.Teleport(arena.Eye);
            player.Inventory.ClearSlot(player.Inventory.SelectedIndex);
            Assert.NotNull(player.Inventory.Equipment.BareFists);
            Assert.True(_world.Director.SpawnEntity("goblin", arena.Front with { Y = arena.Y }));
            var goblin = _world.Populations.Goblins.Last(g => !g.IsDying && !g.IsDead);
            var aim = Vector3.Normalize((goblin.AimPointFrom(arena.Eye) ?? goblin.Position) - arena.Eye);
            var hits = goblin.HitsTaken;
            Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.AttackWith(arena.Eye, aim, NetAttackKind.Punch))));
            if (goblin.HitsTaken != hits)
            {
                // A champion's armor takes its share of both (Mob.ScaleDamage)
                landed++;
                Assert.Equal(goblin.ScaleDamage(Combat.PunchDamage(null, factor, fists), arena.Eye), goblin.LastHitDamage);
                Assert.True(goblin.LastHitDamage > goblin.ScaleDamage(Combat.PunchDamage(null, factor), arena.Eye),
                    "the gloves added nothing to the punch");
            }
            if (goblin.Effects.IsActive(burning)) lit = goblin;
            else goblin.Slay();
            Tick(Mining.PunchGapSeconds(null, 1f) + 0.05);
        }
        Assert.True(lit != null, $"none of {landed} gloved punches set a goblin alight");
        Assert.True(landed > 0);

        // The client sees the burn on the goblin the server lit
        WaitForEntities(InboxOf(client), entities =>
            entities.Exists(e => e.Kind == NetEntityKind.Goblin && (e.Effects & burning.Bit) != 0));
    }

    [Fact]
    public void StartingAMealShowsTheChargeToWatchersWithoutSpendingFood()
    {
        using var eater = Connect("Eater");
        using var watcher = Connect("Watcher");
        var spawn = eater.Server!.Value.Spawn;
        var bread = ContentRegistry.RequireItem("bread");
        var inventory = PlayerOf(eater).Inventory;
        Assert.True(inventory.Add(bread.Id, 1, autoEquip: false));
        Assert.True(inventory.PickBlock(bread.Id));
        var before = inventory.CountFor(bread.Id);
        var inbox = InboxOf(watcher);
        var start = SendWorld(eater, WorldIntent.UseCharge(spawn, -Vector3.UnitZ, offhand: false));
        Assert.True(AwaitResult(eater, start));
        bool Seen() => inbox.ListedActions.TryGetValue("Eater", out var action) && action == NetPlayerAction.UseCharge;
        var sw = Stopwatch.StartNew();
        while (!Seen() && sw.Elapsed.TotalSeconds < 10) Tick(0.05);
        Assert.True(Seen());
        Assert.Equal(before, inventory.CountFor(bread.Id));
    }

    [Fact]
    public void ABreakSwingsOnForTheWatchersFromItsStartUntilItCompletes()
    {
        using var miner = Connect("Miner");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(miner.Server!.Value.Spawn);
        SetCell(arena.Front, Dirt);
        var inbox = InboxOf(watcher);
        bool Listed(NetPlayerAction action) =>
            inbox.ListedActions.TryGetValue("Miner", out var listed) && listed == action;

        var start = SendWorld(miner, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(miner, start));
        Assert.Equal(NetPlayerAction.MineStart, PlayerOf(miner).LastAction);
        var sw = Stopwatch.StartNew();
        while (!Listed(NetPlayerAction.MineStart) && sw.Elapsed.TotalSeconds < 10) Tick(0.05);
        Assert.True(Listed(NetPlayerAction.MineStart), "the watcher never saw the break begin");

        for (var waited = 0.0; waited < BareHandSeconds(Dirt) + 0.05; waited += 0.25) Tick(0.25);
        var complete = SendWorld(miner, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(miner, complete));
        sw.Restart();
        while (!Listed(NetPlayerAction.MineEnd) && sw.Elapsed.TotalSeconds < 10) Tick(0.05);
        Assert.True(Listed(NetPlayerAction.MineEnd), "the watcher never saw the break end");
    }

    [Fact]
    public void AnAirJumpPoofsForTheWatchersOnlyFromAPlayerWhoseGearGrantsOne()
    {
        using var jumper = Connect("Jumper");
        using var watcher = Connect("Watcher");
        var player = PlayerOf(jumper);
        var eye = player.Position;
        var inbox = InboxOf(watcher);
        bool Listed() => inbox.ListedActions.TryGetValue("Jumper", out var listed) && listed == NetPlayerAction.AirJump;

        // No boots, no air jump to show
        Assert.False(AwaitResult(jumper, SendWorld(jumper, WorldIntent.AirJump(eye, -Vector3.UnitZ))));
        Assert.NotEqual(NetPlayerAction.AirJump, player.LastAction);

        var boots = ContentRegistry.RequireItem("cloud_boots").Id;
        Assert.True(player.Inventory.Add(boots));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(e => e.ItemId == boots).InstanceId));
        Assert.True(AwaitResult(jumper, SendWorld(jumper, WorldIntent.AirJump(eye, -Vector3.UnitZ))));
        Assert.Equal(NetPlayerAction.AirJump, player.LastAction);
        var sw = Stopwatch.StartNew();
        while (!Listed() && sw.Elapsed.TotalSeconds < 10) Tick(0.05);
        Assert.True(Listed(), "the watcher never saw the air jump");
    }

    [Fact]
    public void AWornHealthRegenRingHealsMidFightOnTheServerAndItsClientShowsTheSamePool()
    {
        using var mender = Connect("Mender");
        using var bare = Connect("Bare");
        var player = PlayerOf(mender);
        var control = PlayerOf(bare);
        foreach (var p in new[] { player, control })
        {
            p.Creative = false;
            p.Flying = false;
        }
        var inbox = InboxOf(mender);

        // Wearing the crafted heart ring: the client's mirrored equipment sizes the same pool the server keeps
        var heart = ContentRegistry.RequireItem("ring_of_the_heart").Id;
        Assert.True(player.Inventory.Add(heart));
        var instance = player.Inventory.GearEntries().Last(e => e.ItemId == heart).InstanceId;
        SendIntent(mender, InventoryIntent.EquipGear(GearConfig.ArmorSlotCount, instance));
        // The snapshot the ring came in with may be read first
        var mirror = AwaitInventory(mender);
        if (!mirror.Equipment.IsEquipped(instance)) mirror = AwaitInventory(mender);
        Assert.True(mirror.Equipment.IsEquipped(instance));
        Tick(0.1);
        Assert.True(player.Status.Max > PlayerHealth.MaxHealth);
        Assert.Equal(player.Status.Max, PlayerHealth.MaxHealth + mirror.Equipment.Stats.MaxHealth);
        Assert.True(mirror.Equipment.Stats.HealthRegen > 0f);

        // Both hurt and kept in a fight (out-of-combat regeneration never starts): only the ring's wearer heals, and
        // the healing reaches its client
        player.Status.TakeDamage(40);
        control.Status.TakeDamage(40);
        var hurt = player.Status.Health;
        var controlHurt = control.Status.Health;
        var sw = Stopwatch.StartNew();
        while (player.Status.Health <= hurt && sw.Elapsed.TotalSeconds < 20)
        {
            player.Status.NoteCombat();
            control.Status.NoteCombat();
            Tick(0.25);
        }
        Assert.True(player.Status.Health > hurt, "the ring never healed its wearer mid-fight");
        Assert.Equal(controlHurt, control.Status.Health);
        sw.Restart();
        while (inbox.Health != player.Status.Health && sw.Elapsed.TotalSeconds < 5)
        {
            player.Status.NoteCombat();
            Tick(0.05);
        }
        Assert.True(inbox.Health > hurt, "the client never saw the ring's healing");
        Assert.Equal(player.Status.Health, inbox.Health);
    }

    [Fact]
    public void AGlovedClimberHangsAndClimbsUncorrectedAndTheWatcherSeesTheClimb()
    {
        using var climber = Connect("Climber");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(climber.Server!.Value.Spawn);
        var player = PlayerOf(climber);
        var inbox = InboxOf(climber);
        var watching = InboxOf(watcher);
        var chunks = _world.GetChunkManager();

        // A wall three high one cell east of the feet, across the arena
        for (var z = arena.Z - 3; z <= arena.Z + 3; z++)
        for (var y = arena.Y; y < arena.Y + 3; y++)
            SetCell(new Vector3(arena.X + 1, y, z), Dirt);
        var resting = arena.Y + 0.01f;
        var start = new Vector3(arena.X + 1 - PlayerPhysics.PlayerRadius - 0.01f, resting + Camera.EyeHeight, arena.Eye.Z);
        Assert.True(LedgeRules.TryGrab(start with { Y = arena.Y + 3.1f }, Vector3.UnitX, 0f, chunks, out var grip));

        var dt = (float)NetworkConfig.NetPlayerStateSeconds;
        var ack = 0;
        void Send(Vector3 eye, NetPlayerFlags flags, byte ledge)
        {
            SendState(climber, eye, flags, ack, ledge);
            Tick(dt);
        }
        void Settle(Vector3 eye)
        {
            var sw = Stopwatch.StartNew();
            while (player.Position != eye && sw.Elapsed.TotalSeconds < 15) Tick(dt);
            Assert.Equal(eye, player.Position);
        }

        // A jump up the wall's face to the hang height, then a hang far past the hover grace
        void JumpAndHang(byte hold)
        {
            Send(start, NetPlayerFlags.None, 0);
            Settle(start);
            for (var t = dt; ; t += dt)
            {
                var feet = resting + PlayerPhysics.JumpSpeed * t - 0.5f * PlayerPhysics.Gravity * t * t;
                if (feet + Camera.EyeHeight >= grip.HangEye.Y) break;
                Send(start with { Y = feet + Camera.EyeHeight }, NetPlayerFlags.Airborne, 0);
            }
            for (var t = 0f; t < 3f * NetworkConfig.NetHoverGraceSeconds; t += dt)
                Send(grip.HangEye, NetPlayerFlags.Airborne, hold);
        }

        // Bare-handed the claim is a hover, and the server pulls the body down
        JumpAndHang(LedgeClimb.ToWire(true, 0f, grip.WallYaw));
        Assert.NotEmpty(inbox.PlayerCorrections);
        Assert.False(player.LedgeClaimed);

        var gloves = ContentRegistry.RequireItem("grippy_gloves").Id;
        Assert.True(player.Inventory.Add(gloves));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(e => e.ItemId == gloves).InstanceId));
        // Ack the newest correction, as the client would, until the server takes states again
        var acking = Stopwatch.StartNew();
        while (player.Position != start && acking.Elapsed.TotalSeconds < 15)
        {
            ack = inbox.PlayerCorrections[^1].Seq;
            Send(start, NetPlayerFlags.None, 0);
        }
        Assert.Equal(start, player.Position);
        inbox.PlayerCorrections.Clear();

        // Gloved, the same hang stands, and no click is taken from the hanging hands
        JumpAndHang(LedgeClimb.ToWire(true, 0f, grip.WallYaw));
        Assert.True(player.HoldsLedge(chunks));
        var wallTop = new Vector3(arena.X + 1, arena.Y + 2, arena.Z);
        var aim = Vector3.Normalize(wallTop + new Vector3(0.5f) - grip.HangEye);
        Assert.False(AwaitResult(climber, SendWorld(climber, WorldIntent.BreakStart(grip.HangEye, aim, wallTop))));

        // The climb over the top, watched halfway
        var sawClimb = false;
        for (var p = 0f; p < 1f; p += LedgeConfig.ClimbSpeed / LedgeGrip.PathLength * dt)
        {
            Send(grip.EyeAt(p), NetPlayerFlags.Airborne, LedgeClimb.ToWire(true, p, grip.WallYaw));
            // The watcher sees the progress and the wall it is made on
            sawClimb |= watching.ListedLedge.TryGetValue("Climber", out var seen) && LedgeClimb.FromWire(seen) is { } held
                        && held.Progress > 0.2f && PlayerModel.WrapDegrees(held.WallYaw - grip.WallYaw) == 0f;
        }
        Send(grip.StandEye, NetPlayerFlags.None, 0);
        Settle(grip.StandEye);
        Assert.Empty(inbox.PlayerCorrections);
        Assert.True(sawClimb, "the watcher never saw the climb");
        var sw = Stopwatch.StartNew();
        while ((!watching.ListedLedge.TryGetValue("Climber", out var after) || after != 0) && sw.Elapsed.TotalSeconds < 10)
            Tick(dt);
        Assert.Equal(0, watching.ListedLedge["Climber"]);

        // Standing on top the hands are free again
        Assert.False(player.LedgeClaimed);
        var below = Vector3.Normalize(wallTop + new Vector3(0.5f) - grip.StandEye);
        Assert.True(AwaitResult(climber, SendWorld(climber, WorldIntent.BreakStart(grip.StandEye, below, wallTop))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ANaturalStickPileGoesOutAsTheServerHoldsItAndBreaksIntoTheSticksEveryoneSees(byte natural)
    {
        using var gatherer = Connect("Gatherer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(gatherer.Server!.Value.Spawn);
        var pile = ContentRegistry.RequireBlock("branch_pile");
        var branch = ContentRegistry.RequireItem("branch").Id;
        // The cell as worldgen lays it (StickGenerator): bare for a lone stick, its count for a pair
        SetCell(arena.Front, pile.Id, natural);
        DrainAll();

        // The count is the state's alone, so the cell travels unchanged and a client under any seed reads the server's
        var front = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        var sent = WireCellState.Resolve(front.Item1, front.Item2, front.Item3, pile.Id, natural);
        Assert.Equal(natural, sent);
        var sticks = BranchPileGenerator.CountWithState(sent, pile.StackMax);
        Assert.Equal(StickGeneratorCount(natural), sticks);

        var aim = Vector3.Normalize(arena.Front + new Vector3(0.5f, 0.1f, 0.5f) - arena.Eye);
        Assert.True(AwaitResult(gatherer, SendWorld(gatherer, WorldIntent.BreakStart(arena.Eye, aim, arena.Front))));
        for (var waited = 0.0; waited < BareHandSeconds(pile.Id) + 0.05; waited += 0.25)
            Tick(0.25);
        Assert.True(AwaitResult(gatherer, SendWorld(gatherer, WorldIntent.BreakComplete(arena.Eye, aim, arena.Front))));

        // Everyone sees the pile go, and the gatherer's own client hears of exactly the sticks it held
        var sw = Stopwatch.StartNew();
        while ((InboxOf(gatherer).Inventory == null || InboxOf(gatherer).Mirror().CountFor(branch) < sticks)
               && sw.Elapsed.TotalSeconds < 15)
            Tick(1.0 / 30);
        Assert.Equal(sticks, PlayerOf(gatherer).Inventory.CountFor(branch));
        Assert.Equal(sticks, InboxOf(gatherer).Mirror().CountFor(branch));
        Assert.Equal(0, CellAt(arena.Front).Id);
        Assert.Contains(InboxOf(watcher).Broadcast, c => c.X == front.Item1 && c.Y == front.Item2
            && c.Z == front.Item3 && c.Id == 0);
    }

    /// <summary>The sticks a natural pile written with <paramref name="state"/> stands for: a pair writes its count,
    /// a lone stick nothing.</summary>
    private static int StickGeneratorCount(byte state) => state == 0 ? 1 : state;

    // A shaft over the arena, clear to the anchor block high over the feet; returns the anchor's bite point
    private Vector3 GrappleShaft(Arena arena, int height)
    {
        var chunks = _world.GetChunkManager();
        TickUntil(() =>
        {
            for (var y = arena.Y; y <= arena.Y + height; y++)
                if (!chunks.TryGetCell(arena.X, y, arena.Z, out _, out _)) return false;
            return true;
        }, "the shaft's chunks to load", 60);
        for (var x = arena.X - 1; x <= arena.X + 1; x++)
        for (var z = arena.Z - 1; z <= arena.Z + 1; z++)
        for (var y = arena.Y; y < arena.Y + height; y++)
            SetCell(new Vector3(x, y, z), BlockType.Air);
        SetCell(new Vector3(arena.X, arena.Y + height, arena.Z), Stone);
        return new Vector3(arena.X + 0.5f, arena.Y + height + GrappleConfig.BiteDepthBlocks, arena.Z + 0.5f);
    }

    private static void WearHook(ServerPlayer player)
    {
        var hook = ContentRegistry.RequireItem("grappling_hook").Id;
        Assert.True(player.Inventory.Add(hook));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(e => e.ItemId == hook).InstanceId));
        Assert.NotNull(player.Inventory.Equipment.Grapple);
    }

    [Fact]
    public void AHookedPlayerReelsUpAndHangsUncorrectedAndTheWatcherSeesTheHook()
    {
        using var climber = Connect("Climber");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(climber.Server!.Value.Spawn);
        var anchor = GrappleShaft(arena, 12);
        var player = PlayerOf(climber);
        var inbox = InboxOf(climber);
        var watching = InboxOf(watcher);
        WearHook(player);
        var dt = (float)NetworkConfig.NetPlayerStateSeconds;
        var start = new Vector3(arena.X + 0.5f, arena.Y + 0.01f + Camera.EyeHeight, arena.Z + 0.5f);
        void Send(Vector3 eye, GrappleLook hook)
        {
            SendState(climber, eye, NetPlayerFlags.Airborne, grapple: hook);
            Tick(dt);
        }
        TickUntil(() =>
        {
            SendState(climber, start, NetPlayerFlags.None);
            Tick(dt);
            return player.Position == start;
        }, "the climber to stand at the shaft's foot");

        // The throw flies up, bites, and the reel pulls the body far higher than any jump, faster than any climb
        var rope = Vector3.Distance(GrappleRules.Hand(start), anchor);
        Send(start, new GrappleLook(GrappleState.Flying, GrappleRules.Hand(start) + Vector3.UnitY * 4f, 0f));
        var eye = start;
        var top = GrappleRules.EyePivot(anchor) - new Vector3(0f, GrappleConfig.MinRopeBlocks, 0f);
        var sawHook = false;
        while (eye.Y < top.Y)
        {
            eye = eye with { Y = MathF.Min(top.Y, eye.Y + 18f * dt) };
            rope = MathF.Max(GrappleConfig.MinRopeBlocks, Vector3.Distance(GrappleRules.Hand(eye), anchor));
            Send(eye, new GrappleLook(GrappleState.Attached, anchor, rope));
            sawHook |= watching.ListedGrapple.TryGetValue("Climber", out var seen) && seen.State == GrappleState.Attached
                       && Vector3.Distance(seen.Point, anchor) < 1e-3f;
        }
        // Then it hangs there far past the hover grace
        for (var t = 0f; t < 3f * NetworkConfig.NetHoverGraceSeconds; t += dt)
            Send(top, new GrappleLook(GrappleState.Attached, anchor, rope));
        Assert.Empty(inbox.PlayerCorrections);
        Assert.Equal(0, inbox.GrappleRefusals);
        Assert.Equal(top, player.Position);
        Assert.True(sawHook, "the watcher never saw the hook hold");

        // Let go, it falls back down the shaft, and the watcher sees the hook go
        for (var t = 0f; t < 0.5f; t += dt)
            Send(top with { Y = top.Y - 0.5f * PlayerPhysics.Gravity * t * t }, new GrappleLook(GrappleState.Returning, anchor, 0f));
        Assert.Empty(inbox.PlayerCorrections);
        TickUntil(() => watching.ListedGrapple.TryGetValue("Climber", out var after) && after.State != GrappleState.Attached,
            "the watcher to see the hook let go");
    }

    [Fact]
    public void AHookIsRefusedWithoutOneWornOutOfReachOrInAir()
    {
        using var climber = Connect("Climber");
        var arena = PrepareArena(climber.Server!.Value.Spawn);
        var anchor = GrappleShaft(arena, 12);
        var player = PlayerOf(climber);
        var inbox = InboxOf(climber);
        var eye = new Vector3(arena.X + 0.5f, arena.Y + 0.01f + Camera.EyeHeight, arena.Z + 0.5f);
        var dt = (float)NetworkConfig.NetPlayerStateSeconds;
        void Report(GrappleLook hook)
        {
            var before = inbox.GrappleRefusals;
            SendState(climber, eye, NetPlayerFlags.None, grapple: hook);
            TickUntil(() => inbox.GrappleRefusals > before || player.Grapple.Look == hook, "the hook's verdict");
            Tick(dt);
        }
        TickUntil(() =>
        {
            SendState(climber, eye, NetPlayerFlags.None);
            Tick(dt);
            return player.Position == eye;
        }, "the climber to stand");
        var rope = Vector3.Distance(GrappleRules.Hand(eye), anchor);

        // Bare-handed nothing holds
        Report(new GrappleLook(GrappleState.Attached, anchor, rope));
        Assert.Equal(1, inbox.GrappleRefusals);
        Assert.Null(player.Grapple.Anchor);

        WearHook(player);
        // A hook in thin air, and one past the reach, are refused too
        Report(new GrappleLook(GrappleState.Attached, anchor - new Vector3(0f, 2f, 0f), rope - 2f));
        Assert.Equal(2, inbox.GrappleRefusals);
        var far = new Vector3(arena.X + 40.5f, arena.Y + 3f, arena.Z + 0.5f);
        Report(new GrappleLook(GrappleState.Attached, far, 24f));
        Assert.Equal(3, inbox.GrappleRefusals);
        Assert.Null(player.Grapple.Anchor);

        // A real hold within reach stands
        Report(GrappleLook.None);
        Tick(GrappleConfig.CooldownSeconds);
        Report(new GrappleLook(GrappleState.Attached, anchor, rope));
        Assert.Equal(3, inbox.GrappleRefusals);
        Assert.Equal(anchor, player.Grapple.Anchor);
    }

    [Fact]
    public void MinedLootLandsInTheBreakersInventoryOnly()
    {
        using var breaker = Connect("Breaker");
        using var bystander = Connect("Bystander");
        var arena = PrepareArena(breaker.Server!.Value.Spawn);
        SetCell(arena.Front, Dirt);

        // The bystander flies well out of pickup range first (a few states, each within the speed
        // cap); the flight flag is what makes a ten-block climb in one state legal
        _server.Operators.Add("Bystander");
        for (var lift = 10; lift <= 40; lift += 10)
        {
            SendState(bystander, arena.Eye + new Vector3(0f, lift, 0f), NetPlayerFlags.Creative | NetPlayerFlags.Flying);
            for (var i = 0; i < 3; i++)
                Tick(0.1);
        }
        Assert.True(Vector3.Distance(PlayerOf(bystander).Position, arena.Eye) > DropManager.PickupRange * 4f);

        var start = SendWorld(breaker, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(breaker, start));
        for (var waited = 0.0; waited < BareHandSeconds(Dirt) + 0.05; waited += 0.25)
            Tick(0.25);
        var complete = SendWorld(breaker, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(breaker, complete));

        // The drop flies to the breaker and is credited to the breaker's own inventory
        var sw = Stopwatch.StartNew();
        while (PlayerOf(breaker).Inventory.CountFor(Dirt) == 0 && sw.Elapsed.TotalSeconds < 15)
            Tick(1.0 / 30);
        Assert.True(PlayerOf(breaker).Inventory.CountFor(Dirt) > 0, "the breaker never got the loot");
        Assert.Equal(0, PlayerOf(bystander).Inventory.CountFor(Dirt));

        // The breaker's client hears of it through a snapshot; nothing was rolled client side
        sw.Restart();
        while ((InboxOf(breaker).Inventory == null || InboxOf(breaker).Mirror().CountFor(Dirt) == 0)
               && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);
        Assert.Equal(PlayerOf(breaker).Inventory.CountFor(Dirt), InboxOf(breaker).Mirror().CountFor(Dirt));
    }

    [Fact]
    public void ACollectedDropSparklesOnEveryNearbyClientTheCollectorsIncluded()
    {
        using var picker = Connect("Picker");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(picker.Server!.Value.Spawn);
        var at = arena.Eye - new Vector3(0f, 1f, 0f);
        _world.DropSpawner.SpawnAt(Dirt, at, Vector3.Zero, pickupDelaySeconds: 0f);

        var sw = Stopwatch.StartNew();
        while ((InboxOf(picker).Pickups.Count == 0 || InboxOf(watcher).Pickups.Count == 0) && sw.Elapsed.TotalSeconds < 15)
            Tick(1.0 / 30);

        // Whoever took it, both clients sparkle the one drop, near where it lay
        var collected = PlayerOf(picker).Inventory.CountFor(Dirt) + PlayerOf(watcher).Inventory.CountFor(Dirt);
        Assert.Equal(1, collected);
        foreach (var client in new[] { picker, watcher })
        {
            var fx = Assert.Single(InboxOf(client).Pickups);
            Assert.Equal(Dirt, fx.ItemId);
            Assert.True(Vector3.Distance(fx.Position, at) <= DropManager.PickupRange + 1f);
        }

        // Only the one who took it is told it is theirs, with what they hold now, for their pickup feed
        var (taker, other) = PlayerOf(picker).Inventory.CountFor(Dirt) > 0 ? (picker, watcher) : (watcher, picker);
        for (var i = 0; i < 30 && InboxOf(taker).OwnPickups.Count == 0; i++) Tick(1.0 / 30);
        var note = Assert.Single(InboxOf(taker).OwnPickups);
        Assert.Equal(Dirt, note.ItemId);
        Assert.Equal(1, note.Count);
        Assert.Equal(PlayerOf(taker).Inventory.CountFor(Dirt), note.Total);
        Assert.True(note.First);
        Assert.Empty(InboxOf(other).OwnPickups);
    }

    [Fact]
    public void AThrownStackReachesClientsAsOnePileAndAPickerWithLittleRoomLeavesTheRestAsAPile()
    {
        using var picker = Connect("Picker");
        var arena = PrepareArena(picker.Server!.Value.Spawn);
        var player = PlayerOf(picker);
        // Fill the picker's block pool, so the pile lies untouched at first
        var blocks = player.Inventory;
        blocks.Add(Stone, Inventory.CapacityOf(InventoryCategory.Blocks) - blocks.UsedOf(InventoryCategory.Blocks));
        Assert.Equal(0, blocks.RoomFor(Dirt));

        // Someone else's whole stack thrown down at the picker's feet leaves as one pile carrying every unit
        const int thrown = 40;
        var dropper = Inventory.Empty();
        dropper.Add(Dirt, thrown);
        Assert.True(_world.Throws.ThrowSelected(true, arena.Eye, -Vector3.UnitY, dropper));
        Assert.Equal(0, dropper.CountFor(Dirt));
        Assert.Equal(thrown, Assert.Single(_world.Drops).Count);

        // The client is told of it as one drop with the same count
        bool ClientSeesPileOf(int count) => InboxOf(picker).Entities?.Count(e => e.Kind == NetEntityKind.Drop) == 1
                                            && InboxOf(picker).Entities!.Single(e => e.Kind == NetEntityKind.Drop) is
                                                { ItemId: var id, Health: var health } && id == Dirt && health == count;
        var sw = Stopwatch.StartNew();
        while (!ClientSeesPileOf(thrown) && sw.Elapsed.TotalSeconds < 15) Tick(1.0 / 30);
        Assert.True(ClientSeesPileOf(thrown), "the client never saw the thrown pile whole");

        // Room for a part: the picker takes that part and the rest stays one pile, every unit accounted for
        const int room = 5;
        blocks.Remove(Stone, room);
        sw.Restart();
        while (blocks.CountFor(Dirt) == 0 && sw.Elapsed.TotalSeconds < 15) Tick(1.0 / 30);
        Assert.Equal(room, blocks.CountFor(Dirt));
        Assert.Equal(thrown - room, Assert.Single(_world.Drops).Count);
        sw.Restart();
        while (!ClientSeesPileOf(thrown - room) && sw.Elapsed.TotalSeconds < 15) Tick(1.0 / 30);
        Assert.True(ClientSeesPileOf(thrown - room), "the client never saw what was left of the pile");

        // The pickup note names the part taken
        for (var i = 0; i < 30 && InboxOf(picker).OwnPickups.Count == 0; i++) Tick(1.0 / 30);
        var note = Assert.Single(InboxOf(picker).OwnPickups);
        Assert.Equal(Dirt, note.ItemId);
        Assert.Equal(room, note.Count);
    }

    [Fact]
    public void PlacingABlockThePlayerDoesNotOwnIsRefusedAndSpendsNothing()
    {
        using var client = Connect("Builder");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        AwaitInventory(client);
        var placed = arena.FloorAhead + Vector3.UnitY;

        var seq = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.False(AwaitResult(client, seq));
        Assert.Equal(0, CellAt(placed).Id);

        // The refusal is answered with the truth: the empty inventory and the empty cell
        var inbox = InboxOf(client);
        Assert.Equal(seq, inbox.InventorySeq);
        Assert.Equal(0, inbox.Mirror().SelectedCount);
        Assert.Contains(inbox.Corrections, c => c.Seq == seq && c.Cell.X == (int)placed.X
            && c.Cell.Y == (int)placed.Y && c.Cell.Z == (int)placed.Z && c.Cell.Id == 0);
    }

    [Fact]
    public void ARandomTickOnTheServerReachesEveryClient()
    {
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(watcher.Server!.Value.Spawn);
        var vine = ContentRegistry.RequireBlock("jungle_vine").Id;
        // A vine hanging from a block at the top of the arena's air, over open air
        var ceiling = arena.Front + 3 * Vector3.UnitY;
        var strand = ceiling - Vector3.UnitY;
        var grown = strand - Vector3.UnitY;
        SetCell(ceiling, Stone);
        SetCell(strand, vine);

        _world.RandomTicks.ForceTick(_world.GetChunkManager(), (int)strand.X, (int)strand.Y, (int)strand.Z);
        Assert.Equal(vine, CellAt(grown).Id);

        var inbox = InboxOf(watcher);
        bool Seen() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)grown.X, (int)grown.Y, (int)grown.Z) && c.Id == vine);
        var wait = Stopwatch.StartNew();
        while (!Seen() && wait.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Seen(), "the watcher never saw the vine the server's random tick grew");
    }

    [Fact]
    public void AFlowerPlacedAtAFlowerIsRefusedAndKeptAndTheOldOneStands()
    {
        using var client = Connect("Gardener");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var rose = ContentRegistry.RequireBlock("rose").Id;
        var poppy = ContentRegistry.RequireBlock("poppy").Id;
        var bed = arena.FloorAhead + Vector3.UnitY;
        SetCell(bed, rose);
        GrantAsSurvival(client, poppy, 1);

        // Aimed at the ground under the flower, past its thin body
        var seq = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));

        Assert.False(AwaitResult(client, seq));
        Assert.Equal(rose, CellAt(bed).Id);
        Assert.Equal(1, PlayerOf(client).Inventory.CountFor(poppy));
    }

    [Fact]
    public void GrassBuiltOverNearAPlayerDiesBackOnTheServersOwnClockForEveryClient()
    {
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(watcher.Server!.Value.Spawn);
        var grass = ContentRegistry.RequireBlock("grass").Id;
        var lawn = arena.FloorAhead;
        SetCell(lawn, grass);
        SetCell(lawn + Vector3.UnitY, Stone);

        _world.RandomTicks.Speed = 100f;
        var inbox = InboxOf(watcher);
        bool Seen() => inbox.Broadcast.FindLast(c => (c.X, c.Y, c.Z) == ((int)lawn.X, (int)lawn.Y, (int)lawn.Z)).Id == Dirt;
        TickUntil(() => CellAt(lawn).Id == Dirt && Seen(), "the covered grass never died back for the watcher");
    }

    [Fact]
    public void SnowfallAndMeltOnTheServerReachEveryClient()
    {
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(watcher.Server!.Value.Spawn);
        var snow = ContentRegistry.RequireBlock("snow").Id;
        var chunks = _world.GetChunkManager();
        var floor = arena.FloorAhead;
        int x = (int)floor.X, z = (int)floor.Z, focusChunkY = (int)floor.Y >> Chunk.SizeShift;
        // Whatever stands over the arena's floor in that column (a tree) goes, so the floor is the column's top
        for (var i = 0; i < 300 && ColumnTops.TryFind(chunks, x, z, focusChunkY, 8, out var top, out _, out _)
                                 && top > (int)floor.Y; i++)
            SetCell(new Vector3(x, top, z), BlockType.Air);
        Assert.True(ColumnTops.TryFind(chunks, x, z, focusChunkY, 8, out var found, out _, out _), "the floor's column is not judged");
        Assert.Equal((int)floor.Y, found);

        var snowing = new WeatheringInputs(WeatherState.Of(WeatherKind.Rain, 1f), true, []);
        _world.RandomTicks.ForceSnowfall(chunks, snowing, x, z, focusChunkY);
        var settled = floor + Vector3.UnitY;
        Assert.Equal((snow, (byte)1), CellAt(settled));
        var inbox = InboxOf(watcher);
        // The cell's latest broadcast id (the arena's own clearing sent it as air first)
        int? Latest()
        {
            var last = inbox.Broadcast.FindLastIndex(c => (c.X, c.Y, c.Z) == (x, (int)settled.Y, z));
            return last < 0 ? null : inbox.Broadcast[last].Id;
        }
        var wait = Stopwatch.StartNew();
        while (Latest() != snow && wait.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Latest() == snow, "the watcher never saw the layer the server's snowfall laid");

        // A torch beside the layer melts it straight back off
        SetCell(arena.FloorAhead + Vector3.UnitX, Dirt);
        SetCell(arena.FloorAhead + Vector3.UnitX + Vector3.UnitY, ContentRegistry.RequireBlock("torch").Id);
        for (var i = 0; i < 20 && CellAt(settled).Id == snow; i++)
            _world.RandomTicks.ForceTick(chunks, x, (int)settled.Y, z, WeatheringInputs.Calm with { Daylight = false });
        Assert.Equal(0, CellAt(settled).Id);
        wait.Restart();
        while (Latest() != 0 && wait.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Latest() == 0, "the watcher never saw the torch melt the layer");
    }

    [Fact]
    public void AWaterWheelPlacedInWaterTurnsAndComesDownWholeForEveryClient()
    {
        using var client = Connect("Builder");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var wheel = ContentRegistry.RequireBlock("water_wheel");
        GrantAsSurvival(client, wheel.Id, 1);
        // Against a wall across the aim, the disc in between, a source where one of its lower rim cells goes
        var wall = arena.Front + Vector3.UnitX;
        SetCell(wall, Stone);
        SetCell(arena.Front - Vector3.UnitY, ContentRegistry.RequireBlock("water").Id);
        var hub = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        List<(int X, int Y, int Z)> disc = [hub, .. WheelShape.RimOf(hub, 0).Select(c => c.Cell)];
        ushort IdAt((int X, int Y, int Z) c) => CellAt(new Vector3(c.X, c.Y, c.Z)).Id;

        var inbox = InboxOf(watcher);
        bool SeesTheServersCells() => disc.All(c =>
            inbox.Broadcast.LastOrDefault(b => (b.X, b.Y, b.Z) == c) is var seen
            && (seen.Id, seen.State) == CellAt(new Vector3(c.X, c.Y, c.Z)));
        void AwaitCells(string why)
        {
            var sw = Stopwatch.StartNew();
            while (!SeesTheServersCells() && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
            Assert.True(SeesTheServersCells(), why);
        }

        var seq = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFront, wall, -Vector3.UnitX));
        Assert.True(AwaitResult(client, seq), "the wheel was refused");
        Assert.All(disc, c => Assert.True(WheelShape.IsWheelCell(IdAt(c))));
        AwaitCells("the watcher never saw the whole wheel");
        // The builder's own answer reaches the far side of the disc, two cells from the block it was placed against
        Assert.All(disc, c => Assert.Contains(InboxOf(client).Corrections,
            fix => fix.Seq == seq && (fix.Cell.X, fix.Cell.Y, fix.Cell.Z) == c));
        Assert.True(_world.Stations.Power.SpeedAt(hub) > 0f || TickUntilTurning(hub), "the wheel stood still in the water");

        Assert.True(_world.Actions.BreakBlockFor(PlayerOf(client).Context, new Vector3(disc[^1].X, disc[^1].Y, disc[^1].Z)));
        Assert.All(disc, c => Assert.False(WheelShape.IsWheelCell(IdAt(c))));
        AwaitCells("the watcher never saw the whole wheel come down");
    }

    [Fact]
    public void ACrouchedPlacementOnAChestPutsTheBlockOnTopForEveryClient()
    {
        using var client = Connect("Builder");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        GrantAsSurvival(client, Dirt, 1);
        // A crouched click with a block in hand raises a Place intent at the chest, not a Use that would open it
        var chest = ContentRegistry.RequireBlock("wooden_chest").Id;
        SetCell(arena.FloorAhead, chest, 0);
        var above = arena.FloorAhead + Vector3.UnitY;

        var seq = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.True(AwaitResult(client, seq), "the placement on the chest was refused");
        Assert.Equal(Dirt, CellAt(above).Id);
        Assert.Equal(chest, CellAt(arena.FloorAhead).Id);
        var inbox = InboxOf(watcher);
        var wait = Stopwatch.StartNew();
        bool Seen() => inbox.Broadcast.Any(c => c.X == (int)above.X && c.Y == (int)above.Y && c.Z == (int)above.Z && c.Id == Dirt);
        while (!Seen() && wait.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Seen(), "the watcher never saw the block on the chest");
    }

    [Fact]
    public void ACrouchedBridgePlacementBeyondTheEdgeUnderfootReachesEveryClient()
    {
        using var client = Connect("Builder");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        GrantAsSurvival(client, Dirt, 1);
        // The floor cell beyond the +X edge of the one underfoot is dug out, and the player crouches leaning out past
        // that edge, its footprint still on the block
        var beyond = arena.FloorBelow + Vector3.UnitX;
        SetCell(beyond, BlockType.Air);
        var eye = new Vector3(arena.X + 1.15f, arena.Y + Camera.EyeHeight, arena.Z + 0.5f);
        SendState(client, eye, NetPlayerFlags.Sneaking);
        var sw = Stopwatch.StartNew();
        while (PlayerOf(client).Position != eye && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);
        Assert.Equal(eye, PlayerOf(client).Position);

        // Looking straight down past the edge the ray never touches the block underfoot; the client's bridge rule names
        // that block's outward face, and the server's own run of the rule must agree
        var aim = Vector3.Normalize(new Vector3(arena.X + 1.2f, arena.Y - 3f, arena.Z + 0.5f) - eye);
        Assert.True(CrouchBridge.TryTarget(eye, aim, World.InteractionReach, _world.GetChunkManager(),
            out var support, out var face));
        Assert.Equal(arena.FloorBelow, support);
        var seq = SendWorld(client, WorldIntent.Place(eye, aim, support, face));
        Assert.True(AwaitResult(client, seq), "the server refused the bridge placement");
        Assert.Equal(Dirt, CellAt(beyond).Id);

        var inbox = InboxOf(watcher);
        var wait = Stopwatch.StartNew();
        bool Seen() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)beyond.X, (int)beyond.Y, (int)beyond.Z) && c.Id == Dirt);
        while (!Seen() && wait.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Seen(), "the watcher never saw the bridge block");
    }

    [Theory]
    [InlineData("lily_pad")]
    [InlineData("flowering_lily_pad")]
    public void ASwimmerBreaksALilyPadItSwimsIntoOnTheServerAndEveryClientSeesIt(string pad)
    {
        using var client = Connect("Swimmer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var water = ContentRegistry.RequireBlock("water").Id;
        var padId = ContentRegistry.RequireBlock(pad).Id;
        // A pond three cells deep over the arena's floor with a pad on its surface above the swimmer's column
        for (var x = arena.X - 2; x <= arena.X + 2; x++)
        for (var z = arena.Z - 2; z <= arena.Z + 2; z++)
        {
            SetCell(new Vector3(x, arena.Y - 3, z), Dirt);
            SetCell(new Vector3(x, arena.Y - 2, z), water);
            SetCell(new Vector3(x, arena.Y - 1, z), water);
        }
        var padCell = new Vector3(arena.X, arena.Y, arena.Z);
        // A swimmer rising gently into the pad's column from beside it spares it; the same move level or down breaks it
        var beside = new Vector3(arena.X + 2.5f, arena.Y - 1.1f + Camera.EyeHeight, arena.Z + 0.5f);
        SendState(client, beside, NetPlayerFlags.Swimming);
        TickUntil(() => PlayerOf(client).Position == beside, "the swimmer never reached the pond");
        SetCell(padCell, padId);
        var rising = new Vector3(arena.X + 0.5f, beside.Y + 0.05f, arena.Z + 0.5f);
        SendState(client, rising, NetPlayerFlags.Swimming);
        TickUntil(() => PlayerOf(client).Position == rising, "the rising move was not accepted");
        Assert.Equal(padId, CellAt(padCell).Id);

        var level = rising with { Y = rising.Y - 0.05f };
        SendState(client, level, NetPlayerFlags.Swimming);
        TickUntil(() => CellAt(padCell).Id == BlockType.Air, "the swimmer never broke the pad");

        var inbox = InboxOf(watcher);
        var wait = Stopwatch.StartNew();
        bool Seen() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)padCell.X, (int)padCell.Y, (int)padCell.Z) && c.Id == BlockType.Air);
        while (!Seen() && wait.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.True(Seen(), "the watcher never saw the pad break");
    }

    [Fact]
    public void PlacingAnUnfiredVesselConsumesOneAndLeavesAnOrdinaryBlock()
    {
        using var client = Connect("Potter");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var vessel = ContentRegistry.RequireBlock("crucible_raw").Id;
        GrantAsSurvival(client, vessel, 2);
        var seq = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.True(AwaitResult(client, seq));
        Assert.Equal(vessel, CellAt(arena.FloorAhead + Vector3.UnitY).Id);
        Assert.Equal(1, PlayerOf(client).Inventory.CountFor(vessel));
        Assert.Equal(1, InboxOf(client).Mirror().CountFor(vessel));
    }

    [Fact]
    public void APlacementSpendsExactlyOneAndFollowsThePlacementRules()
    {
        using var client = Connect("Builder");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        GrantAsSurvival(client, Dirt, 3);
        var player = PlayerOf(client);
        Assert.Equal(3, player.Inventory.CountFor(Dirt));

        var seq = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.True(AwaitResult(client, seq));
        Assert.Equal(Dirt, CellAt(arena.FloorAhead + Vector3.UnitY).Id);
        Assert.Equal(2, player.Inventory.CountFor(Dirt));
        Assert.Equal(2, InboxOf(client).Mirror().CountFor(Dirt));

        // Into the player's own body: a solid block there is refused, and nothing is spent
        var body = arena.FloorBelow + Vector3.UnitY;
        seq = SendWorld(client, WorldIntent.Place(arena.Eye, -Vector3.UnitY, arena.FloorBelow, Vector3.UnitY));
        Assert.False(AwaitResult(client, seq));
        Assert.Equal(0, CellAt(body).Id);
        Assert.Equal(2, player.Inventory.CountFor(Dirt));
    }

    [Fact]
    public void AForgedOverwriteOfAnOccupiedCellIsRefused()
    {
        using var client = Connect("Forger");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        SetCell(arena.Front, Stone);
        GrantAsSurvival(client, Dirt, 3);
        var behind = arena.Front + Vector3.UnitX;
        SetCell(behind, Stone);

        // A raw cell write (the retired protocol) replacing the stone: refused, answered with it
        using (var writer = new PacketWriter(NetMessage.BlockEdit))
        {
            writer.Write((int)arena.Front.X);
            writer.Write((int)arena.Front.Y);
            writer.Write((int)arena.Front.Z);
            writer.Write(Dirt);
            writer.Write((byte)7);
            client.Send(writer.ToArray());
        }
        var sw = Stopwatch.StartNew();
        while (!InboxOf(client).Corrections.Exists(c => c.Cell.Id == Stone) && sw.Elapsed.TotalSeconds < 15)
            Tick(0.01);
        Assert.Equal((Stone, (byte)0), CellAt(arena.Front));
        Assert.Contains(InboxOf(client).Corrections, c => c.Cell.X == (int)arena.Front.X && c.Cell.Id == Stone);

        // A placement naming the far face of the stone (placing through it), or a cell the aim
        // never reaches (the one behind), is refused and spends nothing
        var throughFace = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFront, arena.Front, Vector3.UnitX));
        Assert.False(AwaitResult(client, throughFace));
        var unseen = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFront, behind, -Vector3.UnitX));
        Assert.False(AwaitResult(client, unseen));
        Assert.Equal(Stone, CellAt(behind).Id);
        Assert.Equal(0, CellAt(behind + Vector3.UnitX).Id);
        Assert.Equal(3, PlayerOf(client).Inventory.CountFor(Dirt));
    }

    [Fact]
    public void TheServerComputesThePlacedStateByte()
    {
        using var client = Connect("Builder");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        GrantAsSurvival(client, log, 1);

        // A placement carries no state at all: a placed log is building material, detached
        var seq = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.True(AwaitResult(client, seq));
        var placed = arena.FloorAhead + Vector3.UnitY;
        Assert.Equal((log, WoodState.Detached), CellAt(placed));

        // Every client sees the server's state byte
        var sw = Stopwatch.StartNew();
        while (!InboxOf(watcher).Broadcast.Exists(c => c.X == (int)placed.X && c.Y == (int)placed.Y
                   && c.Z == (int)placed.Z && c.Id == log) && sw.Elapsed.TotalSeconds < 15)
            Tick(0.01);
        Assert.Contains(InboxOf(watcher).Broadcast, c => c.X == (int)placed.X && c.Y == (int)placed.Y
            && c.Z == (int)placed.Z && c.Id == log && c.State == WoodState.Detached);
    }

    [Fact]
    public void ASarcophagusIsSetDownAndBrokenAsOneBlockForEveryClient()
    {
        using var builder = Connect("Builder");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(builder.Server!.Value.Spawn);
        var coffin = ContentRegistry.RequireBlock("sarcophagus");
        GrantAsSurvival(builder, coffin.Id, 1);

        // One placement writes the head where the builder aimed and the foot behind it, away from them, and spends one
        var seq = SendWorld(builder, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.True(AwaitResult(builder, seq), "the placement was refused");
        var head = arena.FloorAhead + Vector3.UnitY;
        var (id, state) = CellAt(head);
        Assert.Equal(coffin.Id, id);
        Assert.True(TallBlock.TryGetPartner(id, state, head, out var foot, out var footId));
        Assert.Equal(head + Vector3.UnitX, foot);
        Assert.Equal((footId, state), CellAt(foot));
        Assert.Equal(0, PlayerOf(builder).Inventory.CountFor(coffin.Id));

        // The other client is sent both halves, with the one state byte
        var inbox = InboxOf(watcher);
        bool Sent(Vector3 cell, ushort block) => inbox.Broadcast.Exists(c => c.X == (int)cell.X && c.Y == (int)cell.Y
            && c.Z == (int)cell.Z && c.Id == block && (block == 0 || c.State == state));
        TickUntil(() => Sent(head, coffin.Id) && Sent(foot, footId), "the watcher never saw the whole sarcophagus");

        // Breaking the foot half takes the head with it, on the server and for the watcher
        _server.Operators.Add(builder.PlayerName);
        SendModes(builder, NetPlayerFlags.Creative);
        for (var i = 0; i < 100 && !PlayerOf(builder).Creative; i++) PumpFor(0.05);
        var aim = Vector3.Normalize(foot + new Vector3(0.6f, 0.8f, 0.5f) - arena.Eye);
        Assert.True(AwaitResult(builder, SendWorld(builder, WorldIntent.BreakComplete(arena.Eye, aim, foot))),
            "the break was refused");
        Assert.Equal((BlockType.Air, BlockType.Air), (CellAt(head).Id, CellAt(foot).Id));
        TickUntil(() => Sent(head, BlockType.Air) && Sent(foot, BlockType.Air), "the watcher never saw both halves go");
    }

    [Fact]
    public void ARopeARemotePlayerHoldsAgainstARopeLengthensTheChainForEveryClient()
    {
        using var climber = Connect("Climber");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(climber.Server!.Value.Spawn);
        var rope = ContentRegistry.RequireBlock("rope").Id;
        // A rope hanging two cells from a stone ceiling, its lowest cell at eye height
        var top = new Vector3(arena.X + 2, arena.Y + 3, arena.Z);
        SetCell(top + Vector3.UnitY, Stone);
        SetCell(top, rope);
        SetCell(top - Vector3.UnitY, rope);
        SetCell(top - 2 * Vector3.UnitY, rope);
        GrantAsSurvival(climber, rope, 1);

        // Aimed at the chain's middle cell, the new rope goes under its lowest, not beside the cell hit
        var hit = top - Vector3.UnitY;
        var aim = Vector3.Normalize(hit + new Vector3(0.5f) - arena.Eye);
        var seq = SendWorld(climber, WorldIntent.Place(arena.Eye, aim, hit, -Vector3.UnitX));
        Assert.True(AwaitResult(climber, seq), "the rope placement was refused");
        var end = top - 3 * Vector3.UnitY;
        Assert.Equal(rope, CellAt(end).Id);
        Assert.Equal(BlockType.Air, CellAt(hit - Vector3.UnitX).Id);

        var inbox = InboxOf(watcher);
        bool Heard() => inbox.Broadcast.Exists(c => (c.X, c.Y, c.Z) == ((int)end.X, (int)end.Y, (int)end.Z) && c.Id == rope);
        var sw = Stopwatch.StartNew();
        while (!Heard() && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.True(Heard(), "the watcher never saw the chain lengthen");
    }

    [Fact]
    public void MiningAFormationsRootBringsTheWholeChainDownForEveryClient()
    {
        using var miner = Connect("Spelunker");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(miner.Server!.Value.Spawn);
        // A three-part stalactite hanging from a stone ceiling over the cell ahead, its base the cell aimed at
        var root = new Vector3(arena.X + 2, arena.Y + 3, arena.Z);
        SetCell(root + Vector3.UnitY, Stone);
        SetCell(root, CaveFormationGenerator.HangingPart(Stone, FormationPart.Base));
        SetCell(root - Vector3.UnitY, CaveFormationGenerator.HangingPart(Stone, FormationPart.Middle));
        var tip = root - 2 * Vector3.UnitY;
        SetCell(tip, CaveFormationGenerator.HangingPart(Stone, FormationPart.Tip));
        var pick = ContentRegistry.RequireItem("iron_pickaxe");
        GrantAsSurvival(miner, pick.Id, 1);

        var baseId = CellAt(root).Id;
        var required = BreakProgress.RequiredSeconds(Mining.HardnessOf(baseId, 0), Mining.BlockDamage(pick, baseId),
            Mining.BlockHitGapSeconds(pick, baseId, 1f));
        var aim = Vector3.Normalize(root + new Vector3(0.5f) - arena.Eye);
        Assert.True(AwaitResult(miner, SendWorld(miner, WorldIntent.BreakStart(arena.Eye, aim, root))));
        for (var waited = 0.0; waited < required + 0.05; waited += 0.25)
            Tick(0.25);
        Assert.True(AwaitResult(miner, SendWorld(miner, WorldIntent.BreakComplete(arena.Eye, aim, root))),
            "the break of the formation's root was refused");

        // The server pops every part the root held, and the watcher hears the lowest go
        for (var cell = root; cell.Y >= tip.Y; cell -= Vector3.UnitY)
            Assert.Equal(BlockType.Air, CellAt(cell).Id);
        Assert.Equal(Stone, CellAt(root + Vector3.UnitY).Id);
        var inbox = InboxOf(watcher);
        TickUntil(() => inbox.Broadcast.Exists(c => (c.X, c.Y, c.Z) == ((int)tip.X, (int)tip.Y, (int)tip.Z) && c.Id == 0),
            "the watcher never saw the formation's tip fall");
    }

    [Fact]
    public void AHammerHitIsJudgedByTheHammersGapOnTheServer()
    {
        using var client = Connect("Smith");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var anvil = ContentRegistry.RequireBlock("anvil");
        var cell = arena.Front;
        SetCell(cell, anvil.Id);
        Assert.True(_world.Interactions.TryTrackWorkStationAt(cell, out _));
        var recipe = ContentRegistry.WorkRecipes.First(r => r.Hits > 2 && r.Station == anvil.WorkStation!.Recipes);
        for (var i = 0; i < recipe.InputCount; i++)
            Assert.True(_world.Stations.Smithing.WorkStations.TryStack(cell, recipe.TakenId));
        Assert.True(_world.Stations.Smithing.Select(cell, recipe.ResultId));
        var state = _world.Stations.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z)!;

        // Bare-handed, the hit is refused and counts for nothing
        var bare = SendWorld(client, WorldIntent.Hammer(arena.Eye, arena.AimAtFront, cell));
        Assert.False(AwaitResult(client, bare));
        Assert.Equal(0, state.Hits);

        var hammer = ContentRegistry.RequireItem("bronze_hammer");
        GrantAsSurvival(client, hammer.Id, 1);
        var first = SendWorld(client, WorldIntent.Hammer(arena.Eye, arena.AimAtFront, cell));
        Assert.True(AwaitResult(client, first));
        Assert.Equal(1, state.Hits);

        // Right away again: the hammer's gap has not run down on the server
        var hurried = SendWorld(client, WorldIntent.Hammer(arena.Eye, arena.AimAtFront, cell));
        Assert.False(AwaitResult(client, hurried));
        Assert.Equal(1, state.Hits);

        // After the gap it lands
        var gap = Mining.HitGapSeconds(hammer);
        for (var waited = 0.0; waited < gap + 0.1; waited += 0.25)
            Tick(0.25);
        var later = SendWorld(client, WorldIntent.Hammer(arena.Eye, arena.AimAtFront, cell));
        Assert.True(AwaitResult(client, later));
        Assert.Equal(2, state.Hits);
    }

    [Fact]
    public void ARemoteSmithsFinishedForgeGoesThroughAPipeIntoAChestAndNoClientSeesADrop()
    {
        using var client = Connect("Smith");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var anvil = ContentRegistry.RequireBlock("anvil");
        var cell = arena.Front;
        // The anvil, a plain pipe south of it and a chest south of that
        SetCell(cell, anvil.Id);
        SetCell(cell + Vector3.UnitZ, ContentRegistry.RequireBlock("item_pipe").Id);
        SetCell(cell + 2 * Vector3.UnitZ, ContentRegistry.RequireBlock("wooden_chest").Id);
        Assert.True(_world.Interactions.TryTrackWorkStationAt(cell, out var profile));
        var recipe = ContentRegistry.WorkRecipes.First(r => r.Station == anvil.WorkStation!.Recipes
                                                            && !Inventory.IsInstanceKind(r.ResultId));
        for (var i = 0; i < recipe.InputCount; i++)
            Assert.True(_world.Stations.Smithing.WorkStations.TryStack(cell, recipe.TakenId));
        Assert.True(_world.Stations.Smithing.Select(cell, recipe.ResultId));
        var station = _world.Stations.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z)!;

        var hammer = ContentRegistry.RequireItem("bronze_hammer");
        GrantAsSurvival(client, hammer.Id, 1);
        var gap = Mining.HitGapSeconds(hammer);
        var sw = Stopwatch.StartNew();
        while (station.InputCount > 0 && sw.Elapsed.TotalSeconds < 60)
        {
            AwaitResult(client, SendWorld(client, WorldIntent.Hammer(arena.Eye, arena.AimAtFront, cell)));
            for (var waited = 0.0; waited < gap + 0.1; waited += 0.25)
                Tick(0.25);
        }
        Assert.Equal(0, station.InputCount);

        var chest = _world.Stations.Chests.Open(_world.GetChunkManager(), (int)cell.X, (int)cell.Y, (int)cell.Z + 2)!;
        Assert.Equal(recipe.ResultCount, chest.CountOf(recipe.GivenId));
        Assert.DoesNotContain(_world.Drops, d => d.BlockId == recipe.GivenId);
        // The finishing blow still sounds for everyone near; the entity lists that follow carry no drop of the result
        var inbox = InboxOf(watcher);
        sw.Restart();
        while (!inbox.Sounds.Any(s => s.Group == profile.DoneSfx) && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.Contains(inbox.Sounds, s => s.Group == profile.DoneSfx);
        inbox.Entities = null;
        sw.Restart();
        while (inbox.Entities == null && sw.Elapsed.TotalSeconds < 10) Tick(0.1);
        Assert.NotNull(inbox.Entities);
        Assert.DoesNotContain(inbox.Entities!, e => e.Kind == NetEntityKind.Drop && e.ItemId == recipe.GivenId);
    }

    [Fact]
    public void ARemoteSmithsPickOfThePlateOverItsMetalsOtherWorkIsWhatTheServerForges()
    {
        using var client = Connect("Smith");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var anvil = ContentRegistry.RequireBlock("anvil");
        var cell = arena.Front;
        SetCell(cell, anvil.Id);
        Assert.True(_world.Interactions.TryTrackWorkStationAt(cell, out _));
        // A plate whose metal is also worked into something else, so the stack alone does not say what to make
        var forge = ContentRegistry.WorkRecipes.Where(r => r.Station == anvil.WorkStation!.Recipes).ToList();
        var recipe = forge.First(r => ContentRegistry.IsInTag("metal_plates", r.ResultId) && r.ExtraId == 0
                                      && forge.Any(o => o.InputId == r.InputId && o.ResultId != r.ResultId));
        for (var i = 0; i < recipe.InputCount; i++)
            Assert.True(_world.Stations.Smithing.WorkStations.TryStack(cell, recipe.TakenId));
        var station = _world.Stations.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z)!;

        var hammer = ContentRegistry.RequireItem("bronze_hammer");
        GrantAsSurvival(client, hammer.Id, 1);
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.Forge(arena.Eye, arena.AimAtFront, cell, recipe.ResultId))));
        Assert.Equal(recipe.ResultId, station.SelectedResultId);

        var gap = Mining.HitGapSeconds(hammer);
        var sw = Stopwatch.StartNew();
        while (station.InputCount > 0 && sw.Elapsed.TotalSeconds < 60)
        {
            AwaitResult(client, SendWorld(client, WorldIntent.Hammer(arena.Eye, arena.AimAtFront, cell)));
            for (var waited = 0.0; waited < gap + 0.1; waited += 0.25)
                Tick(0.25);
        }
        Assert.Equal(0, station.InputCount);
        // The plate and nothing else of that metal came off the anvil: lying on it, or already in the smith's pack
        int Made(ushort id) => _world.Drops.CountOf(id) + PlayerOf(client).Inventory.CountFor(id);
        Assert.Equal(recipe.ResultCount, Made(recipe.GivenId));
        Assert.All(forge.Where(o => o.InputId == recipe.InputId && o.ResultId != recipe.ResultId), o => Assert.Equal(0, Made(o.GivenId)));
    }

    [Fact]
    public void APottersTableIsFilledPickedAndShapedBareHandedOnTheServerAndItsPoolReachesTheClient()
    {
        using var client = Connect("Potter");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var table = BlockType.Types.Values.First(b => b.WorkStation is { Pool: true, BareHanded: true });
        var cell = arena.Front;
        SetCell(cell, table.Id);
        var recipe = ContentRegistry.WorkRecipes.First(r => r.Station == table.WorkStation!.Recipes && r.Hits > 1);
        // The table's middle is open between its legs, so aim at the clay pad on its top
        var aim = Vector3.Normalize(cell + new Vector3(0.5f, 0.85f, 0.5f) - arena.Eye);
        WorldIntent Use() => WorldIntent.Use(arena.Eye, aim, cell);

        // Each Use with the material in hand fills the pool by one
        GrantAsSurvival(client, recipe.InputId, recipe.InputCount);
        for (var i = 0; i < recipe.InputCount; i++)
            Assert.True(AwaitResult(client, SendWorld(client, Use())), $"fill {i + 1} was refused");
        var state = _world.Stations.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z)!;
        Assert.Equal((recipe.InputId, recipe.InputCount), (state.InputId, state.InputCount));

        // The emptied hand is the table's tool: it picks, and each of its hits lands once the bare hand's gap ran down
        Assert.Null(PlayerOf(client).Inventory.HeldItem);
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.Forge(arena.Eye, aim, cell, recipe.ResultId))));
        Assert.Equal(recipe.ResultId, state.SelectedResultId);
        var gap = Mining.HitGapSeconds(null);
        for (var hit = 1; hit <= recipe.Hits; hit++)
        {
            Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.Hammer(arena.Eye, aim, cell))),
                $"hit {hit} was refused");
            for (var waited = 0.0; waited < gap + 0.1; waited += 0.25)
                Tick(0.25);
        }
        Assert.Equal(0, state.InputCount);
        Assert.True(_world.Drops.Any(d => d.BlockId == recipe.ResultId)
                    || PlayerOf(client).Inventory.CountFor(recipe.ResultId) > 0, "the shaped piece never came off the table");

        // With the pool empty the kept pick works nothing
        Assert.False(AwaitResult(client, SendWorld(client, WorldIntent.Hammer(arena.Eye, aim, cell))));

        // The piece put back on the table returns its cost, and the client's mirror sees the refilled pool
        GrantAsSurvival(client, recipe.ResultId, 1);
        Assert.True(AwaitResult(client, SendWorld(client, Use())));
        Assert.Equal(recipe.InputCount, state.InputCount);

        var inbox = InboxOf(client);
        inbox.Stations = null;
        var sw = Stopwatch.StartNew();
        while (inbox.Stations == null && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.NotNull(inbox.Stations);
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(inbox.Stations!);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            var copy = mirror.Stations.Smithing.WorkStations.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z);
            Assert.NotNull(copy);
            Assert.Equal((recipe.InputCount, recipe.ResultId), (copy!.InputCount, copy.SelectedResultId));
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void TwoPlayersFillOneBuildingSiteWhichEveryClientSeesAsTheServerHasIt()
    {
        using var ada = Connect("Ada");
        using var bob = Connect("Bob");
        var arena = PrepareArena(ada.Server!.Value.Spawn);
        var recipe = ContentRegistry.SiteRecipeFor(ContentRegistry.RequireBlock("boiler_plating").Id)!;
        var part = recipe.Ingredients[0];
        // Between them they carry more of the first part than fits
        GrantAsSurvival(ada, part.Id, part.Count - 1);
        GrantAsSurvival(bob, part.Id, part.Count - 1);
        PlayerOf(ada).Inventory.Remove(part.Id, int.MaxValue);
        PlayerOf(bob).Inventory.Remove(part.Id, int.MaxValue);
        PlayerOf(ada).Inventory.Add(part.Id, part.Count - 1);
        PlayerOf(bob).Inventory.Add(part.Id, part.Count - 1);

        // Neither a block that is no such machine nor a face out of sight begins one
        var place = WorldIntent.PlaceSite(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY, recipe.ResultId);
        Assert.False(AwaitResult(ada, SendWorld(ada, place with { Recipe = Dirt })));
        Assert.False(AwaitResult(ada, SendWorld(ada, place with { X = place.X + 1 })));
        Assert.True(AwaitResult(ada, SendWorld(ada, place)));
        var at = arena.FloorAhead + Vector3.UnitY;
        var cell = ((int)at.X, (int)at.Y, (int)at.Z);
        var site = _world.Stations.Sites.At(cell)!;

        // Both click before the server has answered either
        Tick(0.5);
        var use = WorldIntent.Use(arena.Eye, arena.AimAtFloorAhead, at);
        var (first, second) = (SendWorld(ada, use), SendWorld(bob, use));
        Assert.True(AwaitResult(ada, first) && AwaitResult(bob, second));
        Assert.Equal(part.Count, site.CountOf(part.Id));
        Assert.Equal(part.Count - 2, PlayerOf(ada).Inventory.CountFor(part.Id) + PlayerOf(bob).Inventory.CountFor(part.Id));

        var inbox = InboxOf(bob);
        inbox.Stations = null;
        var sw = Stopwatch.StartNew();
        while (inbox.Stations == null && sw.Elapsed.TotalSeconds < 10) Tick(0.05);
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(inbox.Stations!);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            var copy = mirror.Stations.Sites.At(cell)!;
            Assert.Same(recipe, copy.Recipe);
            Assert.Equal(site.Counts, copy.Counts);
        }
        finally
        {
            mirror.SaveAndDispose();
        }

        // The last parts, from the other player, make it the machine for both
        foreach (var rest in recipe.Ingredients.Skip(1)) PlayerOf(bob).Inventory.Add(rest.Id, rest.Count);
        Tick(0.5);
        Assert.True(AwaitResult(bob, SendWorld(bob, use)));
        Assert.Equal(recipe.ResultId, CellAt(at).Id);
        Assert.Null(_world.Stations.Sites.At(cell));
        Assert.All(recipe.Ingredients.Skip(1), rest => Assert.Equal(0, PlayerOf(bob).Inventory.CountFor(rest.Id)));
    }

    [Fact]
    public void ALogIsStoodOnAStumpWobbledAndLiftedOffOnTheServer()
    {
        using var client = Connect("Woodsman");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        var cell = arena.Front;
        SetCell(cell, ContentRegistry.RequireBlock("oak_stump").Id);
        GrantAsSurvival(client, log, 1);
        var (x, y, z) = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        // The stump is lower than the middle the arena's aim points at, so aim at its low top
        var aim = Vector3.Normalize(cell + new Vector3(0.5f, 0.2f, 0.5f) - arena.Eye);

        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.Use(arena.Eye, aim, cell))));
        Assert.Equal(log, _world.Stations.Stumps.LogAt(x, y, z)!.LogId);

        Tick(0.5);
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.StumpHit(arena.Eye, aim, cell))));
        Assert.True(_world.Stations.Stumps.LogAt(x, y, z)!.WobbleLeft > 0f);

        Tick(0.5);
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.Use(arena.Eye, aim, cell))));
        Assert.Null(_world.Stations.Stumps.LogAt(x, y, z));
    }

    [Fact]
    public void AnAxeBlowSplitsTheLogOnAStumpIntoPlanksAndOtherBlowsOnlyWobbleIt()
    {
        using var client = Connect("Woodsman");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        var plank = ContentRegistry.RequireItem("plank").Id;
        var cell = arena.Front;
        SetCell(cell, ContentRegistry.RequireBlock("oak_stump").Id);
        var (x, y, z) = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        Assert.True(_world.Stations.Stumps.TryPlace(_world.GetChunkManager(), x, y, z, log, arena.Eye, Vector3.UnitX));
        var aim = Vector3.Normalize(cell + new Vector3(0.5f, 0.2f, 0.5f) - arena.Eye);

        // Bare-handed the blow only wobbles: the log stays
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.StumpHit(arena.Eye, aim, cell))));
        Assert.NotNull(_world.Stations.Stumps.LogAt(x, y, z));

        GrantAsSurvival(client, ContentRegistry.RequireItem("primitive_axe").Id, 1);
        // Every axe blow before the last only opens the log; the last one splits it
        var needed = BlockType.ById[log]!.SplitHits;
        for (var blow = 1; blow < needed; blow++)
        {
            Tick(0.5);
            Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.StumpHit(arena.Eye, aim, cell))));
            Assert.Equal(blow, _world.Stations.Stumps.LogAt(x, y, z)?.SplitHits);
            Assert.DoesNotContain(_world.Drops, d => d.BlockId == plank);
        }

        Tick(0.5);
        Assert.True(AwaitResult(client, SendWorld(client, WorldIntent.StumpHit(arena.Eye, aim, cell))));

        Assert.Null(_world.Stations.Stumps.LogAt(x, y, z));
        // Whatever the table rolls, none of it is the log itself, and planks are what a split yields
        Assert.Contains(_world.Drops, d => d.BlockId == plank);
        Assert.DoesNotContain(_world.Drops, d => d.BlockId == log);
    }

    [Fact]
    public void APlayerLandingOnABellowsAtATuyereWorksItOnTheServer()
    {
        using var client = Connect("Smith");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var bloomery = ContentRegistry.RequireBlock("bloomery");
        // The player's own floor cell becomes the bellows; the bloomery stands where one of its tuyeres meets it
        var bellows = arena.FloorBelow;
        var size = bloomery.CubeSize();
        var tuyere = Enumerable.Range(-1, size + 2)
            .SelectMany(dx => Enumerable.Range(-1, size + 2).Select(dz => (dx, 0, dz)))
            .First(d => bloomery.Bloomery!.IsTuyere(d, 0, size));
        var anchor = bellows - new Vector3(tuyere.dx, 0, tuyere.dz);
        Multiblock.Convert(_world.GetChunkManager(), anchor, 0, bloomery, new HashSet<Vector3>());
        SetCell(bellows, BlockType.Types.Values.First(b => b.IsBellows).Id);
        var bloomeries = _world.Stations.Smithing.Bloomeries;
        bloomeries.Ensure(anchor, 0, bloomery.Id);
        Assert.True(bloomeries.TryAddOre(anchor, bloomery.Bloomery!.OreId));
        Assert.True(bloomeries.TryAddFuel(anchor, ContentRegistry.RequireItem("coke")));
        Assert.True(bloomeries.Ignite(anchor));
        var fire = bloomeries.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!;
        fire.Heat = 0.3f;

        void Hold(Vector3 eye, NetPlayerFlags flags)
        {
            SendState(client, eye, flags);
            Tick(0.06);
            Tick(0.06);
        }

        // Standing, then rising off the bellows: no landing yet, the fire only cools
        Hold(arena.Eye, NetPlayerFlags.None);
        Hold(arena.Eye + new Vector3(0f, 0.6f, 0f), NetPlayerFlags.Airborne);
        Hold(arena.Eye + new Vector3(0f, 1.0f, 0f), NetPlayerFlags.Airborne);
        Hold(arena.Eye + new Vector3(0f, 0.6f, 0f), NetPlayerFlags.Airborne);
        Assert.True(fire.Heat <= 0.3f, $"heat {fire.Heat}");

        // Coming back down on it: the landing blows the fire
        var before = fire.Heat;
        Hold(arena.Eye, NetPlayerFlags.None);
        Assert.True(fire.Heat > before + BloomeryRules.LandingHeat(1f) * 0.5f, $"heat {fire.Heat}");
    }

    [Fact]
    public void AStickOnePlayerThrowsBlowsForEveryClientAndHurtsWhoeverStandsNear()
    {
        using var thrower = Connect("Thrower");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(thrower.Server!.Value.Spawn);
        var dynamite = ContentRegistry.RequireItem("dynamite").Id;
        GrantAsSurvival(thrower, dynamite, 2);
        SendState(watcher, arena.Eye + new Vector3(0f, 0f, 20f), NetPlayerFlags.None);

        Assert.True(AwaitResult(thrower, SendWorld(thrower, WorldIntent.Throw(arena.Eye, -Vector3.UnitY, 0.1f))));
        Assert.Equal(1, PlayerOf(thrower).Inventory.CountFor(dynamite));
        var stick = Assert.Single(_world.Explosions.Sticks);

        // Both hear of it burning, with whose it is, then of the blast and the hole it left
        var inbox = InboxOf(watcher);
        NetEntity? carried = null;
        var sw = Stopwatch.StartNew();
        while (inbox.Blasts.Count == 0 && sw.Elapsed.TotalSeconds < 30)
        {
            Tick(0.05);
            if (inbox.Entities?.Find(e => e.Kind == NetEntityKind.LitStick) is { Kind: NetEntityKind.LitStick } found)
                carried ??= found;
        }
        Assert.Equal((dynamite, PlayerOf(thrower).Id), (carried!.Value.ItemId, carried.Value.Ammo));
        Assert.Equal(stick.Charge.Radius, Assert.Single(inbox.Blasts).Radius);
        PumpFor(0.2);
        DrainAll();
        Assert.Single(InboxOf(thrower).Blasts);
        Assert.Contains(inbox.Broadcast, c => c.Y < arena.Y && c.Id == 0);
        Assert.Empty(_world.Explosions.Sticks);

        // The thrower stood in it; the watcher was out of its reach
        Assert.True(PlayerOf(thrower).Health < PlayerHealth.MaxHealth);
        Assert.Equal(PlayerHealth.MaxHealth, PlayerOf(watcher).Health);
    }

    [Fact]
    public void AStickThrownIntoWaterSizzlesOutForEveryClientAndLiesThereToPickUp()
    {
        using var thrower = Connect("Thrower");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(thrower.Server!.Value.Spawn);
        var dynamite = ContentRegistry.RequireItem("dynamite").Id;
        GrantAsSurvival(thrower, dynamite, 1);
        SetCell(arena.Front - Vector3.UnitY, ContentRegistry.RequireBlock("water").Id);
        DrainAll();
        foreach (var client in new[] { thrower, watcher }) InboxOf(client).Sounds.Clear();

        var above = arena.Front + new Vector3(0.5f, 0.5f, 0.5f);
        Assert.True(AwaitResult(thrower, SendWorld(thrower, WorldIntent.Throw(arena.Eye, Vector3.Normalize(above - Vector3.UnitY - arena.Eye), 0.1f))));
        TickUntil(() => _world.Explosions.Sticks.Count == 0, "the stick never went out");
        PumpFor(0.2);
        DrainAll();

        Assert.Contains(_world.Drops, d => d.BlockId == dynamite);
        foreach (var client in new[] { thrower, watcher })
        {
            Assert.Contains(InboxOf(client).Sounds, s => s.Group == SfxLibrary.SizzleGroup);
            Assert.Empty(InboxOf(client).Blasts);
        }
    }

    [Fact]
    public void AnEmberShardsFireReachesEveryClientAndTheServerSpendsExactlyOneShard()
    {
        using var igniter = Connect("Igniter");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(igniter.Server!.Value.Spawn);
        var pile = ContentRegistry.RequireBlock("branch_pile");
        SetCell(arena.Front, pile.Id, (byte)pile.StackMax);
        var shard = ContentRegistry.RequireItem("ember_shard").Id;
        GrantAsSurvival(igniter, shard, 3);
        // The worst roll there is: a shard never misses
        _world.UseRoll = static () => MathF.BitDecrement(1f);
        DrainAll();
        InboxOf(watcher).Sounds.Clear();

        var aim = Vector3.Normalize(arena.Front + new Vector3(0.5f, 0.1f, 0.5f) - arena.Eye);
        Assert.True(AwaitResult(igniter, SendWorld(igniter, WorldIntent.Use(arena.Eye, aim, arena.Front))));
        Assert.Contains(arena.Front, _world.Stations.Campfires.LitCells);
        Assert.Equal(2, PlayerOf(igniter).Inventory.CountFor(shard));
        PumpFor(0.2);
        DrainAll();
        Assert.Contains(InboxOf(watcher).Sounds, s => s.Group == SfxLibrary.IgniteGroup);

        // A repeat the client sent before it heard of the fire lights nothing, costs nothing, and hands the shard back
        InboxOf(igniter).FreshInventory = false;
        Assert.False(AwaitResult(igniter, SendWorld(igniter, WorldIntent.Use(arena.Eye, aim, arena.Front))));
        Assert.Equal(2, AwaitInventory(igniter).CountFor(shard));
    }

    [Fact]
    public void AStrikeThatDoesNotCatchIsHeardByEveryoneAndTheStrikerHearsOnlyTheFizzle()
    {
        using var igniter = Connect("Igniter");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(igniter.Server!.Value.Spawn);
        SetCell(arena.Front, TestExplosives.Block);
        GrantAsSurvival(igniter, ContentRegistry.RequireItem("firestarter").Id, 1);
        var strike = ContentRegistry.RequireItem("firestarter").UseSfx!;
        DrainAll();
        InboxOf(igniter).Sounds.Clear();
        InboxOf(watcher).Sounds.Clear();

        // The spark never catches: the block stays, and the server tells both what the striker's client cannot know
        _world.UseRoll = static () => 1f;
        var seq = SendWorld(igniter, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.False(AwaitResult(igniter, seq));
        PumpFor(0.2);
        DrainAll();

        Assert.Equal(TestExplosives.Block, CellAt(arena.Front).Id);
        Assert.Empty(_world.Explosions.Primed);
        // The striker's own client already played the strike it predicted; the fizzle is news to it too
        Assert.Equal([SfxLibrary.IgniteFailGroup], InboxOf(igniter).Sounds.Select(s => s.Group));
        Assert.Equal(new[] { strike, SfxLibrary.IgniteFailGroup }.Order(),
            InboxOf(watcher).Sounds.Select(s => s.Group).Order());
    }

    [Fact]
    public void APrimedBlockReachesTheClientsEntityList()
    {
        using var igniter = Connect("Igniter");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(igniter.Server!.Value.Spawn);
        SetCell(arena.Front, TestExplosives.Block);
        GrantAsSurvival(igniter, ContentRegistry.RequireItem("firestarter").Id, 1);
        _world.UseRoll = static () => 0f;

        var seq = SendWorld(igniter, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(igniter, seq));
        var primed = Assert.Single(_world.Explosions.Primed);

        // The next entity broadcast carries the cube to the client that did not light it, with the
        // block that primed and the fuse the server runs, in milliseconds
        var inbox = InboxOf(watcher);
        NetEntity? carried = null;
        var sw = Stopwatch.StartNew();
        while (carried == null && sw.Elapsed.TotalSeconds < 5)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
            if (inbox.Entities?.Find(e => e.Kind == NetEntityKind.PrimedBlock) is { Kind: NetEntityKind.PrimedBlock } found)
                carried = found;
        }

        Assert.NotNull(carried);
        var entry = carried!.Value;
        Assert.Equal(primed.BlockId, entry.ItemId);
        Assert.Equal(TestExplosives.Block, entry.ItemId);
        Assert.Equal((int)MathF.Round(primed.FuseDuration * 1000f), entry.Ammo);
        Assert.InRange(entry.Health, 1, entry.Ammo);
        Assert.True(Vector3.Distance(primed.Position, entry.Position) < 1f,
            $"the broadcast cube sits at {entry.Position}, the server's at {primed.Position}");

        // Once the fuse has burnt out on the server, the broadcasts stop listing it
        sw.Restart();
        while (_world.Explosions.Primed.Count > 0 && sw.Elapsed.TotalSeconds < 30)
            Tick(0.1);
        Assert.Empty(_world.Explosions.Primed);
        // Pump past any snapshot still in flight from before the blast
        sw.Restart();
        while (sw.Elapsed.TotalSeconds < 0.5)
            Tick(0.05);
        Assert.NotNull(inbox.Entities);
        Assert.DoesNotContain(inbox.Entities!, e => e.Kind == NetEntityKind.PrimedBlock);
    }

    [Fact]
    public void ASlimesSizeReachesTheClientsEntityListAndItsMirror()
    {
        using var client = Connect("Watcher");
        var spawn = client.Server!.Value.Spawn;
        Assert.True(_world.Director.SpawnEntity("slime", spawn + new Vector3(3f, -Camera.EyeHeight, 0f), SlimeSize.Max));
        var served = Assert.Single(_world.Populations.Slimes);

        var inbox = InboxOf(client);
        NetEntity? carried = null;
        var sw = Stopwatch.StartNew();
        while (carried == null && sw.Elapsed.TotalSeconds < 5)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
            if (inbox.Entities?.Find(e => e.Kind == NetEntityKind.Slime) is { Kind: NetEntityKind.Slime } found)
                carried = found;
        }

        Assert.NotNull(carried);
        Assert.Equal(served.Size, carried!.Value.Ammo);

        // A client world mirrors the slime at the size the server runs it
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var mirrored = Assert.Single(mirror.Populations.Slimes);
            Assert.Equal(served.Size, mirrored.Size);
            Assert.Equal(served.Health, mirrored.Health);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void TheLookAtLabelAClientDrawsForAMobReadsTheServersHealthEffectsAndChampion()
    {
        using var client = Connect("Watcher");
        var spawn = client.Server!.Value.Spawn;
        Assert.True(_world.Director.SpawnEntity("goblin", spawn + new Vector3(3f, -Camera.EyeHeight, 0f)));
        var served = Assert.Single(_world.Populations.Goblins);
        served.MakeChampion(ChampionTrait.Swift);
        served.RestoreState(served.MaxHealth - 3, 0f, Vector3.Zero);
        var slowness = StatusEffectRegistry.Require("slowness");
        Assert.True(served.Effects.Apply(slowness, 10f));

        var inbox = InboxOf(client);
        WaitForEntities(inbox, entities => entities.Exists(e => e.Kind == NetEntityKind.Goblin && e.Effects != 0));
        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.Goblin);

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var label = EntityLookLabel.For(Assert.Single(mirror.Populations.Goblins), null);
            var expected = EntityLookLabel.For(served, null);
            // The name (champion included), the attitude and trait line, and the effect icons are the server's own
            Assert.Equal(expected.Text, label.Text);
            Assert.Equal(expected.Detail, label.Detail);
            Assert.True((label.Effects & slowness.Bit) != 0);
            // The bar reads the wounded health the snapshot carried, over the champion's pool
            var bar = Assert.Single(label.Bars!);
            Assert.Equal(StationBarKind.Health, bar.Kind);
            Assert.Contains($"{carried.Health} / {served.MaxHealth}", bar.Label);
            Assert.InRange(bar.Fraction, 0f, 0.999f);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void SkyMobsReachTheClientsEntityListByKindAndAFlyerAtItsHeight()
    {
        using var client = Connect("Watcher");
        var spawn = client.Server!.Value.Spawn;
        var feet = spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        Assert.True(_world.Director.SpawnEntity(Galeraptor.EntityName, feet + new Vector3(3f, 12f, 0f)));
        Assert.True(_world.Director.SpawnEntity(Cloudgolem.EntityName, feet + new Vector3(-3f, 0f, 0f)));
        var flyer = Assert.Single(_world.Populations.SkyMobs, m => m is Galeraptor);

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 5
               && (inbox.Entities?.Exists(e => e.Kind == NetEntityKind.Galeraptor) != true
                   || !inbox.Entities.Exists(e => e.Kind == NetEntityKind.Cloudgolem)))
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }

        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.Galeraptor);
        Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.Cloudgolem);
        Assert.Equal(flyer.Position, carried.Position);

        // A client world mirrors both kinds, the flyer at the height the server flies it
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            Assert.Equal(flyer.Position.Y, Assert.Single(mirror.Populations.SkyMobs, m => m is Galeraptor).Position.Y);
            Assert.Single(mirror.Populations.SkyMobs, m => m is Cloudgolem);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ASkyMobKeepsTheTierItSpawnedWithOnTheClientWhereverItFlewSince()
    {
        // A sky mob's tier is read where it spawned, at the storey of that height; a client first seeing it elsewhere
        // (it climbed past a storey's line, or drifted out of its zone) still mirrors the server's tier and pool
        using var client = Connect("Watcher");
        var feet = client.Server!.Value.Spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        Assert.True(_world.Director.SpawnEntity(Galeraptor.EntityName, feet + new Vector3(3f, 12f, 0f)));
        var flyer = Assert.Single(_world.Populations.SkyMobs, m => m is Galeraptor);
        var spawnedTier = (flyer.Tier + 1) % (SkyZone.BigTier + 1);
        flyer.RestoreTier(spawnedTier);
        Assert.NotEqual(SkyDifficulty.TierAt(flyer.Position.X, flyer.Position.Y, flyer.Position.Z), flyer.Tier);

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 5 && inbox.Entities?.Exists(e => e.Kind == NetEntityKind.Galeraptor) != true)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var mirrored = Assert.Single(mirror.Populations.SkyMobs, m => m is Galeraptor);
            Assert.Equal(flyer.Tier, mirrored.Tier);
            Assert.Equal(flyer.MaxHealth, mirrored.MaxHealth);
            Assert.Equal(flyer.DangerTier, mirrored.DangerTier);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void AClientSeesTheRaptorsSwoopFeathersAndBoulderAndIsHitOnceByEach()
    {
        using var client = Connect("Duelist");
        var player = PlayerOf(client);
        player.Creative = false;
        player.Flying = false;
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var chunks = _world.GetChunkManager();
        Assert.True(_world.Director.SpawnEntity(Galeraptor.EntityName, arena.Eye + new Vector3(3f, 3f, 0f)));
        var raptor = (Galeraptor)Assert.Single(_world.Populations.SkyMobs, m => m is Galeraptor);
        var inbox = InboxOf(client);
        var feather = ContentRegistry.RequireItem(RaptorAttacks.FeatherItem).Id;
        var boulder = ContentRegistry.RequireItem(RaptorAttacks.BoulderItem).Id;
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;

            // Runs one attack to its end, standing still: what the client was sent on the way, and how often it was hurt
            (HashSet<RaptorPhase> Phases, HashSet<ushort> Flying, int Hurts) Run(RaptorAttack attack)
            {
                var phases = new HashSet<RaptorPhase>();
                var flying = new HashSet<ushort>();
                var hurts = 0;
                TickUntil(() => !raptor.IsEngaged, "the raptor never came free");
                player.Status.Heal(player.Status.Max);
                var health = player.Health;
                Assert.True(raptor.Begin(attack, player, chunks), $"the {attack} would not start");
                var sw = Stopwatch.StartNew();
                while (raptor.IsEngaged && sw.Elapsed.TotalSeconds < 40)
                {
                    Tick(0.02);
                    if (player.Health < health) hurts++;
                    health = player.Health;
                    if (inbox.Entities is not { } entities) continue;
                    mirror.ClientMirror.ApplyNetworkEntities(entities, player.Id);
                    foreach (var entry in entities)
                    {
                        if (entry.Kind == NetEntityKind.Projectile) flying.Add(entry.ItemId);
                        if (entry.Kind != NetEntityKind.Galeraptor) continue;
                        phases.Add((RaptorPhase)entry.ItemId);
                        // The client's own raptor shows the phase it was sent
                        var bird = (Galeraptor)Assert.Single(mirror.Populations.SkyMobs, m => m is Galeraptor);
                        Assert.Equal((RaptorPhase)entry.ItemId, bird.Phase);
                    }
                }
                Assert.False(raptor.IsEngaged, $"the {attack} never ended");
                Assert.False(player.IsDead);
                return (phases, flying, hurts);
            }

            var swoop = Run(RaptorAttack.Swoop);
            Assert.Contains(RaptorPhase.SwoopTell, swoop.Phases);
            Assert.Contains(RaptorPhase.Rake, swoop.Phases);
            Assert.Contains(RaptorPhase.SwoopLock, swoop.Phases);
            Assert.Equal(1, swoop.Hurts);

            var volley = Run(RaptorAttack.Volley);
            Assert.Contains(RaptorPhase.Volley, volley.Phases);
            Assert.Contains(feather, volley.Flying);
            Assert.Equal(1, volley.Hurts);

            var drop = Run(RaptorAttack.Boulder);
            Assert.Contains(RaptorPhase.BoulderCarry, drop.Phases);
            // What the client's crumbling rock is read from (RaptorEffects)
            Assert.Contains(RaptorPhase.BoulderAim, drop.Phases);
            Assert.Contains(boulder, drop.Flying);
            Assert.Equal(1, drop.Hurts);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ASandwormReachesTheClientsEntityListWithItsPhaseAndItsMirrorFollowsIt()
    {
        using var client = Connect("Watcher");
        var spawn = client.Server!.Value.Spawn;
        var feet = spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        Assert.True(_world.Director.SpawnEntity(Sandworm.EntityName, feet + new Vector3(10f, 0f, 0f)));
        var worm = Assert.Single(_world.Populations.Sandworms);

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 5 && inbox.Entities?.Exists(e => e.Kind == NetEntityKind.Sandworm) != true)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }

        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.Sandworm);
        Assert.Equal(worm.Position, carried.Position);
        Assert.Equal((int)worm.Phase, carried.Ammo);

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var copy = Assert.Single(mirror.Populations.Sandworms);
            Assert.True(copy.IsMirror);
            Assert.Equal(worm.Phase, copy.Phase);
            Assert.Equal(worm.Position, copy.Position);
            // The body arrives too, so the client draws the server's chain rather than one of its own
            var segments = inbox.Entities!.FindAll(e => e.Kind == NetEntityKind.SandwormSegment && e.Id == carried.Id);
            Assert.Equal(worm.Chain.Count - 1, segments.Count);
            foreach (var segment in segments)
                Assert.Equal(segment.Position, copy.Chain[segment.Ammo]);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void AMagmaElementalsFightReachesTheClientWhoseMirrorShowsTheSameStateClipAndMarks()
    {
        using var client = Connect("Challenger");
        var spawn = client.Server!.Value.Spawn;
        var feet = spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        // Outside any volcano it fights in a flat arena round where it is: the player stands on its ring
        Assert.True(_world.Director.SpawnEntity(MagmaElemental.EntityName, feet + new Vector3(5f, 0f, 0f)));
        var boss = Assert.IsType<MagmaElemental>(Assert.Single(_world.Populations.CaveMobs));

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        // The client's own snapshot is the thing waited for: a mark lives only a moment on the server, so asking the boss for
        // one in the same instant as the last snapshot would miss it whenever a pump lands between the two
        bool Marked() => inbox.Entities?.Exists(e => e.Kind == NetEntityKind.MagmaMark) == true;
        while (sw.Elapsed.TotalSeconds < 60 && !Marked())
        {
            _world.Update(0.05, null);
            _server.Pump(0.05);
            DrainAll();
        }
        Assert.True(Marked(), $"the client never heard of a mark: boss dormant {boss.Dormant}, dying {boss.IsDying}, listed {_world.Populations.CaveMobs.Contains(boss)}, attacks {boss.AttackCount}, at {boss.Position}, player dead {PlayerOf(client).IsDead} at {PlayerOf(client).Position}");

        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.MagmaElemental);
        var marks = inbox.Entities!.FindAll(e => e.Kind == NetEntityKind.MagmaMark);
        Assert.All(marks, m => Assert.Equal(carried.Id, m.Id));

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var copy = Assert.IsType<MagmaElemental>(Assert.Single(mirror.Populations.CaveMobs));
            // The snapshot's own state: awake, up, in its phase, doing the move the count names, over the same marks
            Assert.Equal(carried.ItemId, copy.PackNet());
            Assert.False(copy.Dormant);
            Assert.False(copy.IsSubmerged);
            Assert.Equal(carried.Ammo, copy.AttackCount);
            Assert.Equal(marks.Count, copy.Marks.Count);
            foreach (var entry in marks)
            {
                var sent = NetMagmaMark.Unpack(entry);
                var held = Assert.Single(copy.Marks, m => m.Id == sent.Id);
                Assert.Equal(sent, held);
                // What the client draws covers the ground the server will strike
                Assert.Equal(held.Covers(held.Center), sent.Covers(held.Center));
            }
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Theory]
    [InlineData(OldBloom.EntityName, NetEntityKind.OldBloom)]
    [InlineData(AntleredOne.EntityName, NetEntityKind.AntleredOne)]
    public void AGardenBosssFightReachesTheClientWhoseMirrorShowsTheSameStateClipAndMarks(string name, NetEntityKind kind)
    {
        using var client = Connect("Gardener");
        var player = PlayerOf(client);
        var feet = client.Server!.Value.Spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        var middle = feet + new Vector3(8f, 0f, 0f);
        Assert.True(_world.Populations.GardenBossManager!.TryRaise(name, new GardenArena(middle, 18f, 18f, (int)middle.Y + 17, [])));
        var boss = Assert.Single(_world.Populations.GardenBosses);

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        bool Marked() => inbox.Entities?.Exists(e => e.Kind == NetEntityKind.GardenMark) == true;
        while (sw.Elapsed.TotalSeconds < 60 && !Marked())
        {
            // Its blows would kill a player who stands still, and end the fight, before a busy machine's client has read
            // the first mark
            player.Status.Heal(player.Status.Max);
            _world.Update(0.05, null);
            _server.Pump(0.05);
            Thread.Sleep(1);
            DrainAll();
        }
        Assert.True(Marked(), $"the client never heard of a mark: boss dormant {boss.Dormant}, attacks {boss.AttackCount}, player dead {player.IsDead} at {player.Position}, boss at {boss.Position}, called {boss.Adds.Living}, creative {player.Creative}, health {player.Status.Health}");

        var carried = Assert.Single(inbox.Entities!, e => e.Kind == kind);
        var marks = inbox.Entities!.FindAll(e => e.Kind == NetEntityKind.GardenMark);
        Assert.All(marks, m => Assert.Equal(carried.Id, m.Id));

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var copy = Assert.Single(mirror.Populations.GardenBosses);
            Assert.Equal(boss.GetType(), copy.GetType());
            Assert.Equal(carried.ItemId, copy.PackNet());
            Assert.False(copy.Dormant);
            Assert.Equal(carried.Ammo, copy.AttackCount);
            Assert.Equal(carried.Health, copy.Health);
            // What the client draws covers the ground the server will strike
            Assert.Equal(marks.Select(m => NetGardenMark.Unpack(m)), copy.Marks);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ASandwormsRingReachesTheClientWhoseMirrorEruptsTheSameRing()
    {
        using var client = Connect("Prey");
        var spawn = client.Server!.Value.Spawn;
        var feet = spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        Assert.True(_world.Director.SpawnEntity(Sandworm.EntityName, feet + new Vector3(10f, 0f, 0f)));
        var worm = Assert.Single(_world.Populations.Sandworms);
        // The ring a circle ends in (the test world has no desert to circle in), closing on the player
        worm.Brain.StartRing(feet, 1.1f);
        var ring = Assert.IsType<SandRing>(worm.Brain.Ring);
        // One worm step turns it to face the gap, as the step a circle ends in does
        worm.Update(0.001f, null, (_, _) => (feet.Y, true));

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        bool Heard() => inbox.Entities?.Exists(e => e.Kind == NetEntityKind.Sandworm && e.Ammo == (int)SandwormPhase.Ring) == true;
        while (sw.Elapsed.TotalSeconds < 5 && !Heard())
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }
        Assert.True(Heard(), "the client never heard the ring phase");
        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.Sandworm);
        var center = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.SandwormTarget && e.Id == carried.Id);
        Assert.Equal(ring.Center, center.Position);

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var copy = Assert.Single(mirror.Populations.Sandworms);
            Assert.Equal(SandwormPhase.Ring, copy.Phase);

            // The mirror closes the same ring: its eruptions are the server ring's own points, gap and all
            var expected = new HashSet<Vector3>();
            for (var step = 0; step < ring.Steps; step++) expected.UnionWith(ring.RingAt(step));
            var seen = new HashSet<Vector3>();
            for (var t = 0f; t < 10f; t += 0.02f)
            {
                copy.AnimateMirrorFrame(0.02f, (_, _) => (ring.Center.Y, true));
                seen.UnionWith(copy.SandBursts);
            }
            Assert.NotEmpty(seen);
            Assert.All(seen, p => Assert.Contains(expected, e => Vector3.DistanceSquared(e, p) < 1e-4f));
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ASandwormsCallReachesTheClientWhoseMirrorBreaksTheSameMoundsOpen()
    {
        using var client = Connect("Prey");
        var feet = client.Server!.Value.Spawn - new Vector3(0f, Camera.EyeHeight, 0f);
        Assert.True(_world.Director.SpawnEntity(Sandworm.EntityName, feet + new Vector3(10f, 0f, 0f)));
        var worm = Assert.Single(_world.Populations.Sandworms);
        // Driven by hand: the test world has no desert to hunt in
        worm.Brain.SkipThump();
        worm.Brain.CanCall = true;
        worm.Brain.Order(SandwormPhase.Call);
        for (var i = 0; i < 10; i++) worm.Update(0.02f, feet, (_, _) => (feet.Y, true));
        Assert.Equal(SandwormPhase.Call, worm.Phase);
        var mounds = new List<Vector3>();
        ScarabMounds.Collect(worm.SurfacePoint, worm.SurfaceYaw, mounds);

        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        bool Heard() => inbox.Entities?.Exists(e => e.Kind == NetEntityKind.Sandworm && e.Ammo == (int)SandwormPhase.Call) == true;
        while (sw.Elapsed.TotalSeconds < 5 && !Heard())
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }
        Assert.True(Heard(), "the client never heard the call");

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var copy = Assert.Single(mirror.Populations.Sandworms);
            Assert.Equal(SandwormPhase.Call, copy.Phase);
            var seen = new List<Vector3>();
            for (var t = 0f; t < SandwormConfig.CallSeconds; t += 0.02f)
            {
                copy.AnimateMirrorFrame(0.02f, (_, _) => (feet.Y, true));
                seen.AddRange(copy.SandBursts);
            }
            Assert.Equal(mounds.Count, seen.Count);
            for (var i = 0; i < mounds.Count; i++) Assert.True(Vector3.Distance(mounds[i], seen[i]) < 0.01f);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void AClientSeesATowerDoorOpenOnceItsFloorIsCleared()
    {
        using var client = Connect("Climber");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var inbox = InboxOf(client);

        // A one-floor tower around the arena: its band holds the arena's rows, a pile beside the player and a
        // two-cell door in front of it
        var door = new[] { (arena.X + 2, arena.Y, arena.Z), (arena.X + 2, arena.Y + 1, arena.Z) };
        var pile = (arena.X - 2, arena.Y, arena.Z);
        var record = TowerRecord.Build((900, 900), arena.X, arena.Z, 8,
            [(arena.Y - 1, arena.Y + 4, (IReadOnlyList<(int X, int Y, int Z)>)[pile], door)], hasSite: false);
        _world.Landmarks.Towers.Track(record);
        foreach (var (x, y, z) in door)
            SetCell(new Vector3(x, y, z), TowerPalette.DoorBlock);

        bool Broadcasts(int from, (int X, int Y, int Z) cell, ushort id) =>
            inbox.Broadcast.Skip(from).Any(c => c.X == cell.X && c.Y == cell.Y && c.Z == cell.Z && c.Id == id);

        // The closed door reaches the client (pumping the server only, so the pile never wakes)
        var sw = Stopwatch.StartNew();
        while (!door.All(d => Broadcasts(0, d, TowerPalette.DoorBlock)) && sw.Elapsed.TotalSeconds < 10)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }
        Assert.True(door.All(d => Broadcasts(0, d, TowerPalette.DoorBlock)), "the door never reached the client");

        // Clearing the floor opens its door: the world writes the door cells to air and the client is told
        var seen = inbox.Broadcast.Count;
        Assert.True(_world.Landmarks.ClearTowerFloor(new Vector3(arena.X + 0.5f, arena.Y + 1f, arena.Z + 0.5f), 0));
        sw.Restart();
        while (!door.All(d => Broadcasts(seen, d, 0)) && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.True(door.All(d => Broadcasts(seen, d, 0)), "the opened door never reached the client");
        Assert.True(record.Floors[0].DoorOpen);

        // A station frame sent after the door opened carries it to the client's mirror
        inbox.Stations = null;
        sw.Restart();
        while (inbox.Stations == null && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.NotNull(inbox.Stations);

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            // ClientSession hands ApplyNetworkStations a reader already past the message byte
            using var reader = new PacketReader(inbox.Stations!);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            var copy = mirror.Landmarks.Towers.RecordAt(arena.X, arena.Z);
            Assert.NotNull(copy);
            Assert.True(copy!.Floors[0].DoorOpen);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void HellMobsReachTheClientsEntityListAndItsMirrorKeepsTheirLayerAndAttacks()
    {
        using var client = Connect("Watcher");
        var spawn = client.Server!.Value.Spawn;
        // Straight under the player (the despawn rule is horizontal), deep enough to be a scaled layer
        var deep = new Vector3(spawn.X, HellLayers.Top(3) - 20,
            spawn.Z);
        Assert.True(_world.Director.SpawnEntity(Hellbrute.EntityName, deep + new Vector3(3f, 0f, 0f)));
        Assert.True(_world.Director.SpawnEntity(Cinderwitch.EntityName, deep + new Vector3(-3f, 0f, 0f)));
        var brute = Assert.IsType<Hellbrute>(Assert.Single(_world.Populations.HellMobs, m => m is Hellbrute));
        var caster = Assert.IsType<Cinderwitch>(Assert.Single(_world.Populations.HellMobs, m => m is Cinderwitch));
        Assert.True(brute.MaxHealth > EntityRegistry.Require(Hellbrute.EntityName).MaxHealth);
        brute.RestoreState(brute.MaxHealth - 5, 1.25f, Vector3.Zero);
        caster.RestoreState(caster.MaxHealth - 1, -0.5f, Vector3.Zero);
        // Stands in for three swings the server simulated: the counter its entry carries
        brute.MirrorAttackCount(3);

        var inbox = InboxOf(client);
        WaitForEntities(inbox, entities => entities.Exists(e => e.Kind == NetEntityKind.Hellbrute && e.Ammo == 3)
                                           && entities.Exists(e => e.Kind == NetEntityKind.Cinderwitch));
        foreach (var mob in new RealmMob[] { brute, caster })
        {
            var kind = mob is Hellbrute ? NetEntityKind.Hellbrute : NetEntityKind.Cinderwitch;
            var carried = Assert.Single(inbox.Entities!, e => e.Kind == kind);
            Assert.Equal(mob.Position, carried.Position);
            Assert.Equal(mob.Health, carried.Health);
            Assert.Equal(mob.Facing, carried.Yaw);
        }

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var mirroredBrute = Assert.IsType<Hellbrute>(Assert.Single(mirror.Populations.HellMobs, m => m is Hellbrute));
            var mirroredCaster = Assert.IsType<Cinderwitch>(Assert.Single(mirror.Populations.HellMobs, m => m is Cinderwitch));
            // The layer follows from where the mirror stands, so the scaled pool and the wound match the server's
            Assert.Equal(brute.MaxHealth, mirroredBrute.MaxHealth);
            Assert.Equal(caster.MaxHealth, mirroredCaster.MaxHealth);
            Assert.Equal(brute.Health, mirroredBrute.Health);
            Assert.Equal(brute.Facing, mirroredBrute.Facing);
            Assert.False(mirroredBrute.Animation.IsPlaying(Hellbrute.MeleeClip));

            // The server starts another swing: the next snapshot makes the mirror play the brute's melee clip
            brute.MirrorAttackCount(4);
            WaitForEntities(inbox, entities => entities.Exists(e => e.Kind == NetEntityKind.Hellbrute && e.Ammo == 4));
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            Assert.True(mirroredBrute.Animation.IsPlaying(Hellbrute.MeleeClip));
            Assert.False(mirroredCaster.Animation.IsPlaying(Cinderwitch.CastClip));
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void SkeletonsReachTheClientsEntityListByKindWithTheirLook()
    {
        using var client = Connect("Archer");
        var spawn = client.Server!.Value.Spawn;
        // Straight under the player (the despawn rule is horizontal) and far below it, so it never reaches the player
        var deep = new Vector3(spawn.X, spawn.Y - 200f, spawn.Z + 3f);
        Assert.True(_world.Director.SpawnEntity(Skeleton.EntityName, deep));
        var skeleton = Assert.Single(_world.Populations.Skeletons);
        skeleton.RestoreState(skeleton.MaxHealth - 3, 0.5f, Vector3.Zero);
        // Stands in for the attacks the server simulated: the counter its entry carries
        skeleton.MirrorAttackCount(3);

        var inbox = InboxOf(client);
        WaitForEntities(inbox, entities => entities.Exists(e => e.Kind == NetEntityKind.Skeleton && e.Ammo == 3));
        // Sent as a skeleton (never under the switch's goblin default), its role and outfit in the item id
        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.Skeleton);
        Assert.Equal(Skeleton.PackLook(skeleton.Role, skeleton.Outfit), carried.ItemId);
        Assert.Equal(skeleton.Health, carried.Health);

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var mirrored = Assert.Single(mirror.Populations.Skeletons);
            Assert.Equal(skeleton.Role, mirrored.Role);
            Assert.Equal(skeleton.Outfit, mirrored.Outfit);
            Assert.Equal(skeleton.MaxHealth, mirrored.MaxHealth);
            Assert.Equal(skeleton.Health, mirrored.Health);
            // The first count only sets: an attack already under way when first seen is not replayed
            Assert.False(mirrored.Animation.IsPlaying(Skeleton.ShootClip));

            // The server shoots twice in a row: the count skips a melee and the mirror draws its bow
            skeleton.MirrorAttackCount(5);
            WaitForEntities(inbox, entities => entities.Exists(e => e.Kind == NetEntityKind.Skeleton && e.Ammo == 5));
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            Assert.True(mirrored.Animation.IsPlaying(Skeleton.ShootClip));
            Assert.False(mirrored.Animation.IsPlaying(Skeleton.MeleeClip));
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void CaveMobsReachTheClientsEntityListByKindAndAMirrorKeepsItsTierPool()
    {
        using var client = Connect("Delver");
        var spawn = client.Server!.Value.Spawn;
        // Straight under the player (the despawn rule is horizontal) and far below it, so it never reaches the player
        var deep = new Vector3(spawn.X, spawn.Y - 200f, spawn.Z + 3f);
        Assert.True(_world.Director.SpawnEntity(Sporeling.EntityName, deep, tier: 3));
        var sporeling = Assert.IsType<Sporeling>(Assert.Single(_world.Populations.CaveMobs));
        Assert.Equal(3, sporeling.Tier);
        sporeling.RestoreState(sporeling.MaxHealth - 2, 0.5f, Vector3.Zero);
        // Stands in for the attacks the server simulated: the counter its entry carries
        sporeling.MirrorAttackCount(2);

        var inbox = InboxOf(client);
        WaitForEntities(inbox, entities => entities.Exists(e => e.Kind == NetEntityKind.Sporeling && e.Ammo == 2));
        // Sent as a sporeling (never under the switch's goblin default), its tier in the item id
        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.Sporeling);
        Assert.Equal(sporeling.Tier, carried.ItemId);
        Assert.Equal(sporeling.Health, carried.Health);

        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var mirrored = Assert.IsType<Sporeling>(Assert.Single(mirror.Populations.CaveMobs));
            Assert.Equal(sporeling.Tier, mirrored.Tier);
            Assert.Equal(sporeling.MaxHealth, mirrored.MaxHealth);
            Assert.Equal(sporeling.Health, mirrored.Health);
            Assert.False(mirrored.Animation.IsPlaying(Sporeling.MeleeClip));

            // The server bursts: the count moves and the mirror plays its melee
            sporeling.MirrorAttackCount(3);
            WaitForEntities(inbox, entities => entities.Exists(e => e.Kind == NetEntityKind.Sporeling && e.Ammo == 3));
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            Assert.True(mirrored.Animation.IsPlaying(Sporeling.MeleeClip));
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    // A one-floor tower whose roof altar stands in the arena's front cell (the altar block written there), its door
    // open or held shut by an owed skeleton nothing can raise (it has no piles)
    private TowerRecord AltarTower(Arena arena, bool cleared)
    {
        var record = TowerRecord.Build((901, 901), (int)arena.Front.X, (int)arena.Front.Z, 8,
            [(arena.Y - 5, arena.Y, (IReadOnlyList<(int X, int Y, int Z)>)[], (IReadOnlyList<(int X, int Y, int Z)>)[])],
            hasSite: false);
        Assert.Equal(((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z), record.AltarCell);
        if (cleared) record.Floors[0].DoorOpen = true;
        else record.Floors[0].OwedPiles.Add(arena.Front);
        _world.Landmarks.Towers.Track(record);
        SetCell(arena.Front, TowerPalette.AltarBlock);
        return record;
    }

    [Fact]
    public void ATowerKeepsSixSkeletonsAliveForOnePlayerAndRoomForMoreWhenASecondComes()
    {
        using var first = Connect("Vanguard");
        var arena = PrepareArena(first.Server!.Value.Spawn);

        // A one-floor tower over the arena whose six pile spots lay out more piles than two players' limit, every pile
        // alarmed so it rises as soon as the tower has room
        var spots = new List<(int X, int Y, int Z)>();
        foreach (var dx in new[] { -2, 2 })
        foreach (var dz in new[] { -2, 0, 2 })
            spots.Add((arena.X + dx, arena.Y, arena.Z + dz));
        var record = TowerRecord.Build((900, 900), arena.X, arena.Z, 8,
            [(arena.Y - 1, arena.Y + 4, (IReadOnlyList<(int X, int Y, int Z)>)spots, [])], hasSite: false);
        _world.Landmarks.Towers.Track(record);
        var floor = record.Floors[0];
        Assert.True(floor.Piles.Length > TowerRules.LivingLimit(2), "more piles than two players' limit");
        foreach (var pile in floor.Piles) pile.Alarmed = true;
        int Living() => _world.Populations.Skeletons.Count(s => !s.IsDying && !s.IsDead);

        TickUntil(() => Living() >= TowerRules.LivingLimit(1), "the first wave");
        for (var i = 0; i < 20; i++) Tick(0.05);
        Assert.Equal(TowerRules.LivingLimit(1), Living());

        // A second player near the tower makes room for more, and no more than that
        using var second = Connect("Rearguard");
        Assert.True(TowerRules.PlayerNear(second.Server!.Value.Spawn, record.CenterX, record.CenterZ, record.OuterRadius));
        TickUntil(() => Living() >= TowerRules.LivingLimit(2), "the second wave");
        for (var i = 0; i < 20; i++) Tick(0.05);
        Assert.Equal(TowerRules.LivingLimit(2), Living());
        Assert.True(TowerRules.LivingLimit(2) > TowerRules.LivingLimit(1));

        // What is over the limit waits as piles, so the floor stays shut, and both clients see the same skeletons
        Assert.Equal(floor.Piles.Length - Living(), floor.CountPilesLeft());
        Assert.False(floor.DoorOpen);
        foreach (var client in new[] { first, second })
            WaitForEntities(InboxOf(client),
                entities => entities.Count(e => e.Kind == NetEntityKind.Skeleton) == TowerRules.LivingLimit(2));
    }

    [Fact]
    public void AClientRaisesTheSkeletonKingFromAClearedTowersAltar()
    {
        using var client = Connect("Challenger");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var inbox = InboxOf(client);
        var record = AltarTower(arena, cleared: true);

        // The client's right-click is only its usual Use intent: the server's replay claims the altar and begins
        var seq = SendWorld(client, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front));
        AwaitResult(client, seq);
        Assert.NotEqual(TowerAltarState.Dormant, record.AltarState);

        // Once the ritual has run its course the king rises, and the client's EntityList carries it by kind
        var sw = Stopwatch.StartNew();
        while (!(inbox.Entities?.Exists(e => e.Kind == NetEntityKind.SkeletonKing) ?? false)
               && sw.Elapsed.TotalSeconds < MobConfig.SkeletonKingRitualSeconds + 15)
            Tick(0.05);
        var carried = Assert.Single(inbox.Entities!, e => e.Kind == NetEntityKind.SkeletonKing);
        var king = Assert.Single(_world.Populations.SkeletonKings);
        Assert.Equal(record.Key, king.Home.Tower);
        Assert.Equal(TowerAltarState.Awake, record.AltarState);
        Assert.InRange(carried.ItemId, 1, 3);

        // The client mirrors it as a boss, and a station frame tells its tower record the king walks
        inbox.Stations = null;
        sw.Restart();
        while (inbox.Stations == null && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.NotNull(inbox.Stations);
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var mirrored = Assert.Single(mirror.Populations.SkeletonKings);
            Assert.True(mirrored.IsBoss);
            Assert.Equal(carried.ItemId, mirrored.Phase);
            mirror.Director.RefreshMobs();
            Assert.NotNull(BossSelection.Nearest(mirror.Mobs, mirrored.Position));
            // ...so the client, too, shows the bar alone and no look-at label of its own
            Assert.Empty(EntityLookLabel.For(mirrored, null, BossSelection.Shown(mirror.Mobs, mirrored.Position)).Text);

            using var reader = new PacketReader(inbox.Stations!);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            var copy = mirror.Landmarks.Towers.RecordAt(record.CenterX, record.CenterZ);
            Assert.NotNull(copy);
            Assert.Equal(TowerAltarState.Awake, copy!.AltarState);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ASealedAltarRaisesNothingForAClient()
    {
        using var client = Connect("Hasty");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var inbox = InboxOf(client);
        var record = AltarTower(arena, cleared: false);

        var seq = SendWorld(client, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front));
        AwaitResult(client, seq);
        // Well past the ritual's length: the seals hold, so nothing began and no king rose
        for (var t = 0f; t < MobConfig.SkeletonKingRitualSeconds + 1f; t += 0.05f)
            Tick(0.05);
        Assert.False(record.Floors[0].DoorOpen);
        Assert.Equal(TowerAltarState.Dormant, record.AltarState);
        Assert.Empty(_world.Populations.SkeletonKings);
        Assert.False(inbox.Entities?.Exists(e => e.Kind == NetEntityKind.SkeletonKing) ?? false);
    }

    // Pumps the server until the newest EntityList the inbox holds satisfies the condition, or five seconds pass
    private void WaitForEntities(Inbox inbox, Predicate<List<NetEntity>> ready)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 5 && (inbox.Entities == null || !ready(inbox.Entities)))
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }
        Assert.True(inbox.Entities != null && ready(inbox.Entities), "the expected EntityList never arrived");
    }

    [Fact]
    public void AnIntentAimedFromWhereThePlayerIsNotIsRefused()
    {
        using var client = Connect("Teleporter");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        SetCell(arena.Front, Dirt);

        // The same break, claimed from an eye far from the player's authoritative position
        var far = arena.Eye + new Vector3(0f, NetworkConfig.NetMaxIntentEyeDriftBlocks * 3f, 0f);
        var seq = SendWorld(client, WorldIntent.BreakComplete(far, Vector3.Normalize(arena.Front + new Vector3(0.5f) - far),
            arena.Front));
        Assert.False(AwaitResult(client, seq));
        Assert.Equal(Dirt, CellAt(arena.Front).Id);

        // A replayed sequence id is refused too, whatever it asks
        _server.Operators.Add(client.PlayerName);
        SendModes(client, NetPlayerFlags.Creative);
        PumpFor(0.05);
        var replay = InboxOf(client).Seq;
        using (var writer = new PacketWriter(NetMessage.WorldIntent))
        {
            WorldIntentCodec.Write(writer, replay, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
            client.Send(writer.ToArray());
        }
        PumpFor(0.2);
        Assert.Equal(Dirt, CellAt(arena.Front).Id);

        // The same creative break under a fresh id goes through
        var fresh = SendWorld(client, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(client, fresh));
        Assert.Equal(0, CellAt(arena.Front).Id);
    }

    [Fact]
    public void AJoiningPlayerIsToldItsHealth()
    {
        using var client = Connect("Newcomer");
        var inbox = InboxOf(client);
        var sw = Stopwatch.StartNew();
        while (inbox.Health == null && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            inbox.Drain(client);
        }

        // Without anything having happened to it yet: the server's own pool, a fresh player's full one
        Assert.NotNull(inbox.Health);
        Assert.Equal(PlayerOf(client).Health, inbox.Health);
        Assert.Equal(PlayerHealth.MaxHealth, inbox.Health);
        Assert.False(inbox.Dead);
    }

    [Fact]
    public void AServerAppliedEffectReachesTheClientsStatus()
    {
        using var client = Connect("Kindling");
        var player = PlayerOf(client);
        player.Creative = false;
        player.Flying = false;
        var inbox = InboxOf(client);
        var burning = StatusEffectRegistry.Require("burning");

        Assert.True(StatusEffects.Apply(player, burning.Name));
        var sw = Stopwatch.StartNew();
        while ((inbox.EffectMask & burning.Bit) == 0 && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);

        // The status the server sent carries the effect the server applied, and only what it holds
        Assert.NotEqual(0u, inbox.EffectMask & burning.Bit);
        Assert.Equal(player.Effects.Mask, inbox.EffectMask);
    }

    // The eye of a body standing on the surface of the nearest column of `biome` to the spawn
    private static Vector3 SurfaceEyeIn(VoxelEngine.WorldGen.Biome biome)
    {
        for (var r = 0; r < 4000; r += 48)
        for (var a = 0; a < 16; a++)
        {
            var x = (int)(r * MathF.Cos(a * MathF.PI / 8f));
            var z = (int)(r * MathF.Sin(a * MathF.PI / 8f));
            if (VoxelEngine.WorldGen.TerrainGenerator.BiomeAt(x, z) != biome) continue;
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
            // Dry land: a body in water would cool or chill by the water's rule instead
            if (column.Biomes[i] == biome && column.Heights[i] > WorldGenerationConfig.SeaLevel + 2)
                return new Vector3(x + 0.5f, column.Heights[i] + 1 + Camera.EyeHeight, z + 0.5f);
        }
        Assert.Fail($"no {biome} column near the spawn");
        return default;
    }

    // Ticks until the chunk holding the eye's cell is loaded on the server (a teleport far away streams it in)
    private void AwaitChunkAt(Vector3 eye)
    {
        var chunks = _world.GetChunkManager();
        var sw = Stopwatch.StartNew();
        while (chunks.ChunkAt((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Y), (int)MathF.Floor(eye.Z)) == null
               && sw.Elapsed.TotalSeconds < 90)
            Tick(0.05);
        Assert.NotNull(chunks.ChunkAt((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Y), (int)MathF.Floor(eye.Z)));
    }

    [Fact]
    public void TheColdBuildsOnTheServerAndItsClientSeesTheGaugeItsHitsAndItsSlowdown()
    {
        using var client = Connect("Shiver");
        var player = PlayerOf(client);
        player.Creative = false;
        player.Flying = false;
        var inbox = InboxOf(client);
        var frostburn = StatusEffectRegistry.Require(FrostVignette.FrostburnEffect);

        var eye = SurfaceEyeIn(VoxelEngine.WorldGen.Biome.Frozen);
        player.Teleport(eye);
        AwaitChunkAt(eye);

        // The gauge reaches the client while it builds; past the threshold the server's hits do too (a new hit count and
        // the health it took), never as the frostburn effect
        var mirror = new ClimateExposure();
        var sawBuilding = false;
        var hitsAtStart = inbox.ColdHits;
        var threshold = (int)(ClimateConfig.HurtThreshold * ClimateConfig.NetSteps);
        var sw = Stopwatch.StartNew();
        while ((inbox.ColdHits == hitsAtStart || inbox.Cold < threshold) && sw.Elapsed.TotalSeconds < 60)
        {
            Tick(0.25);
            sawBuilding |= inbox.Cold is > 0 && inbox.Cold < threshold;
            Assert.Equal(0u, inbox.EffectMask & frostburn.Bit);
        }
        mirror.SetNet(inbox.Heat, inbox.Cold, inbox.ColdHits);
        Assert.True(sawBuilding, $"the client never saw the cold gauge part-full (eye {eye}, cold {inbox.Cold}, " +
            $"server {player.Status.Exposure.Cold:0.00}, {sw.Elapsed.TotalSeconds:0}s)");
        Assert.True(mirror.ColdHurts);
        Assert.NotEqual(hitsAtStart, inbox.ColdHits);
        Assert.Equal(DamageSource.Cold, player.Status.LastSource);
        Assert.True(inbox.Health < player.Status.Max);
        // The client slows as the server judges its moves: from the same gauge
        Assert.True(mirror.MoveFactor < 1f);
        Assert.Equal(player.Status.Exposure.MoveFactor, mirror.MoveFactor);
    }

    [Fact]
    public void HellsHeatDrainsThePlayerOnTheServerAndItsClientSeesTheGauge()
    {
        using var client = Connect("Cinder");
        var player = PlayerOf(client);
        var inbox = InboxOf(client);
        // Hell is hot at any depth (this class's Legacy world has no charred land)
        var spawn = client.Server!.Value.Spawn;
        var eye = new Vector3(spawn.X, WorldGenerationConfig.HellTopY - 40, spawn.Z);
        player.Creative = true;
        player.Teleport(eye);
        AwaitChunkAt(eye);
        // Room to breathe, whatever hell has there, before anything can hurt the player
        SetCell(eye, BlockType.Air);
        SetCell(eye - Vector3.UnitY, BlockType.Air);
        player.Creative = false;
        player.Flying = false;

        // The haze builds on the client first; only past the threshold does the server drain, and the client sees both
        var threshold = (int)(ClimateConfig.HurtThreshold * ClimateConfig.NetSteps);
        var sawBuilding = false;
        var sw = Stopwatch.StartNew();
        while ((inbox.Heat < threshold || inbox.Health >= player.Status.Max) && sw.Elapsed.TotalSeconds < 60)
        {
            Tick(0.25);
            if (inbox.Heat is > 0 && inbox.Heat < threshold)
            {
                sawBuilding = true;
                Assert.Equal(player.Status.Max, inbox.Health);
            }
        }
        Assert.True(sawBuilding, "the client never saw the heat gauge part-full");
        Assert.True(inbox.Heat >= threshold);
        Assert.True(inbox.Health < player.Status.Max);
        Assert.Equal(player.Status.Health, inbox.Health);
    }

    [Fact]
    public void APlayersEffectsReachTheOtherClientsPlayerList()
    {
        using var kindling = Connect("Kindling");
        using var watcher = Connect("Watcher");
        var player = PlayerOf(kindling);
        player.Creative = false;
        player.Flying = false;
        var burning = StatusEffectRegistry.Require("burning");
        var inbox = InboxOf(watcher);

        Assert.True(StatusEffects.Apply(player, burning.Name));
        var sw = Stopwatch.StartNew();
        while ((!inbox.ListedEffects.TryGetValue("Kindling", out var mask) || (mask & burning.Bit) == 0)
               && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);

        // The others see what the server holds, so they can tint the body and shed the effect's particles
        Assert.Equal(player.Effects.Mask, inbox.ListedEffects["Kindling"]);
    }

    [Fact]
    public void DeathHoldsThePlayerUntilARespawnIntentReturnsItHome()
    {
        using var client = Connect("Mortal");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        GrantAsSurvival(client, Dirt, 3);
        var player = PlayerOf(client);
        var home = arena.Eye + new Vector3(-2f, 0f, 1f);
        player.RespawnEye = home;
        var inbox = InboxOf(client);

        // A killing blow through the mob-hit sink; the client hears it is dead
        player.TakeHit(PlayerHealth.MaxHealth, HitKind.Melee, Vector3.Zero, 0f, 0f);
        var sw = Stopwatch.StartNew();
        while (!inbox.Dead && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);
        Assert.True(inbox.Dead, "the client was never told it died");
        var corpse = player.Position;

        // Dead, it acts on nothing: the very placement a living player makes is refused and spends nothing
        var place = SendWorld(client, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.False(AwaitResult(client, place));
        Assert.Equal(0, CellAt(arena.FloorAhead + Vector3.UnitY).Id);
        Assert.Equal(3, player.Inventory.CountFor(Dirt));

        // ...and its states no longer move it
        SendState(client, corpse + new Vector3(1f, 0f, 0f), NetPlayerFlags.None);
        PumpFor(0.1);
        Assert.Equal(corpse, player.Position);

        // A respawn from an eye that drifted past the intent eye rule (the corpse kept falling on the
        // client) is still accepted, and brings the player back home at full health
        var drifted = corpse - new Vector3(0f, NetworkConfig.NetMaxIntentEyeDriftBlocks + 5f, 0f);
        Assert.False(NetValidation.EyeWithin(corpse, drifted, NetworkConfig.NetMaxIntentEyeDriftBlocks));
        var respawn = SendWorld(client, WorldIntent.Respawn(drifted, -Vector3.UnitY));
        Assert.True(AwaitResult(client, respawn));
        Assert.Contains(inbox.PlayerCorrections, c => c.Eye == home);
        Assert.Equal(home, player.Position);
        Assert.False(inbox.Dead);
        Assert.Equal(PlayerHealth.MaxHealth, inbox.Health);
        Assert.Equal(player.Health, inbox.Health);

        // Alive, there is nothing to respawn from: a second respawn is refused and moves nothing
        var corrections = inbox.PlayerCorrections.Count;
        var again = SendWorld(client, WorldIntent.Respawn(home, -Vector3.UnitY));
        Assert.False(AwaitResult(client, again));
        Assert.Equal(corrections, inbox.PlayerCorrections.Count);
        Assert.Equal(home, player.Position);
    }

    [Fact]
    public void AnIllegalMoveIsCorrectedAndStatesAreIgnoredUntilTheAck()
    {
        using var client = Connect("Walker");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var manager = _world.GetChunkManager();
        var inbox = InboxOf(client);

        // Settle on the arena floor a hair above its top, where the client's physics rests a body
        var start = new Vector3(arena.Eye.X, arena.Y + Camera.EyeHeight + 0.01f, arena.Eye.Z);
        Assert.False(BodyCollision.BodyCollides(start, manager));
        SendState(client, start, NetPlayerFlags.None);
        var sw = Stopwatch.StartNew();
        while (PlayerOf(client).Position != start && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);
        Assert.Equal(start, PlayerOf(client).Position);

        // A two-high stone column ahead, and a state reporting the body inside it
        SetCell(arena.Front, Stone);
        SetCell(arena.Front - Vector3.UnitY, Stone);
        var inside = new Vector3(arena.Front.X + 0.5f, start.Y, arena.Front.Z + 0.5f);
        Assert.True(BodyCollision.BodyCollides(inside, manager));
        Tick(0.05);
        SendState(client, inside, NetPlayerFlags.None);
        sw.Restart();
        while (inbox.PlayerCorrections.Count == 0 && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);

        // Snapped back to where the player stood before the move
        var correction = Assert.Single(inbox.PlayerCorrections);
        Assert.Equal(start, correction.Eye);
        Assert.Equal(start, PlayerOf(client).Position);

        // A legal step the client sent before it applied the correction is ignored...
        var step = start + new Vector3(-0.4f, 0f, 0f);
        SendState(client, step, NetPlayerFlags.None);
        for (var i = 0; i < 6; i++)
            Tick(0.05);
        Assert.Equal(start, PlayerOf(client).Position);

        // ...and the same step acking the correction is taken, with no second correction
        SendState(client, step, NetPlayerFlags.None, correction.Seq);
        sw.Restart();
        while (PlayerOf(client).Position != step && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);
        Assert.Equal(step, PlayerOf(client).Position);
        Assert.Single(inbox.PlayerCorrections);
    }

    // Clears the cells over the arena's own cleared rows, so a jump that climbs past them meets no ceiling
    private void ClearHeadroom(int arenaX, int arenaY, int arenaZ)
    {
        var manager = _world.GetChunkManager();
        var top = arenaY + 7;
        bool Loaded() => Enumerable.Range(arenaY + 5, top - arenaY - 4)
            .All(y => manager.TryGetCell(arenaX, y, arenaZ, out _, out _));
        var sw = Stopwatch.StartNew();
        while (!Loaded() && sw.Elapsed.TotalSeconds < 60)
            Tick(0.05);
        Assert.True(Loaded(), "the headroom's chunks never loaded");
        for (var x = arenaX - 3; x <= arenaX + 3; x++)
        for (var y = arenaY + 5; y <= top; y++)
        for (var z = arenaZ - 3; z <= arenaZ + 3; z++)
            SetCell(new Vector3(x, y, z), 0);
    }

    // Stands the client's body at an eye the server then holds too
    private void SettleAt(NetworkClient client, Vector3 eye)
    {
        var player = PlayerOf(client);
        SendState(client, eye, NetPlayerFlags.None);
        var sw = Stopwatch.StartNew();
        while (player.Position != eye && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);
        Assert.Equal(eye, player.Position);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASprungJumpIsCorrectedOnlyWithoutTheSpringBoots(bool worn)
    {
        using var client = Connect("Springer");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var inbox = InboxOf(client);
        var player = PlayerOf(client);
        ClearHeadroom(arena.X, arena.Y, arena.Z);
        var resting = arena.Y + 0.01f;
        var start = new Vector3(arena.Eye.X, resting + Camera.EyeHeight, arena.Eye.Z);
        SettleAt(client, start);
        if (worn)
        {
            var boots = ContentRegistry.RequireItem("spring_boots").Id;
            Assert.True(player.Inventory.Add(boots));
            Assert.True(player.Inventory.Equipment.TryEquipAuto(
                player.Inventory.GearEntries().Last(e => e.ItemId == boots).InstanceId));
        }

        // The arc of one sprung jump, two in a row, each state judged before the next goes out
        var speed = PlayerPhysics.JumpSpeed * PlayerPhysics.GearJumpFactor(true);
        var dt = (float)NetworkConfig.NetPlayerStateSeconds;
        var airtime = 2f * speed / PlayerPhysics.Gravity;
        for (var jump = 0; jump < 2; jump++)
        for (var t = 0f; t <= airtime + 2f * dt; t += dt)
        {
            var feet = MathF.Max(0f, speed * t - 0.5f * PlayerPhysics.Gravity * t * t);
            var before = player.LastStateAt;
            SendState(client, start + new Vector3(0f, feet, 0f), feet > 0f ? NetPlayerFlags.Airborne : NetPlayerFlags.None);
            Tick(dt);
            var sw = Stopwatch.StartNew();
            while (player.LastStateAt == before && sw.Elapsed.TotalSeconds < 5)
            {
                _server.Pump(0);
                Thread.Sleep(2);
                DrainAll();
            }
        }

        if (worn) Assert.Empty(inbox.PlayerCorrections);
        else Assert.NotEmpty(inbox.PlayerCorrections);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AWearersDoubleJumpIsNeverCorrectedButASecondAirHopIs(int deliveryWaitPumps)
    {
        using var client = Connect("Hopper");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var inbox = InboxOf(client);
        var player = PlayerOf(client);
        ClearHeadroom(arena.X, arena.Y, arena.Z);

        // Settle on the arena floor where the client's physics rests a body
        var resting = arena.Y + 0.01f;
        var start = new Vector3(arena.Eye.X, resting + Camera.EyeHeight, arena.Eye.Z);
        SettleAt(client, start);
        var sw = Stopwatch.StartNew();

        // Wear the cloud boots (equipment is the server's own)
        var boots = ContentRegistry.RequireItem("cloud_boots").Id;
        Assert.True(player.Inventory.Add(boots));
        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(e => e.ItemId == boots).InstanceId));
        Assert.Equal(1, player.AirJumps);

        const float up = PlayerPhysics.JumpSpeed / PlayerPhysics.Gravity;
        var dt = (float)NetworkConfig.NetPlayerStateSeconds;

        // The feet of a body jumping at each launch moment (from wherever it is then), resting on the floor
        float FeetAt(float t, float[] launches)
        {
            var feet = resting;
            var since = 0f;
            var speed = 0f;
            foreach (var at in launches)
            {
                if (at > t) break;
                feet = MathF.Max(resting, feet + speed * (at - since) - 0.5f * PlayerPhysics.Gravity * (at - since) * (at - since));
                since = at;
                speed = PlayerPhysics.JumpSpeed;
            }
            return MathF.Max(resting, feet + speed * (t - since) - 0.5f * PlayerPhysics.Gravity * (t - since) * (t - since));
        }

        // One state at a time, each pumped until the server has judged it
        void Send(float feet)
        {
            var before = player.LastStateAt;
            var eye = new Vector3(start.X, feet + Camera.EyeHeight, start.Z);
            var wait = Stopwatch.StartNew();
            var pumps = 0;
            while (player.LastStateAt == before && wait.Elapsed.TotalSeconds < 5)
            {
                // Exercise both immediate sends and a state delayed behind empty transport pumps.
                if (pumps++ == deliveryWaitPumps)
                    SendState(client, eye, feet > resting ? NetPlayerFlags.Airborne : NetPlayerFlags.None);
                // The trajectory advances one dt per sample. Delivery waits must not stretch
                // that sample into extra simulation time and turn its legal climb into a hover.
                if (pumps == 1)
                    Tick(dt);
                else
                {
                    _server.Pump(0);
                    Thread.Sleep(2);
                    DrainAll();
                }
            }
            Assert.NotEqual(before, player.LastStateAt);
            Assert.Equal((double)dt, player.LastStateAt - before, 6);
        }

        // A ground jump and one air hop at its apex, down to the floor again: never corrected
        for (var t = 0f; t <= 4f * up + 0.2f; t += dt)
            Send(FeetAt(t, [0f, up]));
        Assert.Empty(inbox.PlayerCorrections);
        Assert.Equal(resting, player.Position.Y - Camera.EyeHeight, 3);

        // A second air hop at the next apex: corrected
        for (var t = 0f; t <= 4f * up && inbox.PlayerCorrections.Count == 0; t += dt)
            Send(FeetAt(t, [0f, up, 2f * up]));
        sw.Restart();
        while (inbox.PlayerCorrections.Count == 0 && sw.Elapsed.TotalSeconds < 15)
            Tick(dt);
        Assert.NotEmpty(inbox.PlayerCorrections);
    }

    [Fact]
    public void ALegalWalkAcrossTheArenaIsNeverCorrected()
    {
        using var client = Connect("Walker");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var inbox = InboxOf(client);

        // Back and forth along the cleared row at walking pace (a state every 50 ms) for 2 s,
        // never leaving the cleared cells
        var stride = PlayerPhysics.BaseSpeed * (float)NetworkConfig.NetPlayerStateSeconds;
        var offset = 0f;
        var direction = 1f;
        var last = arena.Eye;
        for (var t = 0.0; t < 2.0; t += NetworkConfig.NetPlayerStateSeconds)
        {
            if (MathF.Abs(offset + direction * stride) > 2f)
                direction = -direction;
            offset += direction * stride;
            last = arena.Eye + new Vector3(offset, 0f, 0f);
            SendState(client, last, NetPlayerFlags.None);
            Tick(NetworkConfig.NetPlayerStateSeconds);
        }

        var sw = Stopwatch.StartNew();
        while (PlayerOf(client).Position != last && sw.Elapsed.TotalSeconds < 15)
            Tick(0.05);
        Assert.Equal(last, PlayerOf(client).Position);
        Assert.Empty(inbox.PlayerCorrections);
    }

    [Fact]
    public void TheCosmeticFloatingFlagReachesTheOtherClientsUntouched()
    {
        using var floater = Connect("Floater");
        using var watcher = Connect("Watcher");
        var watching = InboxOf(watcher);
        const NetPlayerFlags floating = NetPlayerFlags.Swimming | NetPlayerFlags.Floating;

        // The server records the flags byte as sent and rebroadcasts it in the player list, so a bit
        // newer than another client's reader (the surface float) is neither refused nor stripped
        var sw = Stopwatch.StartNew();
        while ((!watching.ListedFlags.TryGetValue("Floater", out var listed) || listed != floating)
               && sw.Elapsed.TotalSeconds < 15)
        {
            SendModes(floater, floating);
            PumpFor(0.05);
            DrainAll();
        }

        Assert.Equal(floating, watching.ListedFlags["Floater"]);
        Assert.Equal(NetworkStatus.Handshaken, floater.Status);
    }

    // Casts (MG-4)

    /// <summary>The casts the world's effect hook saw, and the caster's mana right after the last spend.</summary>
    private sealed class CastLog
    {
        public readonly List<SpellCast> Fired = [];
        public float ManaAtSpend = float.NaN;
    }

    // The effect fires right after the spend, so the pool read there is exactly what the cast billed,
    // before any regeneration of the following ticks
    private CastLog RecordCasts()
    {
        var log = new CastLog();
        _world.Caster.Effect = cast =>
        {
            log.Fired.Add(cast);
            log.ManaAtSpend = cast.Caster.Health!.Mana.Current;
        };
        return log;
    }

    /// <summary>
    /// Puts a new <paramref name="staffName"/> in the player's hand with a valid recipe bound in slot 0,
    /// on the test thread between pumps, and returns what a cast of it compiles to.
    /// </summary>
    private static SpellStats GiveBoundStaff(ServerPlayer player, string staffName, out StaffItem staff)
    {
        StaffFixture.Hold(player.Inventory, staffName, out staff, out var stack);
        return StaffFixture.Bind(staff, stack, 0, out _);
    }

    [Fact]
    public void ACastWithoutAStaffIsRefusedAndSpendsNothing()
    {
        using var client = Connect("Mage");
        var player = PlayerOf(client);
        var log = RecordCasts();

        var seq = SendWorld(client, WorldIntent.Cast(client.Server!.Value.Spawn, -Vector3.UnitZ, 0));
        Assert.False(AwaitResult(client, seq));
        Assert.Empty(log.Fired);
        Assert.Equal(player.Status.Mana.Max, player.Status.Mana.Current);
    }

    [Fact]
    public void ACastIsShownToThePlayersNearItAndItsFirstStageNotSentBackToTheCaster()
    {
        using var mage = Connect("Mage");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(mage.Server!.Value.Spawn);
        var player = PlayerOf(mage);
        StaffFixture.Hold(player.Inventory, "wooden_staff", out var staff, out var stack);
        // A beam with a burst: the laser and landing are the caster's own prediction, the burst is everyone's
        StaffFixture.Bind(staff, stack, 0,
        [
            SpellPartRegistry.Require(SpellPartKind.Element, "fire"),
            SpellPartRegistry.Require(SpellPartKind.Shape, "beam"),
            SpellPartRegistry.Require(SpellPartKind.Trigger, "burst"),
        ]);
        _world.Caster.FizzleRoll = static () => 1f;

        var seq = SendWorld(mage, WorldIntent.Cast(arena.Eye, arena.AimAtFloorAhead, 0));
        Assert.True(AwaitResult(mage, seq));
        PumpFor(0.2);
        DrainAll();

        var seen = InboxOf(watcher).SpellFx;
        // A held beam's laser is no effect: the others draw it from the channel the player list shows
        Assert.DoesNotContain(seen, fx => fx.Kind == SpellFxKind.Beam);
        Assert.Contains(seen, fx => fx.Kind == SpellFxKind.Impact);
        Assert.Contains(seen, fx => fx.Kind == SpellFxKind.Ring);
        // The others see the burst at the staff in the element's color; the caster drew its own
        var cast = Assert.Single(seen, fx => fx.Kind == SpellFxKind.Cast);
        Assert.False(cast.Fizzled);
        // It names the caster, whose drawn staff the watcher bursts it at
        Assert.Equal(player.Id, cast.CasterId);
        var fire = SpellSparks.ColorOf(SpellPartRegistry.Require(SpellPartKind.Element, "fire"));
        Assert.True(Vector3.Distance(fire, cast.ColorSrgb) < 0.01f, $"cast burst {cast.ColorSrgb}, fire {fire}");
        var own = InboxOf(mage).SpellFx;
        Assert.DoesNotContain(own, fx => fx.Kind is SpellFxKind.Beam or SpellFxKind.Impact or SpellFxKind.Cast);
        Assert.Contains(own, fx => fx.Kind == SpellFxKind.Ring);
    }

    // A fire beam bound into slot 0 of a crystal staff in the player's hand, never fizzling
    private void GiveBeamStaff(ServerPlayer player)
    {
        StaffFixture.Hold(player.Inventory, "crystal_staff", out var staff, out var stack);
        StaffFixture.Bind(staff, stack, 0,
        [
            SpellPartRegistry.Require(SpellPartKind.Element, "fire"),
            SpellPartRegistry.Require(SpellPartKind.Shape, "beam"),
        ]);
        _world.Caster.FizzleRoll = static () => 1f;
    }

    // Holds the button as a client does: a Cast intent again and again (the server paces them into deliveries) until
    // the condition holds
    private void HoldBeamUntil(NetworkClient caster, Vector3 eye, Vector3 aim, Func<bool> ready, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!ready() && sw.Elapsed.TotalSeconds < 15)
        {
            SendWorld(caster, WorldIntent.Cast(eye, aim, 0));
            Tick(0.02);
        }
        Assert.True(ready(), what);
    }

    private static bool ShowsBeam(Inbox inbox, string name) =>
        inbox.ListedStaff.TryGetValue(name, out var staff) && staff.Channel.Form == ChannelForm.Beam;

    [Fact]
    public void AHeldBeamIsOneChannelTheOthersSeeStartFollowAndStop()
    {
        using var mage = Connect("Mage");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(mage.Server!.Value.Spawn);
        var player = PlayerOf(mage);
        GiveBeamStaff(player);
        var watching = InboxOf(watcher);
        TickUntil(() => watching.ListedStaff.ContainsKey("Mage"), "the mage is listed");
        // Before the cast: a spell ready in its color, no channel
        var fire = SpellSparks.ColorOf(SpellPartRegistry.Require(SpellPartKind.Element, "fire"));
        Assert.False(ShowsBeam(watching, "Mage"));
        TickUntil(() => watching.ListedStaff["Mage"].ReadyColorSrgb.HasValue, "the ready spell is listed");
        Assert.True(Vector3.Distance(fire, watching.ListedStaff["Mage"].ReadyColorSrgb!.Value) < 0.01f);

        // It starts with the first delivery
        HoldBeamUntil(mage, arena.Eye, arena.AimAtFloorAhead, () => ShowsBeam(watching, "Mage"), "the channel was never listed");
        var shown = watching.ListedStaff["Mage"].Channel;
        Assert.True(Vector3.Distance(fire, shown.ColorSrgb) < 0.01f);
        Assert.True(shown.Range > 0f);

        // It stays one channel through many deliveries while the aim sweeps, and no beam effect is sent for any of them
        var lists = watching.PlayerLists;
        var sweep = 0;
        HoldBeamUntil(mage, arena.Eye, arena.AimAtFloorAhead, () =>
        {
            Assert.True(ShowsBeam(watching, "Mage"), "the channel dropped while it was held");
            SendState(mage, arena.Eye, NetPlayerFlags.None, yaw: sweep++ * 3f);
            return watching.PlayerLists >= lists + 8;
        }, "the player list stopped coming");
        Assert.DoesNotContain(watching.SpellFx, fx => fx.Kind == SpellFxKind.Beam);
        Assert.DoesNotContain(InboxOf(mage).SpellFx, fx => fx.Kind == SpellFxKind.Beam);
        // What it does stays on the tick: the landings were shown
        Assert.Contains(watching.SpellFx, fx => fx.Kind == SpellFxKind.Impact);

        // Letting go ends it for the others
        SendWorld(mage, WorldIntent.UseRelease(arena.Eye, arena.AimAtFloorAhead));
        TickUntil(() => !ShowsBeam(watching, "Mage"), "the released channel is still listed");
        Assert.False(player.Context.Channel.IsHeld);
    }

    [Fact]
    public void APlayerJoiningMidChannelSeesItAndACasterWhoDisconnectsTakesItAlong()
    {
        var mage = Connect("Mage");
        try
        {
            var arena = PrepareArena(mage.Server!.Value.Spawn);
            GiveBeamStaff(PlayerOf(mage));
            HoldBeamUntil(mage, arena.Eye, arena.AimAtFloorAhead, () => PlayerOf(mage).Context.Channel.IsHeld,
                "the channel never started");

            // Joined while the beam is already held: its first lists show the channel, with no start to have seen
            using var late = Connect("Late");
            var joined = InboxOf(late);
            HoldBeamUntil(mage, arena.Eye, arena.AimAtFloorAhead, () => ShowsBeam(joined, "Mage"),
                "the late joiner never saw the channel");

            // The caster drops off mid-channel: it leaves the list, and its channel with it
            mage.Dispose();
            TickUntil(() => joined.PlayerLists > 0 && !joined.ListedStaff.ContainsKey("Mage"), "the mage is still listed");
            Assert.False(ShowsBeam(joined, "Mage"));
        }
        finally
        {
            mage.Dispose();
        }
    }

    [Fact]
    public void AChannelEndsByItselfWhenItsDeliveriesStopOrTheStaffIsPutAway()
    {
        using var mage = Connect("Mage");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(mage.Server!.Value.Spawn);
        var player = PlayerOf(mage);
        GiveBeamStaff(player);
        var watching = InboxOf(watcher);

        // No release ever arrives (a lost packet): the channel lapses
        HoldBeamUntil(mage, arena.Eye, arena.AimAtFloorAhead, () => ShowsBeam(watching, "Mage"), "the channel was never listed");
        TickUntil(() => !ShowsBeam(watching, "Mage"), "an unrenewed channel is still listed");

        // Another slot selected mid-channel ends it at the next list, whatever the client still sends
        HoldBeamUntil(mage, arena.Eye, arena.AimAtFloorAhead, () => ShowsBeam(watching, "Mage"), "the channel was never listed again");
        Assert.True(HeldStaff.TrySelect(player.Inventory, 1));
        TickUntil(() => !ShowsBeam(watching, "Mage"), "the channel outlived its slot");
    }

    [Fact]
    public void ACastOfAnUnboundOrUnselectedSlotIsRefused()
    {
        using var client = Connect("Mage");
        var player = PlayerOf(client);
        GiveBoundStaff(player, "wooden_staff", out var staff);
        Assert.True(staff.Slots >= 2 && staff.Slots < SpellConfig.StaffMaxSlots);
        Assert.Equal(0, HeldStaff.SelectedSlot(player.Inventory));
        var log = RecordCasts();
        var eye = client.Server!.Value.Spawn;

        // A slot that is not the selected one, and one past the staff (but still a legal frame)
        foreach (var slot in new[] { 1, staff.Slots })
        {
            var seq = SendWorld(client, WorldIntent.Cast(eye, -Vector3.UnitZ, slot));
            Assert.False(AwaitResult(client, seq));
        }

        // The selected slot, but nothing bound in it
        Assert.True(HeldStaff.TrySelect(player.Inventory, 1));
        var unbound = SendWorld(client, WorldIntent.Cast(eye, -Vector3.UnitZ, 1));
        Assert.False(AwaitResult(client, unbound));

        Assert.Empty(log.Fired);
        Assert.Equal(player.Status.Mana.Max, player.Status.Mana.Current);
    }

    [Fact]
    public void AnAcceptedCastBillsExactlyTheRecipeCostAndFiresTheEffectOnce()
    {
        using var client = Connect("Mage");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        var player = PlayerOf(client);
        var stats = GiveBoundStaff(player, "wooden_staff", out _);
        var log = RecordCasts();
        var inbox = InboxOf(client);
        var before = player.Status.Mana.Current;
        Assert.Equal(player.Status.Mana.Max, before);

        // Two casts back to back: the second lands well inside the cooldown
        var first = SendWorld(client, WorldIntent.Cast(arena.Eye, arena.AimAtFront, 0));
        var second = SendWorld(client, WorldIntent.Cast(arena.Eye, arena.AimAtFront, 0));
        var simulated = 0.0;
        var sw = Stopwatch.StartNew();
        while (!inbox.Results.ContainsKey(second) && sw.Elapsed.TotalSeconds < 15)
        {
            Tick(0.01);
            simulated += 0.01;
        }

        Assert.True(inbox.Results.ContainsKey(first) && inbox.Results.ContainsKey(second));
        Assert.True(simulated < SpellConfig.CastCooldownSeconds - NetworkConfig.NetCastSlackSeconds,
            "the second cast arrived too late to test the cooldown");
        Assert.True(inbox.Results[first]);
        Assert.False(inbox.Results[second]);

        // Billed once, exactly the compiled cost, and the effect fired once with that recipe
        var cast = Assert.Single(log.Fired);
        Assert.Equal(stats.Cost, cast.Stats.Cost);
        Assert.Equal(0, cast.Slot);
        Assert.Equal(stats.Cost, before - log.ManaAtSpend, 1e-4f);
        var regen = player.Status.Mana.Max * (float)simulated / ManaConfig.RegenFullSeconds;
        Assert.True(player.Status.Mana.Current <= before - stats.Cost + regen + 1e-3f);

        // The accepted cast is rebroadcast as the cast gesture, not a punch
        Assert.Equal(NetPlayerAction.Cast, player.LastAction);

        // A cast edits no cell
        Assert.Equal(0, CellAt(arena.Front).Id);
        Assert.Equal(Dirt, CellAt(arena.FloorAhead).Id);
    }

    [Fact]
    public void ACastTheManaCannotCoverIsRefused()
    {
        using var client = Connect("Mage");
        var player = PlayerOf(client);
        var stats = GiveBoundStaff(player, "wooden_staff", out _);
        Assert.True(stats.Cost > 0f);
        Assert.True(player.Status.Mana.TrySpend(player.Status.Mana.Current, false));
        var log = RecordCasts();

        var seq = SendWorld(client, WorldIntent.Cast(client.Server!.Value.Spawn, -Vector3.UnitZ, 0));
        Assert.False(AwaitResult(client, seq));
        Assert.Empty(log.Fired);
    }

    [Fact]
    public void ACreativeCastLeavesTheManaUntouched()
    {
        using var client = Connect("Mage");
        var arena = PrepareArena(client.Server!.Value.Spawn);
        _server.Operators.Add(client.PlayerName);
        SendModes(client, NetPlayerFlags.Creative);
        var player = PlayerOf(client);
        var sw = Stopwatch.StartNew();
        while (!player.Creative && sw.Elapsed.TotalSeconds < 15)
            PumpFor(0.02);
        Assert.True(player.Creative);
        GiveBoundStaff(player, "wooden_staff", out _);
        var log = RecordCasts();
        var before = player.Status.Mana.Current;

        var seq = SendWorld(client, WorldIntent.Cast(arena.Eye, arena.AimAtFront, 0));
        Assert.True(AwaitResult(client, seq));
        Assert.Single(log.Fired);
        Assert.Equal(before, log.ManaAtSpend);
    }

    [Fact]
    public void StaffSlotSelectionIsServerAuthoritative()
    {
        using var client = Connect("Mage");
        var player = PlayerOf(client);
        GiveBoundStaff(player, "crystal_staff", out var staff);
        Assert.True(staff.Slots >= 2);
        var inbox = InboxOf(client);

        // The snapshot answering the newest intent sent (the join snapshot may still be in flight)
        Inventory Answer()
        {
            var mirror = AwaitInventory(client);
            while (inbox.InventorySeq != inbox.Seq)
                mirror = AwaitInventory(client);
            return mirror;
        }

        // A slot the staff has: the server's staff selects it and the client's snapshot says so
        SendIntent(client, InventoryIntent.SelectStaffSlot(1));
        Assert.Equal(1, HeldStaff.SelectedSlot(Answer()));
        Assert.Equal(1, HeldStaff.SelectedSlot(player.Inventory));

        // One past it: refused, and the snapshot keeps the slot the server has
        SendIntent(client, InventoryIntent.SelectStaffSlot(staff.Slots));
        Assert.Equal(1, HeldStaff.SelectedSlot(Answer()));
        Assert.Equal(1, HeldStaff.SelectedSlot(player.Inventory));
    }

    [Fact]
    public void AWorldSoundReachesThePlayersInEarshotButNotTheOneWhoMadeIt()
    {
        var maker = Connect("Maker");
        var listener = Connect("Listener");
        var eye = PlayerOf(maker).Position;
        DrainAll();

        // A slime hopping beside both, the maker's own mining blow, and a sound far out of everyone's earshot
        _world.Sounds.PlayAt(SfxLibrary.SlimeJumpGroup, eye + new Vector3(3f, 0f, 0f));
        _world.Sounds.PlayAt(SfxLibrary.StoneGroup, eye + new Vector3(1f, 0f, 0f), PlayerOf(maker).Id);
        _world.Sounds.PlayAt(SfxLibrary.SlimeLandGroup, eye + new Vector3(AudioConfig.SfxRangeBlocks * 3f, 0f, 0f));
        PumpFor(0.2);
        DrainAll();

        Assert.Equal([SfxLibrary.SlimeJumpGroup], InboxOf(maker).Sounds.Select(s => s.Group));
        Assert.Equal([SfxLibrary.SlimeJumpGroup, SfxLibrary.StoneGroup], InboxOf(listener).Sounds.Select(s => s.Group));
        Assert.Empty(_world.Sounds.Pending);
    }

    [Fact]
    public void ABlowAPlayersGuardTurnsIsHeardByThePlayersNearInTheGuardingItemsSound()
    {
        var guarder = Connect("Guarder");
        var listener = Connect("Listener");
        var player = PlayerOf(guarder);
        var shield = ContentRegistry.RequireItem("wooden_shield").Id;
        Assert.True(player.Inventory.Add(shield, 1, autoEquip: false));
        var instance = player.Inventory.ToolEntries().Single(t => t.ItemId == shield).InstanceId;
        Assert.True(player.Inventory.EquipTool(Inventory.OffhandIndex, instance));
        player.Yaw = -90f; // facing -Z: a blow from the front pushes toward +Z
        player.Flags = (byte)NetPlayerFlags.Guarding;
        player.UpdateGuard(1f);
        var sound = player.Status.Guard.Profile!.Sound;
        DrainAll();

        Assert.False(player.TakeHit(10, HitKind.Melee, Vector3.UnitZ, 4f, 0f));
        PumpFor(0.2);
        DrainAll();

        // The listener hears the block once; the guarder's own client plays it from its status instead
        Assert.Single(InboxOf(listener).Sounds, s => s.Group == sound);
        Assert.DoesNotContain(InboxOf(guarder).Sounds, s => s.Group == sound);

        // A blow that lands is no block
        player.Flags = 0;
        player.UpdateGuard(0.01f);
        InboxOf(listener).Sounds.Clear();
        Assert.True(player.TakeHit(10, HitKind.Melee, Vector3.UnitZ, 4f, 0f));
        PumpFor(0.2);
        DrainAll();
        Assert.DoesNotContain(InboxOf(listener).Sounds, s => s.Group == sound);
    }

    [Fact]
    public void APlacedAndABrokenBlockSoundForTheWatcherButNotForTheBuilderWhoPredictedThem()
    {
        using var builder = Connect("Builder");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(builder.Server!.Value.Spawn);
        GrantAsSurvival(builder, Dirt, 1);
        var placed = arena.FloorAhead + Vector3.UnitY;
        DrainAll();
        bool Heard(NetworkClient client, string group) => InboxOf(client).Sounds.Any(s => s.Group == group);

        var place = SendWorld(builder, WorldIntent.Place(arena.Eye, arena.AimAtFloorAhead, arena.FloorAhead, Vector3.UnitY));
        Assert.True(AwaitResult(builder, place), "the placement was refused");
        var placeGroup = BlockType.PlaceSfxOf(Dirt);
        TickUntil(() => { DrainAll(); return Heard(watcher, placeGroup); }, "the watcher never heard the block set down");

        var aim = Vector3.Normalize(placed + new Vector3(0.5f) - arena.Eye);
        Assert.True(AwaitResult(builder, SendWorld(builder, WorldIntent.BreakStart(arena.Eye, aim, placed))));
        for (var waited = 0.0; waited < BareHandSeconds(Dirt) + 0.05; waited += 0.25) Tick(0.25);
        Assert.True(AwaitResult(builder, SendWorld(builder, WorldIntent.BreakComplete(arena.Eye, aim, placed))),
            "the break was refused");
        var breakGroup = BlockType.BreakSfxOf(Dirt);
        TickUntil(() => { DrainAll(); return Heard(watcher, breakGroup); }, "the watcher never heard the block break");

        Assert.NotEqual(placeGroup, breakGroup);
        Assert.False(Heard(builder, placeGroup), "the builder was sent the place sound its own client already played");
        Assert.False(Heard(builder, breakGroup), "the builder was sent the break sound its own client already played");
    }

    [Fact]
    public void AnItemPutIntoAQuernAndItsTurnAndProductSoundForEveryoneNearButTheInsertNotForWhoMadeIt()
    {
        using var miller = Connect("Miller");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(miller.Server!.Value.Spawn);
        SetCell(arena.Front, ContentRegistry.RequireBlock("quern").Id);
        var key = ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z);
        _world.Stations.Querns.Ensure(key.Item1, key.Item2, key.Item3);
        var ore = ContentRegistry.RequireItem("malachite_ore");
        GrantAsSurvival(miller, ore.Id, 1);
        DrainAll();
        bool Heard(NetworkClient client, string group) => InboxOf(client).Sounds.Any(s => s.Group == group);

        // The ore goes in: the watcher hears it, the miller's own client already played it
        Assert.True(AwaitResult(miller, SendWorld(miller, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front))));
        TickUntil(() => { DrainAll(); return Heard(watcher, ore.InsertSfx); }, "the watcher never heard the ore go in");
        Assert.False(Heard(miller, ore.InsertSfx), "the miller was sent the insert sound its own client already played");

        // Turning it and the product coming out are the simulation's own sounds: both players are sent them
        TickUntil(() =>
        {
            if (!_world.Stations.Querns.IsSpinning(key.Item1, key.Item2, key.Item3))
                SendWorld(miller, WorldIntent.Use(arena.Eye, arena.AimAtFront, arena.Front));
            DrainAll();
            return Heard(watcher, SfxLibrary.QuernDoneGroup) && Heard(miller, SfxLibrary.QuernDoneGroup);
        }, "the quern's product never sounded for both players", seconds: 30);
        Assert.True(Heard(watcher, SfxLibrary.QuernGrindGroup) && Heard(miller, SfxLibrary.QuernGrindGroup),
            "the quern's turn never sounded for both players");
        Assert.NotEqual(SfxLibrary.QuernGrindGroup, ore.InsertSfx);
    }

    [Fact]
    public void AHurtPlayersCryAndItsDeathReachTheWatcherButNotThePlayerItself()
    {
        using var victim = Connect("Victim");
        using var watcher = Connect("Watcher");
        var status = PlayerOf(victim).Status;
        PumpFor(0.2);
        DrainAll();
        bool Heard(NetworkClient client, string group) => InboxOf(client).Sounds.Any(s => s.Group == group);

        status.TakeDamage(1);
        TickUntil(() => { DrainAll(); return Heard(watcher, SfxLibrary.PlayerHurtGroup); }, "the watcher never heard the blow");
        Assert.False(Heard(watcher, SfxLibrary.PlayerDeathGroup), "a survived blow sounded like a death");

        status.TakeDamage(status.Health);
        TickUntil(() => { DrainAll(); return Heard(watcher, SfxLibrary.PlayerDeathGroup); }, "the watcher never heard the death");

        Assert.DoesNotContain(InboxOf(victim).Sounds, s => s.Group is SfxLibrary.PlayerHurtGroup or SfxLibrary.PlayerDeathGroup);
    }

    // Ticks the world until ready holds, failing with what after a while
    private void TickUntil(Func<bool> ready, string what, double seconds = 15)
    {
        var sw = Stopwatch.StartNew();
        while (!ready() && sw.Elapsed.TotalSeconds < seconds)
            Tick(0.02);
        Assert.True(ready(), what);
    }

    // A pond on the arena floor (every floor cell but the one under the player) and a rod in the angler's hand
    private Arena PrepareFishing(NetworkClient angler)
    {
        var arena = PrepareArena(angler.Server!.Value.Spawn);
        var water = ContentRegistry.RequireBlock("water").Id;
        for (var x = arena.X - 3; x <= arena.X + 3; x++)
        for (var z = arena.Z - 3; z <= arena.Z + 3; z++)
            if (x != arena.X || z != arena.Z)
                SetCell(new Vector3(x, arena.Y - 1, z), water);
        GrantAsSurvival(angler, ItemRegistry.All.First(i => i.Rod != null).Id, 1);
        Assert.NotNull(RodBait.HeldRod(PlayerOf(angler).Inventory));
        return arena;
    }

    /// <summary>
    /// A pour into a mold is held on the server: the Use press binds it and the metal runs while the button stays down,
    /// the release intent stops it with nothing lost, the next press runs it on, and the other client's player list
    /// carries the mold being poured into while (and only while) the metal runs.
    /// </summary>
    [Fact]
    public void APourRunsOnTheServerWhileThePourersButtonIsHeldAndTheOtherClientSeesIt()
    {
        using var smith = Connect("Smith");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(smith.Server!.Value.Spawn);
        var player = PlayerOf(smith);
        var crucible = ContentRegistry.RequireItem("crucible").Id;
        var copper = ContentRegistry.MoltenMaterialByName("copper")!.Id;
        var stack = CrucibleInventory.Add(player.Inventory, crucible, new CrucibleComponent(copper, 800, 0))!;
        Assert.True(player.Inventory.PickBlock(crucible));
        var moldCell = arena.FloorAhead + Vector3.UnitY;
        SetCell(moldCell, ContentRegistry.RequireBlock("fired_mold_ingot").Id);
        var key = ((int)moldCell.X, (int)moldCell.Y, (int)moldCell.Z);
        var aim = Vector3.Normalize(moldCell + new Vector3(0.5f, 0.1f, 0.5f) - arena.Eye);
        var watching = InboxOf(watcher);
        int Total() => (_world.Stations.Casting.StateAt(key.Item1, key.Item2, key.Item3)?.FilledMl ?? 0)
                       + stack.Get<CrucibleComponent>().MoltenMl;
        var start = Total();

        // The press binds the pour, and the metal runs on later frames without another intent
        Assert.True(AwaitResult(smith, SendWorld(smith, WorldIntent.Use(arena.Eye, aim, moldCell))), "the pour was refused");
        var state = _world.Stations.Casting.StateAt(key.Item1, key.Item2, key.Item3)!;
        TickUntil(() => state.FilledMl > 0, "the held pour never ran");
        TickUntil(() => watching.ListedPour.GetValueOrDefault("Smith") == key, "the watcher never saw the pour");

        // Letting go stops it with nothing lost, and the watcher sees the pour end
        SendWorld(smith, WorldIntent.UseRelease(arena.Eye, aim));
        TickUntil(() => !state.Pouring, "the release never stopped the pour");
        TickUntil(() => watching.ListedPour.GetValueOrDefault("Smith") == null, "the watcher still sees a pour");
        var released = state.FilledMl;
        for (var i = 0; i < 10; i++) Tick(0.05);
        Assert.Equal(released, state.FilledMl);
        Assert.Equal(start, Total());

        // The next press picks it up where it stopped
        Assert.True(AwaitResult(smith, SendWorld(smith, WorldIntent.Use(arena.Eye, aim, moldCell))), "the second press was refused");
        TickUntil(() => state.FilledMl > released, "the next hold never ran on");
        Assert.Equal(start, Total());
    }

    /// <summary>
    /// A tap is the server's: the Use press with a sap extractor on a tap hole drains latex into the offhand vessel on
    /// the server while the button stays down, the other client's player list carries the hole being tapped while (and
    /// only while) latex runs, the release stops it with nothing lost, and the other client's station snapshot mirrors
    /// what the hole has left.
    /// </summary>
    [Fact]
    public void ATapRunsOnTheServerWhileTheButtonIsHeldAndTheOtherClientSeesIt()
    {
        using var tapper = Connect("Tapper");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(tapper.Server!.Value.Spawn);
        var player = PlayerOf(tapper);
        var rubber = ContentRegistry.RequireBlock("rubber_log");
        var tapHole = rubber.TapHole!;
        var (cell, face) = PlantTappedTrunk(arena, rubber);
        var sap = ContentRegistry.RequireItem("sap_extractor").Id;
        player.Inventory.Add(sap);
        Assert.True(player.Inventory.PickBlock(sap));
        var stack = CrucibleInventory.Add(player.Inventory, ContentRegistry.RequireItem("crucible").Id, default)!;
        Assert.True(player.Inventory.EquipTool(Inventory.OffhandIndex, stack.InstanceId));
        var holePoint = TapHoles.HolePoint(cell.X, cell.Y, cell.Z, face, CellAt(new Vector3(cell.X, cell.Y, cell.Z)).State);
        var aim = Vector3.Normalize(holePoint - arena.Eye);
        var watching = InboxOf(watcher);
        int Held() => stack.Get<CrucibleComponent>().MoltenOf(tapHole.MaterialId);

        Assert.True(AwaitResult(tapper, SendWorld(tapper, WorldIntent.Use(arena.Eye, aim, new Vector3(cell.X, cell.Y, cell.Z)))),
            "the tap was refused");
        TickUntil(() => Held() > 0, "the held tap never ran");
        TickUntil(() => watching.ListedTap.GetValueOrDefault("Tapper") == (cell.X, cell.Y, cell.Z, face),
            "the watcher never saw the tap");

        SendWorld(tapper, WorldIntent.UseRelease(arena.Eye, aim));
        TickUntil(() => watching.ListedTap.GetValueOrDefault("Tapper") == null, "the watcher still sees a tap");
        var held = Held();
        for (var i = 0; i < 10; i++) Tick(0.05);
        Assert.Equal(held, Held());
        // What flowed is what the hole lost, give or take what it refilled meanwhile
        var left = _world.Stations.Taps.LeftMl(cell.X, cell.Y, cell.Z, tapHole);
        Assert.InRange(tapHole.CapacityMl - left, held - tapHole.RefillMlPerSecond * 30f, held + 0.01f);

        // The watcher's station snapshot carries the drained hole
        TickUntil(() => MirroredTapLeft(watching, cell, tapHole) < tapHole.CapacityMl, "the watcher never mirrored the hole");
    }

    // A rubber trunk standing in the arena with a tap hole facing the player straight along an axis: the cells are tried
    // column by column (where a hole is falls out of its position's hash) until one faces the eye
    private ((int X, int Y, int Z) Cell, int Face) PlantTappedTrunk(Arena arena, BlockType rubber)
    {
        var thickness = rubber.TapHole!.MinThickness + 2;
        // Each candidate column and the side of it that looks back at the player
        var columns = new List<(int X, int Z, int Face)>();
        for (var d = 1; d <= 3; d++)
        {
            columns.Add((arena.X + d, arena.Z, 2));
            columns.Add((arena.X - d, arena.Z, 3));
            columns.Add((arena.X, arena.Z + d, 0));
            columns.Add((arena.X, arena.Z - d, 1));
        }
        foreach (var (x, z, face) in columns)
        {
            for (var y = arena.Y; y <= arena.Y + 4; y++)
                SetCell(new Vector3(x, y, z), rubber.Id,
                    WoodState.Encode(thickness, y == arena.Y ? WoodState.ParentRoot : 5, false));
            for (var y = arena.Y + 1; y <= arena.Y + 3; y++)
                if (TapHoles.FaceAt(_world.GetChunkManager(), x, y, z) == face)
                    return ((x, y, z), face);
            for (var y = arena.Y; y <= arena.Y + 4; y++)
                SetCell(new Vector3(x, y, z), BlockType.Air);
        }
        throw new InvalidOperationException("no arena column carries a tap hole facing the player");
    }

    // What the hole at the cell has left as a client-mode world mirroring the newest station snapshot shows it
    private static float MirroredTapLeft(Inbox inbox, (int X, int Y, int Z) cell, TapHoleProfile hole)
    {
        if (inbox.Stations is not { } stations) return hole.CapacityMl;
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(stations);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            return mirror.Stations.Taps.LeftMl(cell.X, cell.Y, cell.Z, hole);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ABaitedCastReachesTheOtherClientAndTheAnglersButtonsDecideTheFightOnTheServer()
    {
        using var angler = Connect("Angler");
        using var watcher = Connect("Watcher");
        var arena = PrepareFishing(angler);
        var player = PlayerOf(angler);
        var bait = ItemRegistry.All.First(i => i.Bait != null).Id;
        player.Inventory.Add(bait, 3, autoEquip: false);

        // The bait goes on the server's rod, and the other client's player list shows it on the hook
        var baited = SendWorld(angler, WorldIntent.FishBait(arena.Eye, Vector3.UnitX, bait));
        Assert.True(AwaitResult(angler, baited), "the bait was refused");
        Assert.Equal(new RodBait(bait, 3), RodBait.Of(RodBait.HeldRod(player.Inventory)));
        var watching = InboxOf(watcher);
        TickUntil(() => watching.ListedBait.GetValueOrDefault("Angler") == bait, "the watcher never saw the bait");

        // The cast is the server's: the other client's entity list carries the lure with its angler and bait
        var cast = SendWorld(angler, WorldIntent.FishCast(arena.Eye, arena.AimAtFloorAhead, FishingConfig.CastMinCharge));
        Assert.True(AwaitResult(angler, cast), "the cast was refused");
        WaitForEntities(watching, list => list.Exists(e => e.Kind == NetEntityKind.Lure && e.Ammo == player.Id
                                                           && e.ItemId == bait));
        TickUntil(() => _world.Fishing.LureOf(player.Id) is { InWater: true }, "the lure never floated on the pond");

        // A fish takes it: the angler's client is sent the bar, the watcher sees the lure bitten
        var lure = _world.Fishing.LureOf(player.Id)!;
        Assert.True(_world.Director.SpawnEntity(Fish.CodName, lure.Position with { Y = arena.Y - 1f }));
        Assert.True(_world.Fishing.ForceBite(player.Id, _world.Populations.Wildlife));
        var fishing = InboxOf(angler);
        TickUntil(() => fishing.Bar is { Outcome: FishingOutcome.Playing }, "the angler was never sent the bar");
        WaitForEntities(watching, list => list.Exists(e => e.Kind == NetEntityKind.Lure
                                                           && (e.Health & NetEntity.NetLureBitten) != 0));
        Assert.Null(InboxOf(watcher).Bar);

        // Holding right through an intent drives the marker off the bar: the line snaps, the lure stays out
        var held = SendWorld(angler, WorldIntent.FishInput(arena.Eye, Vector3.UnitX, left: false, right: true));
        Assert.True(AwaitResult(angler, held));
        TickUntil(() => fishing.BarOutcomes.Contains(FishingOutcome.Snapped), "the held button never ended the fight");
        Assert.NotNull(_world.Fishing.LureOf(player.Id));
        Assert.Equal(new RodBait(bait, 3), RodBait.Of(RodBait.HeldRod(player.Inventory)));

        // The result is shown, then the bar comes down; a reel brings the lure back off the other client's screen
        TickUntil(() => fishing.Bar == null, "the bar never came down");
        var reeled = SendWorld(angler, WorldIntent.FishReel(arena.Eye, Vector3.UnitX));
        Assert.True(AwaitResult(angler, reeled), "the reel was refused");
        WaitForEntities(watching, list => !list.Exists(e => e.Kind == NetEntityKind.Lure));
    }

    [Fact]
    public void ACastWithoutARodIsRefused()
    {
        using var angler = Connect("Angler");
        var arena = PrepareArena(angler.Server!.Value.Spawn);

        var cast = SendWorld(angler, WorldIntent.FishCast(arena.Eye, arena.AimAtFloorAhead, 1f));

        Assert.False(AwaitResult(angler, cast), "a cast went out without a rod");
        Assert.Empty(_world.Angling.Lures);
    }

    [Fact]
    public void AMobsBoneReachesAClientAsTheItemItsFlightModelAndTumbleComeFrom()
    {
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(watcher.Server!.Value.Spawn);
        var bone = ContentRegistry.RequireItem("bone");

        // A Skeleton King's shards, launched beside the watcher (one that touches a player is spent on them) and
        // slowly across the arena, one after another: each is spent in under a second, so one is always in the air
        // when a snapshot goes out
        var kings = _world.Populations.SkeletonKingManager!;
        var from = arena.Eye + new Vector3(-2f, 0f, 2f);
        var velocity = new Vector3(3f, 2f, 0f);
        ThrownProjectile? launched = null;
        var inbox = InboxOf(watcher);
        NetEntity? carried = null;
        var sw = Stopwatch.StartNew();
        while (carried == null && sw.Elapsed.TotalSeconds < 30)
        {
            if (kings.Bones.Count == 0) launched = kings.TestLaunchShard(from, velocity);
            Tick(0.02);
            if (inbox.Entities?.Find(e => e.Kind == NetEntityKind.Projectile) is { Kind: NetEntityKind.Projectile } found)
                carried = found;
        }

        Assert.NotNull(carried);
        Assert.Equal(bone.Id, carried!.Value.ItemId);
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities(inbox.Entities!);
            var mirrored = Assert.Single(mirror.ClientMirror.Projectiles);

            // The client draws the same flight model, tumbling in the plane the server's bone flies in
            Assert.Same(bone.ThrowModel, ItemRegistry.TryGet(mirrored.ItemId)!.ThrowModel);
            Assert.Equal(launched!.Flight, mirrored.Flight);
            var across = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, velocity));
            var tip = Vector3.TransformNormal(Vector3.UnitY, VoxelEngine.Content.Models.HeldModel.ToSpriteSpace * mirrored.Orientation);
            Assert.Equal(0f, Vector3.Dot(tip, across), 3);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void AThrowReachesTheOtherClientsEntityListTaggedWithItsThrower()
    {
        using var thrower = Connect("Thrower");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(thrower.Server!.Value.Spawn);
        var javelin = ContentRegistry.RequireItem("javelin").Id;
        GrantAsSurvival(thrower, javelin, 1);

        // Straight up, so it stays airborne for several snapshots
        var seq = SendWorld(thrower, WorldIntent.Throw(arena.Eye, Vector3.UnitY, 1f));
        Assert.True(AwaitResult(thrower, seq), "the throw was refused");
        Tick(0.05);
        Assert.NotEmpty(_world.Projectiles);
        var inbox = InboxOf(watcher);
        NetEntity? carried = null;
        var sw = Stopwatch.StartNew();
        while (carried == null && sw.Elapsed.TotalSeconds < 5)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
            if (inbox.Entities?.Find(e => e.Kind == NetEntityKind.Projectile) is { Kind: NetEntityKind.Projectile } found)
                carried = found;
        }

        Assert.NotNull(carried);
        Assert.Equal(javelin, carried!.Value.ItemId);
        Assert.Equal(PlayerOf(thrower).Id, carried.Value.Ammo);
        Assert.True(carried.Value.Velocity.Y > 0f || carried.Value.Position.Y > arena.Eye.Y);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(0.5f)]
    public void ABowShotReachesTheOtherClientsWithItsDrawAndItsGravityAndNeedsAnArrow(float draw)
    {
        using var archer = Connect("Archer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(archer.Server!.Value.Spawn);
        var bow = ContentRegistry.RequireItem("bow");
        GrantAsSurvival(archer, bow.Id, 1);

        // No arrow: the release is refused and nothing flies
        var refused = SendWorld(archer, WorldIntent.Shoot(arena.Eye, Vector3.UnitY, draw, offhand: false));
        Assert.False(AwaitResult(archer, refused), "a bow without arrows shot");
        Assert.Empty(_world.Projectiles);

        // With one, a shot straight up flies (critical at a full draw) and the watcher's snapshot carries it
        PlayerOf(archer).Inventory.Add(bow.Bow!.AmmoId, 1);
        var seq = SendWorld(archer, WorldIntent.Shoot(arena.Eye, Vector3.UnitY, draw, offhand: false));
        Assert.True(AwaitResult(archer, seq), "the shot was refused");
        Assert.Equal(0, PlayerOf(archer).Inventory.CountFor(bow.Bow.AmmoId));
        Tick(0.05);
        Assert.NotEmpty(_world.Projectiles);
        var inbox = InboxOf(watcher);
        NetEntity? carried = null;
        var sw = Stopwatch.StartNew();
        while (carried == null && sw.Elapsed.TotalSeconds < 5)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
            if (inbox.Entities?.Find(e => e.Kind == NetEntityKind.Projectile) is { Kind: NetEntityKind.Projectile } found)
                carried = found;
        }

        Assert.NotNull(carried);
        Assert.Equal(bow.Bow.AmmoId, carried!.Value.ItemId);
        Assert.Equal(draw >= 1f, (carried.Value.Health & NetEntity.NetProjectileCritical) != 0);
        Assert.Equal(draw, NetEntity.DrawOf(carried.Value.Health), 2);
        Assert.Equal(bow.Bow.GravityScale, carried.Value.Yaw, 3);
    }

    [Fact]
    public void ASlingshotShotFliesTheServersPickOfThePebblesTheArcherCarriesAndEveryClientSeesIt()
    {
        using var archer = Connect("Archer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(archer.Server!.Value.Spawn);
        var slingshot = ContentRegistry.RequireItem("slingshot");
        GrantAsSurvival(archer, slingshot.Id, 1);
        // Only one of the further pebbles: the server's pick is that one, and it is spent
        var pebble = slingshot.Bow!.AlsoShoots[^1];
        PlayerOf(archer).Inventory.Add(pebble, 1);
        var seq = SendWorld(archer, WorldIntent.Shoot(arena.Eye, Vector3.UnitY, 1f, offhand: false));
        Assert.True(AwaitResult(archer, seq), "the shot was refused");
        Assert.Equal(0, PlayerOf(archer).Inventory.CountFor(pebble));
        Tick(0.05);
        Assert.NotEmpty(_world.Projectiles);
        var inbox = InboxOf(watcher);
        NetEntity? carried = null;
        var sw = Stopwatch.StartNew();
        while (carried == null && sw.Elapsed.TotalSeconds < 5)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
            if (inbox.Entities?.Find(e => e.Kind == NetEntityKind.Projectile) is { Kind: NetEntityKind.Projectile } found)
                carried = found;
        }

        Assert.NotNull(carried);
        Assert.Equal(pebble, carried!.Value.ItemId);
        Assert.Equal(slingshot.Bow.GravityScale, carried.Value.Yaw, 3);
    }

    [Fact]
    public void AWebshotArrowStringsWebsEveryClientReceivesWithTheirLifeAndThenTheirEnd()
    {
        using var archer = Connect("Archer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(archer.Server!.Value.Spawn);
        var bow = ContentRegistry.RequireItem("webshot_bow");
        GrantAsSurvival(archer, bow.Id, 1);
        PlayerOf(archer).Inventory.Add(bow.Bow!.AmmoId, 1);
        var web = TempWebs.WebId;

        // Into the floor just ahead: the arrow lands there and strings its webs round it
        var seq = SendWorld(archer, WorldIntent.Shoot(arena.Eye, arena.AimAtFloorAhead, 1f, offhand: false));
        Assert.True(AwaitResult(archer, seq), "the shot was refused");
        var inbox = InboxOf(watcher);
        var sw = Stopwatch.StartNew();
        while (!inbox.Broadcast.Any(c => c.Id == web) && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        var strung = inbox.Broadcast.Where(c => c.Id == web).ToList();
        Assert.InRange(strung.Count, bow.Bow.Webs!.Min, bow.Bow.Webs.Max);
        Assert.All(strung, c => Assert.Equal(bow.Bow.Webs.Seconds, c.State / 4f, 1));

        // Their life runs out on the server and the clients hear each cell cleared
        sw.Restart();
        while (sw.Elapsed.TotalSeconds < 20
               && !strung.All(s => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == (s.X, s.Y, s.Z) && c.Id == BlockType.Air)))
            Tick(0.25);
        Assert.All(strung, s => Assert.Contains(inbox.Broadcast, c => (c.X, c.Y, c.Z) == (s.X, s.Y, s.Z) && c.Id == BlockType.Air));
    }

    [Fact]
    public void ARemoteScytheSwingReapsTheGrassRoundItAsItLandsAndEveryClientHearsTheCells()
    {
        using var reaper = Connect("Reaper");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(reaper.Server!.Value.Spawn);
        var grass = ContentRegistry.RequireBlock("tall_grass").Id;
        var center = new Vector3(arena.X + 1, arena.Y, arena.Z);
        var planted = new List<Vector3>();
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var cell = center + new Vector3(dx, 0, dz);
            if (cell == new Vector3(arena.X, arena.Y, arena.Z)) continue;
            SetCell(cell, grass);
            planted.Add(cell);
        }
        GrantAsSurvival(reaper, ContentRegistry.RequireItem("copper_scythe").Id, 1);
        var aim = Vector3.Normalize(center + new Vector3(0.5f) - arena.Eye);

        // A harvest nobody swung for is refused
        var early = SendWorld(reaper, WorldIntent.Reap(arena.Eye, aim, center));
        Assert.False(AwaitResult(reaper, early), "a harvest without a swing was cut");

        Assert.All(planted, cell => Assert.Equal(grass, CellAt(cell).Id));

        // The sweep lands and its harvest is cut with it, the pull-back still to come
        var sweep = SendWorld(reaper, WorldIntent.AttackWith(arena.Eye, aim, NetAttackKind.ScytheReap));
        Assert.True(AwaitResult(reaper, sweep), "the sweep was refused");
        var done = SendWorld(reaper, WorldIntent.Reap(arena.Eye, aim, center));
        Assert.True(AwaitResult(reaper, done), "the landed sweep's harvest was refused");
        Assert.All(planted, cell => Assert.Equal(BlockType.Air, CellAt(cell).Id));
        // The turf under it is not a scythe's to cut
        Assert.Equal(Dirt, CellAt(center - Vector3.UnitY).Id);

        var inbox = InboxOf(watcher);
        var sw = Stopwatch.StartNew();
        bool Heard() => planted.All(cell => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)cell.X, (int)cell.Y, (int)cell.Z) && c.Id == BlockType.Air));
        while (!Heard() && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.True(Heard(), "the watcher never heard the cut cells");

        // One swing, one harvest
        var again = SendWorld(reaper, WorldIntent.Reap(arena.Eye, aim, center));
        Assert.False(AwaitResult(reaper, again), "a second harvest was cut for one swing");
    }

    // Ticks until the watcher has heard cell (x, y, z) become id in stage state
    private void AwaitHeard(NetworkClient watcher, Vector3 cell, ushort id, byte state, string what)
    {
        var inbox = InboxOf(watcher);
        bool Heard() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)cell.X, (int)cell.Y, (int)cell.Z) && c.Id == id && c.State == state);
        var sw = Stopwatch.StartNew();
        while (!Heard() && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.True(Heard(), $"the watcher never heard {what}");
    }

    [Fact]
    public void ARemoteFarmerTillsPlantsAndHarvestsOnTheServerAndEveryClientSeesIt()
    {
        using var farmer = Connect("Farmer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(farmer.Server!.Value.Spawn);
        var farmland = ContentRegistry.RequireBlock("farmland").Id;
        var wheat = ContentRegistry.RequireBlock("wheat_crop");
        var harvest = wheat.Harvest!;
        var soil = arena.FloorAhead;
        var crop = soil + Vector3.UnitY;

        GrantAsSurvival(farmer, ContentRegistry.RequireItem("primitive_hoe").Id, 1);
        Assert.True(AwaitResult(farmer, SendWorld(farmer, WorldIntent.Use(arena.Eye, arena.AimAtFloorAhead, soil))), "the till was refused");
        Assert.Equal(farmland, CellAt(soil).Id);
        AwaitHeard(watcher, soil, farmland, CellAt(soil).State, "the tilled farmland");

        var seeds = ContentRegistry.RequireItem("wheat_seeds").Id;
        GrantAsSurvival(farmer, seeds, 2);
        Assert.True(AwaitResult(farmer, SendWorld(farmer, WorldIntent.Use(arena.Eye, arena.AimAtFloorAhead, soil))), "the planting was refused");
        Assert.Equal((wheat.Id, harvest.Reset), CellAt(crop));
        Assert.Equal(1, PlayerOf(farmer).Inventory.CountFor(seeds));
        AwaitHeard(watcher, crop, wheat.Id, harvest.Reset, "the planted crop");

        // Ripe, the next right-click takes the harvest and leaves the plant to grow again
        SetCell(crop, wheat.Id, harvest.Ripe);
        var aim = Vector3.Normalize(crop + new Vector3(0.5f, 0.4f, 0.5f) - arena.Eye);
        Assert.True(AwaitResult(farmer, SendWorld(farmer, WorldIntent.Use(arena.Eye, aim, crop))), "the harvest was refused");
        Assert.Equal((wheat.Id, harvest.Reset), CellAt(crop));
        Assert.Contains(_world.Drops, d => d.BlockId == ContentRegistry.RequireItem("wheat").Id);
        AwaitHeard(watcher, crop, wheat.Id, harvest.Reset, "the harvested crop's reset");
    }

    [Fact]
    public void ARemoteRightClickOnWaterWetsHeldFlourIntoDoughOnTheServer()
    {
        using var baker = Connect("Baker");
        var arena = PrepareArena(baker.Server!.Value.Spawn);
        // A stackable quench input: one unit of the stack is wetted per click, the rest stays in hand
        var recipe = ContentRegistry.QuenchRecipes.First(r => ContentRegistry.CookRecipeForInput(r.ResultId) != null);
        var pool = arena.FloorAhead;
        SetCell(pool, ContentRegistry.RequireBlock("water").Id, 0);
        GrantAsSurvival(baker, recipe.InputId, 2);
        var before = PlayerOf(baker).Inventory.CountFor(recipe.ResultId);

        Assert.True(AwaitResult(baker, SendWorld(baker, WorldIntent.Use(arena.Eye, arena.AimAtFloorAhead, pool))), "the wetting was refused");

        Assert.Equal(1, PlayerOf(baker).Inventory.CountFor(recipe.InputId));
        Assert.Equal(before + recipe.ResultCount, PlayerOf(baker).Inventory.CountFor(recipe.ResultId));
    }

    [Fact]
    public void HotMetalOnARemotePlayersHotbarBurnsThemOnTheServerUntilTheyThrowItAway()
    {
        using var smith = Connect("Smith");
        PrepareArena(smith.Server!.Value.Spawn);
        var hot = HotMetals.Pairs.Values.First();
        GrantAsSurvival(smith, hot, 5);
        var player = PlayerOf(smith);
        var before = player.Health;
        for (var i = 0; i < 300 && player.Health == before; i++) Tick(0.02);
        Assert.True(player.Health < before, "the hot metal did not burn");
        Assert.Equal(DamageSource.HotCarry, player.Status.LastSource);

        player.Inventory.Remove(hot, 5);
        var cooled = player.Health;
        for (var i = 0; i < 150; i++) Tick(0.02);
        Assert.True(player.Health >= cooled, "an empty hand went on burning");
    }

    [Fact]
    public void HotGroundBurnsARemotePlayerOnTheServerUnlessTheirBootsAreHeatproof()
    {
        using var walker = Connect("Walker");
        var arena = PrepareArena(walker.Server!.Value.Spawn);
        var boots = ContentRegistry.RequireItem("magmasteel_boots").Id;
        GrantAsSurvival(walker, boots, 1);
        var magma = ContentRegistry.RequireBlock("magma_block").Id;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            SetCell(arena.FloorBelow + new Vector3(dx, 0, dz), magma);
        var player = PlayerOf(walker);
        var before = player.Health;
        for (var i = 0; i < 300 && player.Health == before; i++) Tick(0.02);
        Assert.True(player.Health < before, "the magma did not burn");
        Assert.Equal(DamageSource.HotGround, player.Status.LastSource);

        Assert.True(player.Inventory.Equipment.TryEquipAuto(
            player.Inventory.GearEntries().Last(e => e.ItemId == boots).InstanceId));
        var shod = player.Health;
        for (var i = 0; i < 150; i++) Tick(0.02);
        Assert.True(player.Health >= shod, "heatproof boots let the ground burn");
    }

    [Fact]
    public void AHotStackARemotePlayerThrowsIntoWaterCoolsWholeOnTheServerAndCountsAsTheirQuench()
    {
        using var smith = Connect("Smith");
        var arena = PrepareArena(smith.Server!.Value.Spawn);
        var log = PlayerOf(smith).Quests;
        var quest = log.Book.Quests.First(q => q.Requirements.Any(r => r.Kind == QuestRequirementKind.Quench));
        var cold = quest.Requirements.First(r => r.Kind == QuestRequirementKind.Quench).Id;
        var hot = HotMetals.HotOf(cold);
        var water = ContentRegistry.RequireBlock("water").Id;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            SetCell(arena.FloorAhead + new Vector3(dx, 0f, dz), water, 0);
        foreach (var parent in quest.Parents) log.ForceEarn(log.Book.Quests[parent]);
        GrantAsSurvival(smith, hot, 3);
        _world.Sounds.ClearPending();

        Assert.True(_world.Throws.ThrowItem(hot, 0, 3, arena.FloorAhead + new Vector3(0.5f, 1.6f, 0.5f), Vector3.Zero, PlayerOf(smith).Inventory));
        for (var i = 0; i < 100 && _world.Drops.All(d => d.BlockId != cold); i++) Tick(0.02);

        Assert.DoesNotContain(_world.Drops, d => d.BlockId == hot);
        Assert.Equal(3, _world.Drops.Where(d => d.BlockId == cold).Sum(d => d.Count));
        Assert.True(log.IsComplete(quest), "the quench quest did not count the cooled heads");
    }

    [Fact]
    public void ARemoteAshUseGrowsAnUnripeCropOnTheServerAndEveryClientSeesIt()
    {
        using var farmer = Connect("Farmer");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(farmer.Server!.Value.Spawn);
        var wheat = ContentRegistry.RequireBlock("wheat_crop");
        var harvest = wheat.Harvest!;
        var crop = arena.FloorAhead + Vector3.UnitY;
        SetCell(arena.FloorAhead, ContentRegistry.RequireBlock("farmland").Id, 0);
        SetCell(crop, wheat.Id, harvest.Reset);
        var ash = ContentRegistry.RequireItem("ash").Id;
        GrantAsSurvival(farmer, ash, 1);

        var aim = Vector3.Normalize(crop + new Vector3(0.5f, 0.4f, 0.5f) - arena.Eye);
        Assert.True(AwaitResult(farmer, SendWorld(farmer, WorldIntent.Use(arena.Eye, aim, crop))), "the ash was refused");
        var grown = CellAt(crop);
        Assert.Equal(wheat.Id, grown.Id);
        Assert.True(grown.State > harvest.Reset && grown.State <= harvest.Ripe);
        Assert.Equal(0, PlayerOf(farmer).Inventory.CountFor(ash));
        AwaitHeard(watcher, crop, wheat.Id, grown.State, "the fertilized crop's new stage");
    }
    [Fact]
    public void ARemoteScytheSweepHarvestsRipeCropsWithoutBreakingThem()
    {
        using var reaper = Connect("Reaper");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(reaper.Server!.Value.Spawn);
        var farmland = ContentRegistry.RequireBlock("farmland").Id;
        var wheat = ContentRegistry.RequireBlock("wheat_crop");
        var harvest = wheat.Harvest!;
        var center = new Vector3(arena.X + 1, arena.Y, arena.Z);
        var crops = new List<Vector3>();
        for (var dz = -1; dz <= 1; dz++)
        {
            var cell = center + new Vector3(0, 0, dz);
            SetCell(cell - Vector3.UnitY, farmland);
            SetCell(cell, wheat.Id, harvest.Ripe);
            crops.Add(cell);
        }
        GrantAsSurvival(reaper, ContentRegistry.RequireItem("copper_scythe").Id, 1);
        var aim = Vector3.Normalize(center + new Vector3(0.5f) - arena.Eye);

        Assert.True(AwaitResult(reaper, SendWorld(reaper, WorldIntent.AttackWith(arena.Eye, aim, NetAttackKind.ScytheReap))), "the sweep was refused");
        Assert.True(AwaitResult(reaper, SendWorld(reaper, WorldIntent.Reap(arena.Eye, aim, center))), "the sweep's harvest was refused");
        Assert.All(crops, cell => Assert.Equal((wheat.Id, harvest.Reset), CellAt(cell)));
        foreach (var cell in crops)
            AwaitHeard(watcher, cell, wheat.Id, harvest.Reset, "a reaped crop's reset");
    }

    [Fact]
    public void AnEggSacARemotePlayerBreaksHatchesSpidersEveryClientSees()
    {
        using var breaker = Connect("Breaker");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(breaker.Server!.Value.Spawn);
        var sac = ContentRegistry.RequireBlock("spider_egg_sac").Id;
        // On the floor beside the breaker, aimed at just under the clutch's top
        var cell = new Vector3(arena.X + 2, arena.Y, arena.Z);
        SetCell(cell, sac);
        var aim = Vector3.Normalize(cell + new Vector3(0.45f, 0.35f, 0.5f) - arena.Eye);
        var spidersBefore = _world.Populations.CaveMobs.Count(m => m is Spider);

        var start = SendWorld(breaker, WorldIntent.BreakStart(arena.Eye, aim, cell));
        Assert.True(AwaitResult(breaker, start));
        for (var waited = 0.0; waited < BareHandSeconds(sac) + 0.05; waited += 0.25)
            Tick(0.25);
        var complete = SendWorld(breaker, WorldIntent.BreakComplete(arena.Eye, aim, cell));
        Assert.True(AwaitResult(breaker, complete), "the sac break was refused");
        Assert.Equal(BlockType.Air, CellAt(cell).Id);
        Assert.True(_world.Populations.CaveMobs.Count(m => m is Spider) > spidersBefore, "the sac hatched nothing");

        var inbox = InboxOf(watcher);
        var sw = Stopwatch.StartNew();
        while (inbox.Entities?.Any(e => e.Kind == NetEntityKind.Spiderling) != true && sw.Elapsed.TotalSeconds < 10)
            Tick(0.05);
        Assert.Contains(inbox.Entities!, e => e.Kind == NetEntityKind.Spiderling);
    }

    [Fact]
    public void ARemoteSwordSwingCutsTheSwingFragileBlocksInItsArcAndEveryClientSeesThemGo()
    {
        using var knight = Connect("Knight");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(knight.Server!.Value.Spawn);
        var web = ContentRegistry.RequireBlock("cobweb").Id;
        Assert.True(BlockType.ById[web]!.CutBySwings);
        // One web ahead in the swing's arc, one behind the player, out of it
        var behind = new Vector3(arena.X - 2, arena.Y + 1, arena.Z);
        SetCell(arena.Front, web);
        SetCell(behind, web);
        GrantAsSurvival(knight, ContentRegistry.RequireItem("bronze_sword").Id, 1);

        Assert.True(AwaitResult(knight, SendWorld(knight, WorldIntent.AttackWith(arena.Eye, arena.AimAtFront, NetAttackKind.SwordCut))));
        Assert.Equal(BlockType.Air, CellAt(arena.Front).Id);
        Assert.Equal(web, CellAt(behind).Id);

        var inbox = InboxOf(watcher);
        var sw = Stopwatch.StartNew();
        while (!inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z)
                                         && c.Id == BlockType.Air) && sw.Elapsed.TotalSeconds < 5)
            Tick(0.05);
        Assert.Contains(inbox.Broadcast, c => (c.X, c.Y, c.Z) == ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z)
                                              && c.Id == BlockType.Air);
    }

    [Fact]
    public void ARemoteSwordSwingShattersAPotAndEveryClientSeesItGo()
    {
        using var knight = Connect("Knight");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(knight.Server!.Value.Spawn);
        var pot = ContentRegistry.RequireBlock("clay_pot").Id;
        // On the arena floor ahead, beside the aim
        var potCell = new Vector3(arena.X + 2, arena.Y, arena.Z + 1);
        SetCell(potCell, pot);
        GrantAsSurvival(knight, ContentRegistry.RequireItem("bronze_sword").Id, 1);

        Assert.True(AwaitResult(knight, SendWorld(knight, WorldIntent.AttackWith(arena.Eye, arena.AimAtFront, NetAttackKind.SwordCut))));
        Assert.Equal(BlockType.Air, CellAt(potCell).Id);

        var inbox = InboxOf(watcher);
        bool Heard(Vector3 cell) => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)cell.X, (int)cell.Y, (int)cell.Z)
                                                              && c.Id == BlockType.Air);
        var sw = Stopwatch.StartNew();
        while (!Heard(potCell) && sw.Elapsed.TotalSeconds < 5)
            Tick(0.05);
        Assert.True(Heard(potCell), "the watcher never heard the pot go");
        // A client does not predict what its swing cuts, so the swinger is sent the break's sound like everyone near
        var shatter = BlockType.BreakSfxOf(pot);
        Assert.Contains(inbox.Sounds, s => s.Group == shatter);
        Assert.Contains(InboxOf(knight).Sounds, s => s.Group == shatter);
    }

    [Fact]
    public void ACrateOutlastsARemoteSwordSwingAndMinedOpenSpillsItsOreForEveryClient()
    {
        using var miner = Connect("Miner");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(miner.Server!.Value.Spawn);
        var crate = ContentRegistry.RequireBlock("ore_crate_copper").Id;
        var ore = ContentRegistry.RequireItem("malachite_ore").Id;
        // An ore crate filled to the rim (stage 1) in front of the miner: the server keeps the stage it was given
        SetCell(arena.Front, crate, 1);
        GrantAsSurvival(miner, ContentRegistry.RequireItem("bronze_sword").Id, 1);

        // A blade's swing shatters a pot; a crate stands through it
        Assert.True(AwaitResult(miner, SendWorld(miner, WorldIntent.AttackWith(arena.Eye, arena.AimAtFront, NetAttackKind.SwordCut))));
        Assert.Equal((crate, (byte)1), CellAt(arena.Front));

        // Mined at the pace its hardness asks, it breaks, and the server spills its ore (never the crate)
        var held = ContentRegistry.RequireItem("bronze_sword");
        var seconds = BreakProgress.RequiredSeconds(Mining.HardnessOf(crate, 1), Mining.BlockDamage(held, crate),
            Mining.BlockHitGapSeconds(held));
        Assert.True(AwaitResult(miner, SendWorld(miner, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front))));
        for (var waited = 0.0; waited < seconds + 0.05; waited += 0.25) Tick(0.25);
        Assert.True(AwaitResult(miner, SendWorld(miner, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front))));
        Assert.Equal(BlockType.Air, CellAt(arena.Front).Id);
        Assert.Contains(_world.Drops, d => d.BlockId == ore);
        Assert.DoesNotContain(_world.Drops, d => d.BlockId == crate);

        var inbox = InboxOf(watcher);
        bool Heard() => inbox.Broadcast.Any(c => (c.X, c.Y, c.Z) == ((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z)
                                                 && c.Id == BlockType.Air);
        var sw = Stopwatch.StartNew();
        while (!Heard() && sw.Elapsed.TotalSeconds < 5)
            Tick(0.05);
        Assert.True(Heard(), "the watcher never heard the crate break");
    }

    [Fact]
    public void ARemoteSwordSwingLeavesPlantsStandingInItsArc()
    {
        using var knight = Connect("Knight");
        var arena = PrepareArena(knight.Server!.Value.Spawn);
        var grass = ContentRegistry.RequireBlock("tall_grass").Id;
        var fernBase = ContentRegistry.RequireBlock("tall_fern").Id;
        var fernTop = ContentRegistry.RequireBlock("tall_fern_top").Id;
        // Both on the arena floor ahead, either side of the aim; the fern is two cells tall
        var grassCell = new Vector3(arena.X + 2, arena.Y, arena.Z + 1);
        var fernCell = new Vector3(arena.X + 2, arena.Y, arena.Z - 1);
        SetCell(grassCell, grass);
        SetCell(fernCell, fernBase);
        SetCell(fernCell + Vector3.UnitY, fernTop);
        GrantAsSurvival(knight, ContentRegistry.RequireItem("bronze_sword").Id, 1);

        Assert.True(AwaitResult(knight, SendWorld(knight, WorldIntent.AttackWith(arena.Eye, arena.AimAtFront, NetAttackKind.SwordCut))));
        Assert.Equal(grass, CellAt(grassCell).Id);
        Assert.Equal(fernBase, CellAt(fernCell).Id);
        Assert.Equal(fernTop, CellAt(fernCell + Vector3.UnitY).Id);
    }

    [Fact]
    public void AnAbortedChopKeepsTheTrunksDamageForEveryClientAndTheNextBreakCountsOnFromIt()
    {
        using var chopper = Connect("Chopper");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(chopper.Server!.Value.Spawn);
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        var natural = WoodState.Encode(WoodState.ThicknessMask, 0, false);
        SetCell(arena.Front, log, natural);
        var axe = ContentRegistry.RequireItem("primitive_axe");
        GrantAsSurvival(chopper, axe.Id, 1);
        Assert.True(Mining.CanMine(log, axe, natural));
        var hit = Mining.BlockDamage(axe);
        var gap = Mining.BlockHitGapSeconds(axe);
        var hardness = Mining.HardnessOf(log, natural);
        Assert.True(hardness > 5f * hit, "the trunk should take several axe hits");

        // Two hits' worth of time, then the player lets go claiming far more than that
        var start = SendWorld(chopper, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(chopper, start));
        for (var t = 0.0; t < gap * 1.2; t += 0.02)
            Tick(0.02);
        var abort = SendWorld(chopper, WorldIntent.BreakAbort(arena.Eye, arena.AimAtFront, arena.Front, hardness * 0.9f));
        Assert.True(AwaitResult(chopper, abort));

        // The server keeps what its clock allows, the trunk stands, and both clients hear the same damage
        var damage = _world.GetChunkManager().ChopDamage;
        Assert.True(damage.TryGet((int)arena.Front.X, (int)arena.Front.Y, (int)arena.Front.Z, out var kept));
        Assert.InRange(kept.Damage, hit * 2f - 1e-4f, hit * 4f + 1e-4f);
        Assert.Equal(log, CellAt(arena.Front).Id);
        var sw = Stopwatch.StartNew();
        while (InboxOf(watcher).Chops.All(c => c.Damage != kept.Damage) && sw.Elapsed.TotalSeconds < 5)
            Tick(0.01);
        Assert.Contains(InboxOf(watcher).Chops, c => c.X == (int)arena.Front.X && c.Damage == kept.Damage);

        // The next break is judged from that damage: it completes in the time the rest of the hits take
        var rest = BreakProgress.RequiredSeconds(hardness, hit, gap, kept.Damage);
        Assert.True(rest < BreakProgress.RequiredSeconds(hardness, hit, gap));
        var again = SendWorld(chopper, WorldIntent.BreakStart(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(chopper, again));
        for (var t = 0.0; t < rest + 0.05; t += 0.02)
            Tick(0.02);
        var complete = SendWorld(chopper, WorldIntent.BreakComplete(arena.Eye, arena.AimAtFront, arena.Front));
        Assert.True(AwaitResult(chopper, complete));
        Assert.NotEqual(log, CellAt(arena.Front).Id);
    }

    [Fact]
    public void ATreeFelledOnTheServerNeverMeshesAndEveryClientFallsIt()
    {
        using var feller = Connect("Feller");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(feller.Server!.Value.Spawn);
        var oak = TreeSpeciesRegistry.Require("oak");
        // A natural trunk standing on the arena floor in front of the feller, three logs above its root
        var root = new Vector3(arena.X + 2, arena.Y, arena.Z);
        SetCell(root, oak.WoodId, WoodState.Encode(3, WoodState.ParentRoot, false));
        for (var dy = 1; dy <= 3; dy++)
            SetCell(root + new Vector3(0, dy, 0), oak.WoodId, WoodState.Encode(3, TreeDirections.Down, false));

        _server.Operators.Add(feller.PlayerName);
        SendModes(feller, NetPlayerFlags.Creative);
        PumpFor(0.05);
        var aim = Vector3.Normalize(root + new Vector3(0.5f) - arena.Eye);
        Assert.True(AwaitResult(feller, SendWorld(feller, WorldIntent.BreakStart(arena.Eye, aim, root))));
        Assert.True(AwaitResult(feller, SendWorld(feller, WorldIntent.BreakComplete(arena.Eye, aim, root))));

        // The server fells it at once and draws nothing: its falling tree builds no mesh to wait for
        for (var dy = 1; dy <= 3; dy++)
            Assert.Equal(BlockType.Air, CellAt(root + new Vector3(0, dy, 0)).Id);
        var tree = Assert.Single(_world.Toppling);
        Assert.True(tree.IsMeshReady);

        // Every client, the feller included, gets the same fell to run
        var sw = Stopwatch.StartNew();
        while ((InboxOf(feller).Fells.Count == 0 || InboxOf(watcher).Fells.Count == 0) && sw.Elapsed.TotalSeconds < 5)
            Tick(0.01);
        foreach (var client in new[] { feller, watcher })
        {
            var fell = Assert.Single(InboxOf(client).Fells);
            for (var dy = 1; dy <= 3; dy++)
                Assert.Contains(fell.Blocks, block => block.Cell == root + new Vector3(0, dy, 0) && block.Id == oak.WoodId);
        }
    }

    [Fact]
    public void AWideTrunkFelledOnTheServerReachesEveryClientShellsAndAll()
    {
        using var feller = Connect("Feller");
        using var watcher = Connect("Watcher");
        var arena = PrepareArena(feller.Server!.Value.Spawn);
        var baobab = TreeSpeciesRegistry.Require("baobab");
        // A three-wide trunk whose base ring is already cut: its root core alone holds a core column
        // ringed by shells, each shell's parent the cell one step toward the core along X, else Z
        var root = new Vector3(arena.X + 3, arena.Y, arena.Z);
        var rootState = WoodState.Encode(WoodState.FullCube, WoodState.ParentRoot, false);
        SetCell(root, baobab.WoodId, rootState);
        var trunk = new Dictionary<Vector3, byte>();
        for (var dy = 1; dy <= 3; dy++)
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var (sx, sz) = dx != 0 ? (dx, 0) : (0, dz);
            var parent = dx == 0 && dz == 0
                ? TreeDirections.Down
                : Enumerable.Range(0, TreeDirections.Count).Single(d =>
                    TreeDirections.Dx[d] == -sx && TreeDirections.Dy[d] == 0 && TreeDirections.Dz[d] == -sz);
            trunk[root + new Vector3(dx, dy, dz)] = WoodState.Encode(WoodState.FullCube, parent, parent != TreeDirections.Down);
        }
        foreach (var (cell, state) in trunk)
            SetCell(cell, baobab.WoodId, state);

        _server.Operators.Add(feller.PlayerName);
        SendModes(feller, NetPlayerFlags.Creative);
        PumpFor(0.05);
        // Low on the root's near face, under the shells' overhang
        var aim = Vector3.Normalize(root + new Vector3(0.5f, 0.1f, 0.5f) - arena.Eye);
        Assert.True(AwaitResult(feller, SendWorld(feller, WorldIntent.BreakStart(arena.Eye, aim, root))));
        Assert.True(AwaitResult(feller, SendWorld(feller, WorldIntent.BreakComplete(arena.Eye, aim, root))));

        // The server drops the whole trunk at once and keeps the root as the stump
        foreach (var cell in trunk.Keys)
            Assert.Equal(BlockType.Air, CellAt(cell).Id);
        Assert.True(TreeStump.TryFind(baobab.WoodId, rootState, out var stump));
        Assert.Equal(stump, CellAt(root).Id);

        // Every client falls the same cells with the same state bytes, so its copy is the same wide trunk
        var sw = Stopwatch.StartNew();
        while ((InboxOf(feller).Fells.Count == 0 || InboxOf(watcher).Fells.Count == 0) && sw.Elapsed.TotalSeconds < 5)
            Tick(0.01);
        foreach (var client in new[] { feller, watcher })
        {
            var fell = Assert.Single(InboxOf(client).Fells);
            foreach (var (cell, state) in trunk)
                Assert.Contains(fell.Blocks, block => block.Cell == cell && block.Id == baobab.WoodId && block.State == state);
        }
    }

    [Fact]
    public void AFelledTreeReachesEveryClientWithItsBlocksPivotAndDirection()
    {
        using var feller = Connect("Feller");
        using var watcher = Connect("Watcher");
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        var leaves = ContentRegistry.RequireBlock("oak_leaves").Id;
        var pivot = new Vector3(10.5f, 64f, -3.5f);
        var away = new Vector3(0f, 0f, 1f);
        List<TopplingTree.FellBlock> blocks =
        [
            new(new Vector3(10, 64, -4), log, 5),
            new(new Vector3(10, 65, -4), log, 7),
            new(new Vector3(9, 66, -5), leaves, 2),
        ];
        _world.Edits.PendingFells.Add(new TreeFell(pivot, away, blocks));

        var sw = Stopwatch.StartNew();
        while ((InboxOf(feller).Fells.Count == 0 || InboxOf(watcher).Fells.Count == 0) && sw.Elapsed.TotalSeconds < 5)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
            DrainAll();
        }

        // Both clients run the fall, the feller included: no client fells anything itself
        foreach (var client in new[] { feller, watcher })
        {
            var fell = Assert.Single(InboxOf(client).Fells);
            Assert.Equal(pivot, fell.Pivot);
            Assert.Equal(away, fell.Away);
            Assert.Equal(blocks, fell.Blocks);
        }
        // Sent once, not on every pump
        Assert.Empty(_world.Edits.PendingFells);
    }

    [Fact]
    public void ADungeonOneGroupMemberDiscoversReachesTheOtherMembersClient()
    {
        using var finder = Connect("Finder");
        using var partner = Connect("Partner");
        void Act(NetworkClient client, NetGroupAction action, string code = "")
        {
            using var writer = new PacketWriter(NetMessage.GroupAction);
            GroupNetCodec.WriteAction(writer, action, code);
            client.Send(writer.ToArray());
        }
        Act(finder, NetGroupAction.Create);
        TickUntil(() => InboxOf(finder).GroupCode != null, "the finder never got a group code");
        Act(partner, NetGroupAction.Join, InboxOf(finder).GroupCode!);
        TickUntil(() => InboxOf(partner).GroupCode == InboxOf(finder).GroupCode, "the partner never joined");

        // The finder discovers a dungeon (what DungeonDiscovery does for a server player); the partner's client gets it
        var mark = new DungeonMark(DungeonRegistry.All.First(s => s.MapIcon != null).Name, 123, -456);
        PlayerOf(finder).Inventory.DungeonMarks.Add(mark);
        PlayerOf(finder).InventoryChanged = true;
        TickUntil(() => InboxOf(partner).Inventory != null && InboxOf(partner).Mirror().DungeonMarks.Contains(mark),
            "the partner's client never got the finder's dungeon");
        Assert.True(PlayerOf(partner).Inventory.DungeonMarks.Contains(mark));
    }

    [Fact]
    public void ABandageLetGoEarlyEndsForTheWatchersAndOnlyAHealCompletesIt()
    {
        using var medic = Connect("Medic");
        using var watcher = Connect("Watcher");
        var spawn = medic.Server!.Value.Spawn;
        var bandage = ContentRegistry.RequireItem("bandage");
        var player = PlayerOf(medic);
        Assert.True(player.Inventory.Add(bandage.Id, 2, autoEquip: false));
        Assert.True(player.Inventory.PickBlock(bandage.Id));
        player.Status.TakeDamage(40);
        var hurt = player.Status.Health;
        var inbox = InboxOf(watcher);

        // What the watcher's client does with the list: the medic's body, fed every action it is sent
        var body = new VoxelEngine.Networking.Client.RemotePlayer(1, "Medic", VoxelEngine.Player.PlayerRig.BuiltIn());
        var last = NetPlayerAction.None;
        byte seq = 0;
        void AwaitAction(NetPlayerAction action)
        {
            var sw = Stopwatch.StartNew();
            while (!(inbox.ListedActions.TryGetValue("Medic", out var listed) && listed == action) && sw.Elapsed.TotalSeconds < 10)
                Tick(0.05);
            Assert.True(inbox.ListedActions.TryGetValue("Medic", out var seen) && seen == action, $"the watcher never saw {action}");
            if (action != last) body.SetTarget(spawn, -90f, 0f, NetPlayerFlags.None, action, ++seq, heldId: bandage.Id);
            last = action;
        }
        void Animate(float seconds)
        {
            for (var t = 0f; t < seconds; t += 1f / 60f) body.Update(1f / 60f);
        }
        body.SetTarget(spawn, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, seq, heldId: bandage.Id);

        // The wind-up shows, changes nothing, and ends for the watcher when the medic lets go
        Assert.True(AwaitResult(medic, SendWorld(medic, WorldIntent.UseCharge(spawn, -Vector3.UnitZ, offhand: false))));
        AwaitAction(NetPlayerAction.UseCharge);
        Animate(bandage.UseSeconds * 0.5f);
        Assert.True(body.Model.Wrap.Wound > 0f);
        Assert.True(AwaitResult(medic, SendWorld(medic, WorldIntent.Shoot(spawn, -Vector3.UnitZ, 0f, offhand: false))));
        AwaitAction(NetPlayerAction.BowLowered);
        Animate(0.5f);
        Assert.Equal(0f, body.Model.Wrap.Wound);
        Assert.False(body.Model.Wrap.Healed);
        Assert.Equal(hurt, player.Status.Health);
        Assert.Equal(2, player.Inventory.CountFor(bandage.Id));

        // Wound on again and used: the heal and the spent bandage come together, and with them the watcher's cue
        Assert.True(AwaitResult(medic, SendWorld(medic, WorldIntent.UseCharge(spawn, -Vector3.UnitZ, offhand: false))));
        AwaitAction(NetPlayerAction.UseCharge);
        Animate(bandage.UseSeconds);
        Assert.False(body.Model.Wrap.Healed);
        Assert.True(AwaitResult(medic, SendWorld(medic, WorldIntent.Use(spawn, -Vector3.UnitZ, null))));
        Assert.True(player.Status.Health > hurt);
        Assert.Equal(1, player.Inventory.CountFor(bandage.Id));
        AwaitAction(NetPlayerAction.Punch);
        Assert.True(body.Model.Wrap.Healed);
        Assert.True(body.Model.Wrap.TakeHealCue());
    }
}
