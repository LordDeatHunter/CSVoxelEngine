using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// The alembics, GL-free: a cauldron lower half (an <see cref="ArcanaWorkKind.Alembic"/> block) with its glass upper half
/// above it. It holds a stack of one kind of thing that carries aspects (<see cref="ArcanaSources.For"/>), put in by hand
/// or by an item pipe, and while steam reaches its cauldron (a lit, watered boiler against it or at the
/// end of a gas pipe, <see cref="SteamSupply.AtAlembic"/>, handed in as <c>steam</c>) each unit smelts for
/// <see cref="ArcanaWorksConfig.SmeltSeconds"/> and releases its
/// aspects' gas into the glass in the quantities the sources give, every aspect at no more than the alembic's tier. When
/// the glass has no room for a unit's whole gas the smelting waits there (<see cref="AlembicState.Full"/>): nothing is
/// lost. A stir (<see cref="Stir"/>) reacts the layers. Authoritative side ticks; a client only mirrors the snapshot.
/// Main thread only.
/// </summary>
public sealed class AlembicManager
{
    // The flags byte of the station snapshot: how near steam it is, then whether its glass is full
    private const int SteamBits = 3;
    private const int FullFlag = 4;

    private readonly Dictionary<(int X, int Y, int Z), AlembicState> _alembics = new();

    /// <summary>Every tracked alembic by its lower cell.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), AlembicState> All => _alembics;

    /// <summary>The state of the alembic whose lower cell is <paramref name="cell"/>, or null when none is tracked.</summary>
    public AlembicState? StateAt((int X, int Y, int Z) cell) => _alembics.GetValueOrDefault(cell);

