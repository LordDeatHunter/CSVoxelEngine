using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// The power networks of the loaded world (plans/TODO.md P-19): every <see cref="PowerConfig.SweepSeconds"/> it rescans the
/// loaded chunks whose palette holds a power block and rebuilds the networks (<see cref="PowerNetworks"/>), so no edit path
/// needs a hook of its own. The authoritative side (singleplayer, the server) runs the sources: a hand crank a player
/// turned (<see cref="Crank"/>) spins its network up to its output and runs down over
/// <see cref="PowerConfig.CrankSpinSeconds"/>, a water wheel turns at its output while water touches it below or beside,
/// and a network turns at its strongest source. A client builds the same networks from its mirrored cells and takes only
/// each network's speed from the server (<see cref="WriteNet"/>/<see cref="ReadNet"/>, by the network's key at the end of
/// the station snapshot). Both sides turn each network's angle by its speed for the power pass. Main thread only.
/// </summary>
public sealed class PowerManager
{
    private static HashSet<ushort>? _powerIds;
    private readonly Dictionary<(int X, int Y, int Z), PowerCell> _cells = new();
    private readonly Dictionary<(int X, int Y, int Z), PowerNetwork> _networkOf = new();
    private readonly Dictionary<(int X, int Y, int Z), float> _crankLeft = new();
    private readonly Dictionary<(int X, int Y, int Z), float> _mirroredSpeeds = new();
    private List<PowerNetwork> _networks = [];
    private float _sweepClock;

    /// <summary>The networks found at the last sweep.</summary>
    public IReadOnlyList<PowerNetwork> Networks => _networks;

    /// <summary>Whether any power block is loaded.</summary>
    public bool HasAny => _networks.Count > 0;

    private static HashSet<ushort> PowerIds => _powerIds ??=
        BlockType.Types.Values.Where(t => t.Power != null).Select(t => t.Id).ToHashSet();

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
    internal float MirroredSpeedOf((int X, int Y, int Z) key) => _mirroredSpeeds.GetValueOrDefault(key);

    /// <summary>The speed of the network the cell belongs to (0 for a cell in none): what a machine there is driven at.</summary>
    public float SpeedAt((int X, int Y, int Z) cell) => _networkOf.TryGetValue(cell, out var network) ? network.Speed : 0f;

    /// <summary>
    /// One frame: rescans and rebuilds the networks every <see cref="PowerConfig.SweepSeconds"/>, sets each network's
    /// speed (from its sources when <paramref name="authoritative"/>, else from the server's) and turns its angle.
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
            network.Speed = authoritative ? SourceSpeed(network, chunks)
                : _mirroredSpeeds.GetValueOrDefault(network.Key);
            network.Angle = (network.Angle + network.Speed * PowerConfig.RevolutionsPerSecond * MathF.Tau * deltaTime)
                            % MathF.Tau;
        }
    }

    /// <summary>Every machine of the networks with its network's speed (<see cref="MachineManager"/>).</summary>
    public IEnumerable<((int X, int Y, int Z) Cell, PowerProfile Profile, float Speed)> Machines()
    {
        foreach (var network in _networks)
        foreach (var cell in network.Cells)
            if (cell.Profile.Kind == PowerKind.Machine)
                yield return (cell.Cell, cell.Profile, network.Speed);
    }

    /// <summary>Every power block that spins (all but the machines, which the chunk draws) with its network's angle, for
    /// the power pass.</summary>
    public IEnumerable<(Vector3 Cell, ushort Id, byte State, float Angle)> PowerView(ChunkManager chunks)
    {
        foreach (var network in _networks)
        foreach (var cell in network.Cells)
        {
            if (cell.Profile.Kind == PowerKind.Machine) continue;
            if (!chunks.TryGetCell(cell.Cell.X, cell.Cell.Y, cell.Cell.Z, out var id, out var state) || id != cell.Id) continue;
            yield return (new Vector3(cell.Cell.X, cell.Cell.Y, cell.Cell.Z), id, state, network.Angle);
        }
    }

    /// <summary>Writes each network's key and speed (the speed in 255ths of <see cref="PowerProfile.MaxOutput"/>).</summary>
    public void WriteNet(PacketWriter writer)
    {
        writer.Write(_networks.Count);
        foreach (var network in _networks)
        {
            writer.Write(network.Key.X);
            writer.Write(network.Key.Y);
            writer.Write(network.Key.Z);
            writer.Write((byte)Math.Clamp((int)MathF.Round(network.Speed / PowerProfile.MaxOutput * 255f), 0, 255));
        }
    }

    /// <summary>Takes the server's network speeds, by key (a client).</summary>
    public void ReadNet(PacketReader reader)
    {
        _mirroredSpeeds.Clear();
        var count = reader.ReadInt();
        for (var i = 0; i < count; i++)
        {
            var key = (reader.ReadInt(), reader.ReadInt(), reader.ReadInt());
            _mirroredSpeeds[key] = reader.ReadByte() / 255f * PowerProfile.MaxOutput;
        }
    }

    // Finds every power block of the loaded chunks and rebuilds the networks, keeping each surviving network's angle
    private void Sweep(ChunkManager chunks)
    {
        _cells.Clear();
        var ids = PowerIds;
        if (ids.Count > 0)
            foreach (var chunk in chunks.Chunks.Values)
            {
                if (!chunk.IsBlockDataReady || !HoldsPower(chunk, ids)) continue;
                int x0 = (int)chunk.Position.X * Chunk.Size, y0 = chunk.LowerBoundY, z0 = (int)chunk.Position.Z * Chunk.Size;
                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var id = chunk.Storage.Get(Chunk.Idx(x, y, z));
                    if (!ids.Contains(id)) continue;
                    var cell = (x0 + x, y0 + y, z0 + z);
                    if (!chunks.TryGetCell(cell.Item1, cell.Item2, cell.Item3, out _, out var state)) continue;
                    _cells[cell] = new PowerCell(cell, id, BlockType.ById[id]!.Power!, PowerNetworks.AxisOf(state));
                }
            }

        var angles = _networks.ToDictionary(n => n.Key, n => n.Angle);
        _networks = PowerNetworks.Build(_cells);
        _networkOf.Clear();
        foreach (var network in _networks)
        {
            network.Angle = angles.GetValueOrDefault(network.Key);
            foreach (var cell in network.Cells) _networkOf[cell.Cell] = network;
        }
        // A crank that is gone stops counting
        foreach (var cell in _crankLeft.Keys.Where(c => !_cells.ContainsKey(c)).ToList()) _crankLeft.Remove(cell);
    }

    private static bool HoldsPower(Chunk chunk, HashSet<ushort> ids)
    {
        foreach (var id in chunk.Storage.IdSpan)
            if (ids.Contains(id)) return true;
        return false;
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

    // A network turns at its strongest source: a crank at its output scaled by the spin it has left, a water wheel at its
    // output while water touches it
    private float SourceSpeed(PowerNetwork network, ChunkManager chunks)
    {
        var speed = 0f;
        foreach (var cell in network.Cells)
        {
            if (!cell.Profile.IsSource) continue;
            var output = cell.Profile.Kind == PowerKind.Crank
                ? cell.Profile.Output * MathUtils.Clamp01(_crankLeft.GetValueOrDefault(cell.Cell) / PowerConfig.CrankSpinSeconds)
                : WaterTouches(chunks, cell.Cell) ? cell.Profile.Output : 0f;
            speed = MathF.Max(speed, output);
        }
        return speed;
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
