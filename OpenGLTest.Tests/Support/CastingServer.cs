using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Commands;
using VoxelEngine.Entities;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Tests.Magic;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// A loopback server on a flat stone world for the spell tests: joined mages holding a crystal staff, what each
/// client was sent (its intents' answers, the staff looks of the player list, the spell bodies), mobs set on the
/// floor, and a cast run on the server exactly as an intent's is. A test class owns one and disposes it; such a class
/// swaps the world seed, so it belongs to the <c>Worldgen seed</c> collection.
/// </summary>
internal sealed class CastingServer : IDisposable
{
    /// <summary>What one client was sent.</summary>
    public sealed class Inbox
    {
        public int Seq;
        public readonly Dictionary<int, bool> Results = new();
        public readonly Dictionary<string, StaffLook> ListedStaff = new();
        public readonly HashSet<SpellBodyShape> ShapesShown = [];
        public readonly List<SpellBodyView> Bodies = [];
        public uint EffectMask;

        // The newest station snapshot, as it came
        public byte[]? Stations;
        public readonly Dictionary<string, uint> ListedEffects = new();
        public readonly Dictionary<string, NetPlayerAction> ListedActions = new();

        /// <summary>The glider each listed player holds open in the newest player list (an item id, 0 for none), by name.</summary>
        public readonly Dictionary<string, ushort> ListedGlider = new();

        /// <summary>The wire id of the animal each listed player milks in the newest player list (0 for none), by name.</summary>
        public readonly Dictionary<string, int> ListedMilked = new();

        /// <summary>How many <see cref="NetMessage.GlideRefused"/> messages arrived.</summary>
        public int GlideRefusals;

        /// <summary>What the client was told to show of a Lost Garden, and the starts (true) and ends of its own scenes.</summary>
        public readonly List<GardenShow> GardenShows = [];
        public readonly List<bool> Scenes = [];

        /// <summary>Where the client was put, and the way it was turned (NaN for none), oldest first.</summary>
        public readonly List<(Vector3 Eye, float Yaw)> Corrections = [];
        public readonly List<SpellFx> SpellFx = [];
        public readonly List<BlockDamageCodec.Cell> BlockDamage = [];
        public List<NetEntity> Entities = [];

        /// <summary>The cells the client was told of, by a broadcast or an intent's correction, oldest first.</summary>
        public readonly List<NetCellChange> Cells = [];

        /// <summary>The newest <see cref="NetMessage.InventoryState"/> snapshot, or null before the first.</summary>
        public PlayerSaveData.InventoryData? Inventory;

        /// <summary>The newest <see cref="NetMessage.GardenPuzzles"/> list.</summary>
        public List<GardenPuzzleState> Puzzles = [];
    }

    private readonly Dictionary<NetworkClient, Inbox> _inboxes = new(ReferenceEqualityComparer.Instance);

