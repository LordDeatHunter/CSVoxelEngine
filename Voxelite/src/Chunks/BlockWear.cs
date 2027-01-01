using System.Collections.Generic;

namespace VoxelEngine.Chunks;

/// <summary>
/// The damage of blocks somebody mined and left standing: per world cell, what it took so far, kept
/// <see cref="PlayerConfig.BlockWearSeconds"/> after the last hit and then forgotten, so a break can be picked up again,
/// by the same player or another. A natural tree's wood keeps its damage for good in <see cref="Meshing.WoodDamage"/>
/// instead (<see cref="Interaction.MinedDamage"/> picks the store). Owned by <see cref="ChunkManager"/>: written by the
/// local player's mining, on a server by its players', and on a client also by the server's
/// <see cref="Networking.NetMessage.BlockDamage"/> frames. Never saved. Main thread only.
/// </summary>
public sealed class BlockWear
{
    /// <summary>One worn block: its cell, the block that took the damage, how much, and the seconds since the last hit.</summary>
    public sealed class Worn
    {
        public required int X { get; init; }
        public required int Y { get; init; }
        public required int Z { get; init; }
        public ushort BlockId { get; internal set; }
        public float Damage { get; internal set; }
        internal float Idle { get; set; }
    }

    private readonly Dictionary<long, Worn> _cells = new();
    private readonly List<long> _healed = [];

    /// <summary>Every worn block, in no order.</summary>
    public Dictionary<long, Worn>.ValueCollection Blocks => _cells.Values;

    /// <summary>The damage the block <paramref name="blockId"/> at the cell still carries, 0 for none (or another block's).</summary>
    public float DamageOf(int x, int y, int z, ushort blockId) =>
        _cells.TryGetValue(CellKey.Pack(x, y, z), out var worn) && worn.BlockId == blockId ? worn.Damage : 0f;

    /// <summary>Records that the block has taken <paramref name="damage"/> in all (absolute, not a delta) and starts its
    /// time over; 0 forgets it.</summary>
    public void Set(int x, int y, int z, ushort blockId, float damage)
    {
        var key = CellKey.Pack(x, y, z);
        if (damage <= 0f)
        {
            _cells.Remove(key);
            return;
        }
        if (!_cells.TryGetValue(key, out var worn))
            _cells[key] = worn = new Worn { X = x, Y = y, Z = z };
        worn.BlockId = blockId;
        worn.Damage = damage;
        worn.Idle = 0f;
    }

    /// <summary>Forgets the cell's damage (the block is gone).</summary>
    public void Clear(int x, int y, int z)
    {
        if (_cells.Count > 0) _cells.Remove(CellKey.Pack(x, y, z));
    }

    /// <summary>Lets time pass: a block left alone for <paramref name="keepSeconds"/>, or no longer the block that was
    /// hit, is forgotten.</summary>
    public void Update(float deltaTime, float keepSeconds, ChunkManager chunks)
    {
        if (_cells.Count == 0) return;
        _healed.Clear();
        foreach (var (key, worn) in _cells)
        {
            worn.Idle += deltaTime;
            if (worn.Idle >= keepSeconds
                || chunks.TryGetCell(worn.X, worn.Y, worn.Z, out var id, out _) && id != worn.BlockId)
                _healed.Add(key);
        }
        foreach (var key in _healed)
            _cells.Remove(key);
    }
}