    /// <summary>The lower cell of the alembic <paramref name="cell"/> belongs to (it or the glass above it), or null.</summary>
    public static (int X, int Y, int Z)? LowerCellOf(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        var id = chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z);
        if (ArcanaWorkProfile.Of(id) is not { Kind: ArcanaWorkKind.Alembic }) return null;
        return BlockType.ById[id]!.ArcanaWork != null ? cell : (cell.X, cell.Y - 1, cell.Z);
    }

    /// <summary>Whether <paramref name="id"/> smelts in an alembic: a stackable thing that carries aspects.</summary>
    public static bool Smelts(ushort id) => id != 0 && !Inventory.IsInstanceKind(id) && ArcanaSources.For(id).Count > 0;

    /// <summary>The gas one unit of <paramref name="id"/> releases in an alembic of <paramref name="tier"/>: each aspect it
    /// carries at no more than that tier (a greater one comes out as normal gas below tier 2), the same gas summed.</summary>
    public static List<GasLayer> ReleaseOf(ushort id, int tier)
    {
        var release = new List<GasLayer>();
        foreach (var amount in ArcanaSources.For(id))
        {
            var gas = new ArcanaOrb(amount.Aspect, Math.Min(amount.Tier, tier));
            var at = release.FindIndex(l => l.Gas == gas);
            if (at >= 0) release[at] = release[at] with { Amount = release[at].Amount + amount.Amount };
            else release.Add(new GasLayer(gas, amount.Amount));
        }
        return release;
    }

    /// <summary>The state of the alembic at lower cell <paramref name="cell"/>, tracking it first (holding
    /// <paramref name="blockId"/>).</summary>
    public AlembicState Ensure((int X, int Y, int Z) cell, ushort blockId)
    {
        if (!_alembics.TryGetValue(cell, out var state) || state.BlockId != blockId)
            _alembics[cell] = state = new AlembicState(blockId);
        return state;
    }

    /// <summary>Puts up to <paramref name="count"/> of <paramref name="id"/> into the alembic at <paramref name="cell"/>
    /// (only what smelts, only the kind it already holds, up to <see cref="ArcanaWorksConfig.InputCap"/>); returns how many
    /// it took.</summary>
    public int TryInsert((int X, int Y, int Z) cell, ushort blockId, ushort id, int count)
    {
        if (count <= 0 || !Smelts(id)) return 0;
        var state = Ensure(cell, blockId);
        if (state.InputCount > 0 && state.InputId != id) return 0;
        var taken = Math.Min(count, ArcanaWorksConfig.InputCap - state.InputCount);
        if (taken <= 0) return 0;
        state.InputId = id;
        state.InputCount += taken;
        return taken;
    }

    /// <summary>Takes everything waiting to smelt back out; false when it holds nothing. The unit's progress is lost.</summary>
    public bool TryTake((int X, int Y, int Z) cell, out ushort id, out int count)
    {
        id = 0;
        count = 0;
        if (StateAt(cell) is not { InputCount: > 0 } state) return false;
        (id, count) = (state.InputId, state.InputCount);
        state.InputId = 0;
        state.InputCount = 0;
        state.Progress = 0f;
        return true;
    }

    /// <summary>Stirs the glass of the alembic at <paramref name="cell"/> (<see cref="GasColumn.Stir"/>); the swirl shows
    /// whether or not anything reacted.</summary>
    public StirOutcome Stir((int X, int Y, int Z) cell, ushort blockId, ArcanaCatalog catalog)
    {
        var state = Ensure(cell, blockId);
        state.Stirs++;
        return state.Gas.Stir(catalog);
    }

    /// <summary>
    /// One authoritative frame: an alembic whose lower block is gone drops what waited to smelt (through
    /// <paramref name="drop"/>, an id, where and how many; its gas escapes) and is forgotten, one in an unloaded chunk is left alone, and every other
    /// smelts while <paramref name="steam"/> says steam reaches it and its glass has room for the unit's gas.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, Func<(int X, int Y, int Z), SteamReach> steam,
        Action<ushort, Vector3, int> drop)
    {
        List<(int X, int Y, int Z)>? gone = null;
        foreach (var (cell, state) in _alembics)
        {
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) == null) continue;
            if (chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z) != state.BlockId)
            {
                (gone ??= []).Add(cell);
                drop(state.InputId, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f), state.InputCount);
                continue;
            }
            Smelt(state, deltaTime, steam(cell));
        }
        if (gone == null) return;
        foreach (var cell in gone) _alembics.Remove(cell);
    }

    private static void Smelt(AlembicState state, float deltaTime, SteamReach steam)
    {
        state.Steam = steam;
        state.Full = false;
        if (state.InputCount <= 0 || !state.Steamed) return;
        var release = ReleaseOf(state.InputId, state.Tier);
        if (release.Sum(l => l.Amount) > state.Gas.Room)
        {
            state.Full = true;
            return;
        }
        state.Progress += deltaTime;
        if (state.Progress < ArcanaWorksConfig.SmeltSeconds) return;
        state.Progress = 0f;
        foreach (var layer in release) state.Gas.Add(layer.Gas, layer.Amount);
        if (--state.InputCount == 0) state.InputId = 0;
    }

    /// <summary>The alembics holding something, for <c>stations.json</c>.</summary>
    internal List<ArcanaWorksSaveData.AlembicData> Capture()
    {
        var list = new List<ArcanaWorksSaveData.AlembicData>();
        foreach (var ((x, y, z), state) in _alembics)
        {
            if (list.Count >= StationNetCodec.MaxEntries) break;
            if (state.IsEmpty || SaveNames.NameOf(state.BlockId) is not { } block) continue;
            list.Add(new ArcanaWorksSaveData.AlembicData
            {
                Cell = [x, y, z],
                Block = block,
                Input = state.InputCount > 0 ? SaveNames.NameOf(state.InputId) : null,
                InputCount = state.InputCount,
                Progress = state.Progress,
                Gas = GasCodec.Export(state.Gas),
            });
        }
        return list;
    }

    /// <summary>Adds the saved alembics; an entry whose block is no alembic or whose cell is bad is dropped, as is an input
    /// that no longer smelts or a gas that no longer resolves. Returns how many entries or parts were dropped.</summary>
    internal int Restore(IReadOnlyList<ArcanaWorksSaveData.AlembicData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (!StationSaveCodec.TryCell(data.Cell, out var cell) || !SaveNames.TryResolve(data.Block, out var block)
                || BlockType.ById[block]?.ArcanaWork is not { Kind: ArcanaWorkKind.Alembic })
            {
                skipped++;
                continue;
            }
            var state = Ensure(cell, block);
            if (data.InputCount > 0 && SaveNames.TryResolve(data.Input, out var input) && Smelts(input))
            {
                state.InputId = input;
                state.InputCount = Math.Min(data.InputCount, ArcanaWorksConfig.InputCap);
                state.Progress = float.IsFinite(data.Progress)
                    ? Math.Clamp(data.Progress, 0f, ArcanaWorksConfig.SmeltSeconds)
                    : 0f;
            }
            else if (data.InputCount > 0)
                skipped++;
            skipped += GasCodec.Import(data.Gas, state.Gas);
        }
        return skipped;
    }

    /// <summary>Writes every tracked alembic, for the station broadcast.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var left = Math.Min(_alembics.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var ((x, y, z), state) in _alembics)
        {
            if (left-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.BlockId);
            writer.WriteId(state.InputId);
            writer.Write((byte)state.InputCount);
            writer.Write(state.Progress);
            writer.Write((byte)((int)state.Steam | (state.Full ? FullFlag : 0)));
            writer.Write(state.Stirs);
            GasCodec.WriteColumn(writer, state.Gas);
        }
    }

    /// <summary>Replaces the tracked alembics with a snapshot written by <see cref="WriteNet"/> (a client's mirror).</summary>
    internal void ReadNet(PacketReader reader)
    {
        _alembics.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var block = BlockTables.RequireAssigned(reader.ReadId());
            if (BlockType.ById[block]?.ArcanaWork is not { Kind: ArcanaWorkKind.Alembic })
                throw new InvalidDataException("alembic snapshot of a block that is no alembic");
            var state = new AlembicState(block)
            {
                InputId = reader.ReadId(),
                InputCount = reader.ReadByte(),
                Progress = StationNetCodec.ReadFinite(reader),
            };
            var flags = reader.ReadByte();
            state.Steam = (SteamReach)(flags & SteamBits);
            state.Full = (flags & FullFlag) != 0;
            state.Stirs = reader.ReadInt();
            if (state.InputCount > ArcanaWorksConfig.InputCap || state.Progress < 0f)
                throw new InvalidDataException("alembic snapshot out of range");
            GasCodec.ReadColumn(reader, state.Gas);
            _alembics[cell] = state;
        }
    }
}
