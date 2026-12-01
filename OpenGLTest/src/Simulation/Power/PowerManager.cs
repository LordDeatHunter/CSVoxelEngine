using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// The power networks of the loaded world (plans/TODO.md P-19): every <see cref="PowerConfig.SweepSeconds"/> it rescans the
/// loaded chunks whose palette holds a power block and rebuilds the networks (<see cref="PowerNetworks"/>), so no edit path
/// needs a hook of its own. The authoritative side (singleplayer, the server) runs the sources: a hand crank a player
/// turned (<see cref="Crank"/>) spins its network up to its output and runs down over
/// <see cref="PowerConfig.CrankSpinSeconds"/>, a water wheel turns at its output while water touches it below or beside, a
/// windmill at its output scaled by the wind (<see cref="WindStrength"/>), and a network turns at its strongest source, unless its machines draw more than its running sources' capacity
/// (stalled) or its gearboxes disagree (jammed): then it stands still. A client builds the same networks from its
/// mirrored cells and takes only each network's speed, capacity and stall from the server (<see cref="WriteNet"/>/
/// <see cref="ReadNet"/>, by the network's key at the end of the station snapshot). Both sides turn each network's angle
/// by its speed for the power pass. Main thread only.
/// </summary>
public sealed class PowerManager(Func<(int X, int Y, int Z), bool>? steam = null)
{
    private static BlockIdMask? _powerIds;
    private readonly Dictionary<(int X, int Y, int Z), PowerCell> _cells = new();
    private readonly Dictionary<(int X, int Y, int Z), PowerNetwork> _networkOf = new();
    private readonly Dictionary<(int X, int Y, int Z), float> _crankLeft = new();
    private readonly Dictionary<(int X, int Y, int Z), MirroredNetwork> _mirrored = new();
    private List<PowerNetwork> _networks = [];
    private float _sweepClock;

    // What the server sent for one network
    private readonly record struct MirroredNetwork(float Speed, float Capacity, bool Stalled);

    /// <summary>The networks found at the last sweep.</summary>
    public IReadOnlyList<PowerNetwork> Networks => _networks;

    /// <summary>Whether any power block is loaded.</summary>
    public bool HasAny => _networks.Count > 0;

    // Every power block, and the parts of every machine structure (they join through their anchor)
    private static BlockIdMask PowerIds => _powerIds ??= new BlockIdMask(BlockType.Types.Values
        .Where(t => t.Power != null || (t.MultiblockAnchorId != 0 && BlockType.ById[t.MultiblockAnchorId]?.Power != null))
        .Select(t => t.Id));