    public CastingServer()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        FloorY = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, FloorY,
            Stone, Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        World = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, worldSource: source);
        Server = new GameServer(World, "Test World", WorldSeed.Default, 0);
        Server.Start();
    }

    public World World { get; }

    public GameServer Server { get; }

    /// <summary>The y of the stone floor's cells; a mob's feet stand at <c>FloorY + 1</c>.</summary>
    public int FloorY { get; }

    public static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    public IReadOnlyList<SpellBody> Bodies => World.Circles.Bodies;

    public void Dispose()
    {
        Server.Dispose();
        World.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    public Inbox InboxOf(NetworkClient client) => _inboxes[client];

    public NetworkClient Connect(string name)
    {
        // A long handshake window: other sessions load this machine
        var client = new NetworkClient(new ServerAddress("127.0.0.1", Server.BoundPort), name, 30.0);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 30)
        {
            Server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);
        _inboxes[client] = new Inbox();
        return client;
    }

    public void Tick(double dt = 0.02)
    {
        World.Update(dt, null);
        // What a client would refuse is named here, by the body that carries it
        foreach (var body in Bodies)
        {
            var view = body.View;
            Assert.True(float.IsFinite(view.Position.Length() + view.Velocity.Length() + view.Radius)
                        && view.Radius is >= 0f and <= SpellBodiesCodec.MaxRadius,
                $"a {body.GetType().Name} at {view.Position} moving {view.Velocity} with radius {view.Radius} cannot be sent");
        }
        Server.Pump(dt);
        Thread.Sleep(1);
        foreach (var (client, inbox) in _inboxes)
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                var message = reader.Message; // reads the byte, so once a packet
                switch (message)
                {
                    case NetMessage.IntentResult:
                        var seq = reader.ReadInt();
                        inbox.Results[seq] = reader.ReadBool();
                        break;
                    case NetMessage.BlockChanges or NetMessage.BlockCorrection:
                        if (message == NetMessage.BlockCorrection) reader.ReadInt();
                        for (var left = reader.ReadInt(); left > 0; left--) inbox.Cells.Add(NetCellChangeCodec.Read(reader));
                        break;
                    case NetMessage.InventoryState:
                        reader.ReadInt();
                        inbox.Inventory = InventoryNetCodec.Decode(reader.ReadBytes());
                        break;
                    case NetMessage.PlayerList:
                        inbox.ListedStaff.Clear();
                        foreach (var listed in PlayerListRecord.ReadAll(reader))
                        {
                            inbox.ListedStaff[listed.Name] = listed.Staff;
                            inbox.ListedEffects[listed.Name] = listed.Effects;
                            inbox.ListedGlider[listed.Name] = listed.Glider;
                            inbox.ListedMilked[listed.Name] = listed.Milked;
                            if (listed.Action != NetPlayerAction.None) inbox.ListedActions[listed.Name] = listed.Action;
                        }
                        break;
                    case NetMessage.GlideRefused:
                        inbox.GlideRefusals++;
                        break;
                    case NetMessage.GardenPuzzles:
                        inbox.Puzzles = GardenPuzzleNetCodec.Read(reader);
                        break;
                    case NetMessage.GardenShow:
                        inbox.GardenShows.Add(GardenNetCodec.ReadShow(reader));
                        break;
                    case NetMessage.Scene:
                        inbox.Scenes.Add(SceneNetCodec.Read(reader).Length > 0);
                        break;
                    case NetMessage.PlayerCorrection:
                        reader.ReadInt();
                        inbox.Corrections.Add((reader.ReadVector3(), reader.ReadFloat()));
                        break;
                    case NetMessage.EntityList:
                        inbox.Entities = Enumerable.Range(0, reader.ReadInt()).Select(_ => NetEntityCodec.Read(reader)).ToList();
                        break;
                    case NetMessage.PlayerStatus:
                        inbox.EffectMask = PlayerStatusCodec.Read(reader).EffectMask;
                        break;
                    case NetMessage.SpellFx:
                        var fx = new List<SpellFx>();
                        SpellFxCodec.Read(reader, fx);
                        inbox.SpellFx.AddRange(fx);
                        break;
                    case NetMessage.BlockDamage:
                        var damaged = new List<BlockDamageCodec.Cell>();
                        BlockDamageCodec.Read(reader, damaged);
                        inbox.BlockDamage.AddRange(damaged);
                        break;
                    case NetMessage.StationState:
                        inbox.Stations = payload;
                        break;
                    case NetMessage.SpellBodies:
                        SpellBodiesCodec.Read(reader, inbox.Bodies);
                        foreach (var body in inbox.Bodies) inbox.ShapesShown.Add(body.Shape);
                        break;
                }
            }
    }

    public void TickUntil(Func<bool> done, string what, double seconds = 60)
    {
        // A generous deadline: other sessions load this machine, and a tick can take a long while
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < seconds) Tick();
        Assert.True(done(), what);
    }

    /// <summary>Simulates <paramref name="seconds"/> of the world's own time.</summary>
    public void TickFor(double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.02) Tick();
    }

    /// <summary>A joined player holding a crystal staff, the floor around it loaded.</summary>
    public (NetworkClient Client, ServerPlayer Player) Mage(string name)
    {
        var client = Connect(name);
        Assert.True(Server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        StaffFixture.Hold(player.Inventory, "crystal_staff", out _, out _);
        var feet = player.Position;
        var chunks = World.GetChunkManager();
        TickUntil(() => chunks.GetBlockGlobal((int)MathF.Floor(feet.X) + 14, FloorY, (int)MathF.Floor(feet.Z)) == Stone
                        && chunks.GetBlockGlobal((int)MathF.Floor(feet.X) - 14, FloorY, (int)MathF.Floor(feet.Z)) == Stone,
            "the floor around the mage loaded");
        return (client, player);
    }

    /// <summary>Binds the circle written as <paramref name="text"/> into the staff's first slot for free and
    /// returns what it reads as.</summary>
    public static SpellReading Bind(ServerPlayer player, string text)
    {
        Assert.True(SpellCircle.TryParse(text, out var circle), $"'{text}' is no circle");
        Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(player.Inventory, 0, circle, creative: true));
        Assert.True(CircleCompiler.TryCompile(circle, out var reading, out _));
        return reading;
    }

    /// <summary>Sets a mob on the floor <paramref name="ahead"/> blocks along +X of <paramref name="player"/> and
    /// <paramref name="aside"/> along +Z.</summary>
    public Mob Spawn(ServerPlayer player, float ahead, float aside = 0f, string entity = "slime", int size = 0)
    {
        var before = World.Mobs.Count;
        var eye = player.Position;
        Assert.True(World.SpawnEntity(entity, new Vector3(eye.X + ahead, FloorY + 1f, eye.Z + aside), size));
        Assert.Equal(before + 1, World.Mobs.Count);
        return World.Mobs[^1];
    }

    /// <summary>Runs one cast of the staff's first slot on the server, aimed from the player's eye at
    /// <paramref name="at"/>, with no pacing between casts.</summary>
    public CastVerdict Cast(ServerPlayer player, Vector3 at, float charge = 0f)
    {
        var eye = player.Position;
        player.Aim(eye, Vector3.Normalize(at - eye));
        return World.CastFor(player.Context, 0, new CastPacing(), World.Now, 0, charge);
    }

    /// <summary>Runs one cast of the staff's first slot on the player itself (sneak + right-click) on the server,
    /// with no pacing between casts.</summary>
    public CastVerdict CastSelf(ServerPlayer player, float charge = 0f) =>
        World.CastFor(player.Context, 0, new CastPacing(), World.Now, 0, charge, onSelf: true);

    /// <summary>A joined mage in survival with a full pool of mana, so a self cast can reach it.</summary>
    public (NetworkClient Client, ServerPlayer Player) SurvivalMage(string name)
    {
        var (client, mage) = Mage(name);
        mage.Creative = false;
        mage.Status.Mana.Restore(10000f);
        return (client, mage);
    }

    /// <summary>The point <paramref name="ahead"/> blocks along +X of the player's eye, at chest height over the floor.</summary>
    public Vector3 Ahead(ServerPlayer player, float ahead, float aside = 0f) =>
        new(player.Position.X + ahead, FloorY + 1.5f, player.Position.Z + aside);

    public void Send(NetworkClient client, WorldIntent intent)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_inboxes[client].Seq, intent);
        client.Send(writer.ToArray());
    }

    public void Send(NetworkClient client, InventoryIntent intent)
    {
        using var writer = new PacketWriter(NetMessage.InventoryRequest);
        writer.Write(++_inboxes[client].Seq);
        InventoryIntentCodec.Write(writer, intent);
        client.Send(writer.ToArray());
    }

    public void SetCell(int x, int y, int z, ushort id)
    {
        var chunk = World.GetChunkManager().ChunkAt(x, y, z);
        Assert.NotNull(chunk);
        var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
        chunk!.SetBlockRaw(lx, ly, lz, id, 0);
    }

    /// <summary>Kills every mob, so the next one set down is the only one.</summary>
    public void ClearMobs() => World.KillMobs(MobSelector.All);

    /// <summary>The bodies of <paramref name="shape"/> now alive on the server.</summary>
    public List<SpellBody> BodiesOf(SpellBodyShape shape) => Bodies.Where(b => b.Shape == shape).ToList();
}
