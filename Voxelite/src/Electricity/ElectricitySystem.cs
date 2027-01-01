using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Electricity;

/// <summary>
/// One world's electricity (docs/agents/electricity.md): the wires, the networks they make, the batteries' charges, what a
/// live wire does to a body and what the players' clicks do to the wires. The authoritative side hangs, cuts and drops
/// wires and runs the networks; a client holds the server's copy of the wires and readings and only aims its own preview.
/// Built and updated by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class ElectricitySystem
{
    private const string HangSfx = "insert_soft";
    private const string FallSfx = "break_plant";
    private const string CutSfx = "hit_metal";
    private const float ForgetSeconds = 2f;

    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly WireWatch? _watch;
    private readonly WireShock? _shock;
    private readonly bool _serverMode;
    private float _forgetIn;

    internal ElectricitySystem(World world, ChunkManager chunks, PowerManager power, KilnManager kilns, bool clientMode,
        bool serverMode)
    {
        _world = world;
        _chunks = chunks;
        _serverMode = serverMode;
        Networks = new ElectricManager(Graph, power, kilns, Batteries);
        Clicks = new WireClicks(this, world, clientMode);
        Graph.Journaling = serverMode;
        if (clientMode) return;
        _watch = new WireWatch(Graph, chunks);
        _shock = new WireShock(world, Graph, Networks);
        chunks.CellWrites.Track += _watch.OnCellWritten;
    }

    /// <summary>The wires.</summary>
    public WireGraph Graph { get; } = new();

    /// <summary>The networks the wires make.</summary>
    public ElectricManager Networks { get; }

    /// <summary>What each battery holds.</summary>
    public BatteryCharges Batteries { get; } = new();

    /// <summary>What the local player's clicks do to the wires.</summary>
    public WireClicks Clicks { get; }

    /// <summary>One frame, after the shafts turned: wires that lost a connector fall, the networks balance and live wires
    /// shock. A client only aims the local player's preview.</summary>
    public void Update(float deltaTime)
    {
        if (_watch != null)
        {
            foreach (var span in _watch.TakeFallen()) Fall(span);
            Networks.Update(deltaTime, _chunks);
            _shock!.Update(deltaTime);
            if ((_forgetIn -= deltaTime) <= 0f)
            {
                _forgetIn = ForgetSeconds;
                Networks.ForgetGone(_chunks);
            }
        }
        if (!_serverMode) Clicks.Update(_world.LocalPlayer.LocalContext(), World.InteractionReach);
    }

    /// <summary>Judges every wire's connectors anew as their chunks load, for a world that was just opened.</summary>
    public void JudgeAll() => _watch?.MarkAll();

    /// <summary>Hangs a wire of <paramref name="itemId"/> between two connectors for <paramref name="player"/>, who pays
    /// its length (a creative player nothing). False when the rules, the reach or the pack say no.</summary>
    public bool Hang(PlayerContext player, (int X, int Y, int Z) start, (int X, int Y, int Z) end, ushort itemId)
    {
        if (WireOf(itemId) == null || !InReach(player, MiddleOf(end))) return false;
        var plan = Judge(player, WireRules.Plan(_chunks, Graph, start, end, itemId));
        if (plan.Verdict != WireVerdict.Ok) return false;
        if (!player.IsCreative) player.Inventory.Remove(itemId, plan.Items);
        var span = Graph.Hang(start, end, itemId, plan.Curve);
        _world.Sounds.PlayAt(HangSfx, span.Curve.To);
        return true;
    }

    /// <summary>Takes a wire down for a player with a wirecutter in hand, and gives it back (what does not fit drops at
    /// the player; a creative player gets nothing). False when it is gone or out of reach.</summary>
    public bool Cut(PlayerContext player, int spanId)
    {
        if (Graph.Span(spanId) is not { } span || player.Inventory.HeldItem is not { CutsWire: true }
            || !span.Curve.ComesWithin(World.InteractionReach + 1f, player.Eye, Vector3.Zero))
            return false;
        Graph.Remove(spanId);
        _world.Sounds.PlayAt(CutSfx, span.Curve.PointAt(0.5f));
        if (player.IsCreative) return true;
        var left = span.Items - player.Inventory.AddUpTo(span.ItemId, span.Items);
        _world.DropSpawner.SpawnAt(span.ItemId, player.Eye, count: left);
        return true;
    }

    /// <summary>A plan with the wire <paramref name="player"/> holds judged too.</summary>
    public WirePlan Judge(PlayerContext player, WirePlan plan) =>
        plan.Verdict == WireVerdict.Ok && !player.IsCreative && player.Inventory.CountFor(plan.ItemId) < plan.Items
            ? plan with { Verdict = WireVerdict.NoWire }
            : plan;

    /// <summary>A client takes the server's wires (<see cref="Net.WireNetCodec"/>).</summary>
    public void ApplyWires(PacketReader reader) => Net.WireNetCodec.Apply(reader, Graph);

    // A wire that hangs from nothing: it drops as its items under its middle
    private void Fall(WireSpan span)
    {
        if (!Graph.Remove(span.Id)) return;
        var at = span.Curve.PointAt(0.5f);
        _world.Sounds.PlayAt(FallSfx, at);
        _world.DropSpawner.SpawnAt(span.ItemId, at, count: span.Items);
    }

    private static Items.WireProfile? WireOf(ushort itemId) => Items.ItemRegistry.TryGet(itemId)?.Wire;

    private static bool InReach(PlayerContext player, Vector3 at) => Vector3.Distance(player.Eye, at) <= World.InteractionReach + 1f;

    private static Vector3 MiddleOf((int X, int Y, int Z) cell) => new Vector3(cell.X, cell.Y, cell.Z) + new Vector3(0.5f);
}