    /// <summary>A player turned the crank at <paramref name="cell"/>: its spin starts over. False when no crank stands
    /// there. Authoritative (a client's own call only predicts what the server sends back).</summary>
    public bool Crank(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)
            || BlockType.ById[id]?.Power is not { Kind: PowerKind.Crank })
            return false;
        _crankLeft[cell] = PowerConfig.CrankSpinSeconds;
        return true;
    }

    /// <summary>The speed the server last sent for the network keyed <paramref name="key"/> (a client; 0 for none).</summary>
    internal float MirroredSpeedOf((int X, int Y, int Z) key) => _mirrored.GetValueOrDefault(key).Speed;

    /// <summary>The network the cell belongs to, or null.</summary>
    public PowerNetwork? NetworkAt((int X, int Y, int Z) cell) => _networkOf.GetValueOrDefault(cell);

    /// <summary>The speed the cell turns at (0 for a cell in no network): what a machine there is driven at.</summary>
    public float SpeedAt((int X, int Y, int Z) cell) =>
        _networkOf.TryGetValue(cell, out var network) ? network.SpeedOf(cell) : 0f;

    /// <summary>Whether a power block that spins (a shaft, a crank, a wheel or a clutch) points its end at the quern in
    /// <paramref name="quern"/> (it lies along the axis the quern is on, in the next cell) and its network turns: what
    /// drives the quern (<see cref="QuernManager"/>).</summary>
    public bool TurnsQuern((int X, int Y, int Z) quern)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            var (sx, sy, sz) = PowerNetworks.Step(axis);
            foreach (var sign in new[] { 1, -1 })
            {
                var next = (quern.X + sx * sign, quern.Y + sy * sign, quern.Z + sz * sign);
                if (_cells.TryGetValue(next, out var power) && DrivesQuern(power, axis) && SpeedAt(next) > 0f) return true;
            }
        }
        return false;
    }

    private static bool DrivesQuern(PowerCell power, int axisToQuern) => power.Axis == axisToQuern && power.Profile.Spins;

    /// <summary>
    /// One frame: rescans and rebuilds the networks every <see cref="PowerConfig.SweepSeconds"/>, sets each network's
    /// speed, capacity and stall (from its sources when <paramref name="authoritative"/>, else from the server's) and turns
    /// its angle.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, bool authoritative)
    {
        if (deltaTime <= 0f) return;
        _sweepClock -= deltaTime;
        if (_sweepClock <= 0f)
        {
            _sweepClock = PowerConfig.SweepSeconds;
            Sweep(chunks);
        }

        if (authoritative) RunDownCranks(deltaTime);
        foreach (var network in _networks)
        {
            if (authoritative) RunSources(network, chunks);
            else
            {
                var mirrored = _mirrored.GetValueOrDefault(network.Key);
                network.Speed = mirrored.Speed;
                network.Capacity = mirrored.Capacity;
                network.Stalled = mirrored.Stalled;
            }
            network.Angle = (network.Angle + network.Speed * PowerConfig.RevolutionsPerSecond * MathF.Tau * deltaTime)
                            % PowerNetworks.AnglePeriod;
        }
    }

    /// <summary>Every machine of the networks with the speed it turns at (<see cref="MachineManager"/>).</summary>
    public IEnumerable<((int X, int Y, int Z) Cell, PowerProfile Profile, float Speed)> Machines()
    {
        foreach (var network in _networks)
        foreach (var cell in network.Cells)
            if (cell.Works)
                yield return (cell.Cell, cell.Profile, network.SpeedOf(cell.Cell));
    }

    /// <summary>Every power block that spins (<see cref="PowerProfile.Spins"/>: not the machines and gearboxes, which the
    /// chunk draws) with the angle it has turned to, for the power pass.</summary>
    public IEnumerable<(Vector3 Cell, ushort Id, byte State, float Angle)> PowerView(ChunkManager chunks)
    {
        foreach (var network in _networks)
        foreach (var cell in network.Cells)
        {
            if (!cell.Profile.Spins) continue;
            if (!chunks.TryGetCell(cell.Cell.X, cell.Cell.Y, cell.Cell.Z, out var id, out var state) || id != cell.Id) continue;
            var angle = network.Angle * network.RatioOf(cell.Cell) % MathF.Tau;
            yield return (new Vector3(cell.Cell.X, cell.Cell.Y, cell.Cell.Z), id, state, angle);
        }
    }

    /// <summary>Writes each network's key, speed (in 255ths of <see cref="PowerProfile.MaxOutput"/>), capacity and
    /// stall.</summary>
    public void WriteNet(PacketWriter writer)
    {
        writer.Write(_networks.Count);
        foreach (var network in _networks)
        {
            writer.Write(network.Key.X);
            writer.Write(network.Key.Y);
            writer.Write(network.Key.Z);
            writer.Write((byte)Math.Clamp((int)MathF.Round(network.Speed / PowerProfile.MaxOutput * 255f), 0, 255));
            writer.Write(network.Capacity);
            writer.Write(network.Stalled);
        }
    }

    /// <summary>Takes the server's network speeds, capacities and stalls, by key (a client).</summary>
    public void ReadNet(PacketReader reader)
    {
        _mirrored.Clear();
        var count = reader.ReadInt();
        for (var i = 0; i < count; i++)
        {
            var key = (reader.ReadInt(), reader.ReadInt(), reader.ReadInt());
            var speed = reader.ReadByte() / 255f * PowerProfile.MaxOutput;
            var capacity = Math.Clamp(StationNetCodec.ReadFinite(reader), 0f, PowerProfile.MaxLoad * PowerConfig.MaxNetworkCells);
            _mirrored[key] = new MirroredNetwork(speed, capacity, reader.ReadBool());
        }
    }

    // Finds every power block of the loaded chunks and rebuilds the networks, keeping each surviving network's angle
    private void Sweep(ChunkManager chunks)
    {
        _cells.Clear();
        foreach (var (cell, id) in PaletteSweep.CellsHolding(chunks, PowerIds))
        {
            if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out var state)) continue;
            if (BlockType.ById[id]!.Power is { } own && BlockType.ById[id]!.MultiblockSize == 0)
            {
                _cells[cell] = new PowerCell(cell, id, own, PowerNetworks.AxisOf(state), state);
                continue;
            }
            // A cell of a machine structure: the anchor's profile and axis (its facing), under the anchor's name
            if (!Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out var anchor, out var facing, out var anchorType)
                || anchorType?.Power is not { } profile)
                continue;
            _cells[cell] = new PowerCell(cell, id, profile, PowerNetworks.AxisOf((byte)facing), state,
                ((int)anchor.X, (int)anchor.Y, (int)anchor.Z));
        }

        var angles = _networks.ToDictionary(n => n.Key, n => n.Angle);
        _networks = PowerNetworks.Build(_cells);
        _networkOf.Clear();
        foreach (var network in _networks)
        {
            network.Angle = angles.GetValueOrDefault(network.Key);
            foreach (var cell in network.Cells)
            {
                _networkOf[cell.Cell] = network;
                // A quern at the end of a spinning block is driven by it, and draws on its network like a machine
                if (!cell.Profile.Spins) continue;
                var (sx, sy, sz) = PowerNetworks.Step(cell.Axis);
                foreach (var sign in new[] { 1, -1 })
                    if (chunks.TryGetCell(cell.Cell.X + sx * sign, cell.Cell.Y + sy * sign, cell.Cell.Z + sz * sign, out var end, out _)
                        && BlockType.ById[end]?.Renderer == BlockRenderer.Quern)
                        network.Draw += PowerConfig.QuernDraw * network.RatioOf(cell.Cell);
            }
        }
        // A crank that is gone stops counting
        foreach (var cell in _crankLeft.Keys.Where(c => !_cells.ContainsKey(c)).ToList()) _crankLeft.Remove(cell);
    }

    private void RunDownCranks(float deltaTime)
    {
        foreach (var cell in _crankLeft.Keys.ToList())
        {
            var left = _crankLeft[cell] - deltaTime;
            if (left <= 0f) _crankLeft.Remove(cell);
            else _crankLeft[cell] = left;
        }
    }

    // A network carries the summed capacity of its running sources (a crank while its spin lasts, a water wheel while
    // water touches it) and would turn at its strongest source, each source's output taken back to the key cell's side of
    // the gearboxes; it stands still when its draw is over that capacity (stalled) or its gearboxes jam it
    private void RunSources(PowerNetwork network, ChunkManager chunks)
    {
        var speed = 0f;
        var capacity = 0f;
        foreach (var cell in network.Cells)
        {
            if (!cell.Profile.IsSource) continue;
            var output = cell.Profile.Kind switch
            {
                PowerKind.Crank => cell.Profile.Output
                                   * MathUtils.Clamp01(_crankLeft.GetValueOrDefault(cell.Cell) / PowerConfig.CrankSpinSeconds),
                PowerKind.Windmill => cell.Profile.Output * WindStrength(chunks, cell),
                PowerKind.SteamEngine => steam?.Invoke(cell.Cell) == true ? cell.Profile.Output : 0f,
                _ => WaterTouches(chunks, cell.Cell) ? cell.Profile.Output : 0f,
            };
            if (output <= 0f) continue;
            capacity += cell.Profile.Capacity;
            speed = MathF.Max(speed, output / network.RatioOf(cell.Cell));
        }
        network.Capacity = capacity;
        network.Stalled = capacity > 0f && network.Draw > capacity;
        network.Speed = network.Stalled || network.Jammed ? 0f : MathF.Min(speed, PowerProfile.MaxOutput);
    }

    /// <summary>
    /// How strongly the wind turns a windmill at <paramref name="windmill"/>: 0 while anything solid stands in the disc its
    /// sails sweep (<see cref="PowerConfig.WindmillSweepRadius"/> round the hub, across its axis), else from
    /// <see cref="PowerConfig.WindmillCalmShare"/> at sea level up to 1 at <see cref="PowerConfig.WindmillFullHeight"/>
    /// above it.
    /// </summary>
    public static float WindStrength(ChunkManager chunks, PowerCell windmill)
    {
        var (x, y, z) = windmill.Cell;
        var radius = PowerConfig.WindmillSweepRadius;
        for (var a = -radius; a <= radius; a++)
        for (var b = -radius; b <= radius; b++)
        {
            if (a == 0 && b == 0) continue;
            var cell = windmill.Axis switch
            {
                0 => (x, y + a, z + b),
                1 => (x + a, y, z + b),
                _ => (x + a, y + b, z),
            };
            if (!chunks.TryGetCell(cell.Item1, cell.Item2, cell.Item3, out var id, out _) || BlockType.IsSolid(id)) return 0f;
        }
        var height = MathUtils.Clamp01((y - WorldGenerationConfig.SeaLevel) / PowerConfig.WindmillFullHeight);
        return PowerConfig.WindmillCalmShare + (1f - PowerConfig.WindmillCalmShare) * height;
    }

    // Water (a fluid that does not glow) in the cell below or one beside
    private static bool WaterTouches(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        foreach (var (dx, dy, dz) in new[] { (0, -1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1) })
        {
            if (!chunks.TryGetCell(cell.X + dx, cell.Y + dy, cell.Z + dz, out var id, out _)) continue;
            if (BlockType.IsFluid(id) && BlockType.Emission[id] == 0) return true;
        }
        return false;
    }
}
