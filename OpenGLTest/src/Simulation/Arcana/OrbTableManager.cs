using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// The orb tables, GL-free: an <see cref="ArcanaWorkKind.OrbTable"/> block holds a stack of one kind of empty orb (by
/// hand or item pipe), is set to one aspect (<see cref="CycleAspect"/>) and takes only that aspect's gas from the gas
/// pipes (<see cref="Wants"/>, <see cref="Pour"/>), filling one orb after another by the orb rule
/// (<see cref="OrbFilling.Pour"/>: own tier, one aspect, never past capacity). A full orb goes onto its tray of filled orbs
/// (taken by hand or item pipe); a full tray pauses the filling. Taking the orb being filled hands it out as a partial
/// orb (<see cref="OrbItem.PartialItemName"/>) carrying its gas. Authoritative side ticks; a client only mirrors the
/// snapshot. Main thread only.
/// </summary>
public sealed class OrbTableManager
{
    private readonly Dictionary<(int X, int Y, int Z), OrbTableState> _tables = new();

    /// <summary>Every tracked table by cell.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), OrbTableState> All => _tables;

    /// <summary>The table at <paramref name="cell"/>, or null when none is tracked.</summary>
    public OrbTableState? StateAt((int X, int Y, int Z) cell) => _tables.GetValueOrDefault(cell);

    /// <summary>Whether block <paramref name="id"/> is an orb table.</summary>
    public static bool IsTable(ushort id) => BlockType.ById[id]?.ArcanaWork is { Kind: ArcanaWorkKind.OrbTable };

    /// <summary>The tier of empty orb item <paramref name="id"/>, or 0 when it is no empty orb.</summary>
    public static int EmptyTierOf(ushort id)
    {
        for (var tier = 1; tier <= 2; tier++)
            if (InventoryOrbLedger.IdOf(OrbItem.Empty(tier)) == id) return tier;
        return 0;
    }

    /// <summary>The filled orb item <paramref name="id"/> holds, or null when it is no filled orb.</summary>
    public static ArcanaOrb? FilledOrbOf(ushort id)
    {
        if (Items.ItemRegistry.TryGet(id)?.SourceName is not { Length: > 0 } name) return null;
        var tier = name.StartsWith("greater_orb_", StringComparison.Ordinal) ? 2 : name.StartsWith("orb_", StringComparison.Ordinal) ? 1 : 0;
        if (tier == 0) return null;
        var aspect = ArcanaRegistry.TryGet(name[(tier == 2 ? "greater_orb_".Length : "orb_".Length)..]);
        return aspect == null ? null : new ArcanaOrb(aspect, tier);
    }

    /// <summary>The state of the table at <paramref name="cell"/>, tracking it first.</summary>
    public OrbTableState Ensure((int X, int Y, int Z) cell, ushort blockId)
    {
        if (!_tables.TryGetValue(cell, out var state) || state.BlockId != blockId)
            _tables[cell] = state = new OrbTableState(blockId);
        return state;
    }

    /// <summary>Puts up to <paramref name="count"/> empty orbs <paramref name="id"/> on the table (only an empty orb of a
    /// tier it fills, only the kind it already holds, up to <see cref="ArcanaWorksConfig.TableEmptyCap"/>); returns how
    /// many it took.</summary>
    public int TryLoad((int X, int Y, int Z) cell, ushort blockId, ushort id, int count)
    {
        var tier = EmptyTierOf(id);
        if (count <= 0 || tier == 0) return 0;
        var state = Ensure(cell, blockId);
        if (tier > state.Tier || (state.EmptyCount > 0 && state.EmptyId != id)) return 0;
        var taken = Math.Min(count, ArcanaWorksConfig.TableEmptyCap - state.EmptyCount);
        if (taken <= 0) return 0;
        state.EmptyId = id;
        state.EmptyCount += taken;
        return taken;
    }

    /// <summary>Sets a partly filled orb of <paramref name="tier"/> holding <paramref name="fill"/> on the table to go on
    /// filling: only while it fills no orb, at a tier it fills, and with gas of its aspect (an unset table takes the orb's
    /// aspect). False, changing nothing, otherwise.</summary>
    public bool TryLoadPartial((int X, int Y, int Z) cell, ushort blockId, int tier, OrbFillComponent fill)
    {
        var state = Ensure(cell, blockId);
        if (state.FillingTier != 0 || tier is < 1 or > 2 || tier > state.Tier
            || (fill.Aspect != null && state.Aspect != null && fill.Aspect != state.Aspect))
            return false;
        state.Aspect ??= fill.Aspect;
        state.FillingTier = tier;
        state.Filling = fill;
        return true;
    }

    /// <summary>Takes every filled orb off the tray into <paramref name="output"/>; false when there were none.</summary>
    public bool TakeFilled((int X, int Y, int Z) cell, List<ushort> output)
    {
        if (StateAt(cell) is not { Filled.Count: > 0 } state) return false;
        output.AddRange(state.Filled);
        state.Filled.Clear();
        return true;
    }

    /// <summary>
    /// Takes the orb being filled off the table: as a partial orb carrying its gas, or, holding none yet, back onto the
    /// empty stack. Without one, takes the empty orbs. False when it holds neither.
    /// </summary>
    public bool TakeFilling((int X, int Y, int Z) cell, out ItemStack? partial, out ushort emptyId, out int emptyCount)
    {
        partial = null;
        emptyId = 0;
        emptyCount = 0;
        if (StateAt(cell) is not { } state) return false;
        if (state.FillingTier > 0 && state.Filling.Amount > 0
            && ContentRegistry.TryResolveItem(OrbItem.PartialItemName(state.FillingTier), out var partialId))
        {
            partial = new ItemStack(0, partialId);
            partial.Set(state.Filling);
            state.FillingTier = 0;
            state.Filling = default;
            return true;
        }
        if (state.FillingTier > 0 && InventoryOrbLedger.IdOf(OrbItem.Empty(state.FillingTier)) is { } back)
        {
            // An orb started but holding nothing goes back as the empty orb it was
            if (state.EmptyCount == 0 || state.EmptyId == back)
            {
                state.EmptyId = back;
                state.EmptyCount++;
            }
            state.FillingTier = 0;
            state.Filling = default;
        }
        if (state.EmptyCount == 0) return false;
        (emptyId, emptyCount) = (state.EmptyId, state.EmptyCount);
        state.EmptyId = 0;
        state.EmptyCount = 0;
        return true;
    }

    /// <summary>Sets the table to the aspect after its current one in <paramref name="offered"/> (in that order, wrapping;
    /// the first when its aspect is none of them); returns the aspect it is set to, or null when nothing is offered.</summary>
    public ArcanaAspect? CycleAspect((int X, int Y, int Z) cell, ushort blockId, IReadOnlyList<ArcanaAspect> offered)
    {
        if (offered.Count == 0) return null;
        var state = Ensure(cell, blockId);
        var at = state.Aspect == null ? -1 : IndexOf(offered, state.Aspect);
        state.Aspect = offered[(at + 1) % offered.Count];
        return state.Aspect;
    }

    private static int IndexOf(IReadOnlyList<ArcanaAspect> list, ArcanaAspect aspect)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i] == aspect) return i;
        return -1;
    }

    /// <summary>The gas the table at <paramref name="cell"/> takes now and how many units at most: its aspect at the tier of
    /// the orb it fills (or would start), never more than <see cref="ArcanaWorksConfig.GasUnitsPerTransfer"/> or the orb's
    /// room; null when it is unset, has no orb to fill, its tray is full, its orb holds another aspect or no filled orb
    /// item of that gas exists.</summary>
    public (ArcanaOrb Gas, int Units)? Wants((int X, int Y, int Z) cell)
    {
        if (StateAt(cell) is not { Aspect: { } aspect } state) return null;
        var tier = state.FillingTier;
        if (tier == 0)
        {
            if (state.EmptyCount == 0 || state.Filled.Count >= ArcanaWorksConfig.TableFilledCap) return null;
            tier = EmptyTierOf(state.EmptyId);
            if (tier == 0) return null;
        }
        else if (state.Filling.Aspect != null && state.Filling.Aspect != aspect)
            return null;
        var gas = new ArcanaOrb(aspect, tier);
        if (InventoryOrbLedger.IdOf(OrbItem.Filled(gas)) == null) return null;
        var units = Math.Min(ArcanaWorksConfig.GasUnitsPerTransfer, OrbItem.Capacity(tier) - state.Filling.Amount);
        return units > 0 ? (gas, units) : null;
    }

    /// <summary>Pours up to <paramref name="units"/> of <paramref name="gas"/> into the table's orb, starting one from its
    /// empty stack when it fills none; returns how many units it took (0 for a gas it does not take). A full orb goes onto
    /// the tray.</summary>
    public int Pour((int X, int Y, int Z) cell, ArcanaOrb gas, int units)
    {
        if (Wants(cell) is not { } wanted || wanted.Gas != gas) return 0;
        var state = _tables[cell];
        if (state.FillingTier == 0)
        {
            state.FillingTier = gas.Tier;
            state.Filling = default;
            if (--state.EmptyCount == 0) state.EmptyId = 0;
        }
        var pour = OrbFilling.Pour(state.Filling, state.FillingTier, gas, Math.Min(units, wanted.Units));
        state.Filling = pour.Fill;
        if (pour.Full)
        {
            state.Filled.Add(InventoryOrbLedger.IdOf(OrbItem.Filled(gas))!.Value);
            state.FillingTier = 0;
            state.Filling = default;
        }
        return pour.Taken;
    }

    /// <summary>One authoritative frame: a table whose block is gone drops its orbs (the one being filled as a partial
    /// orb, its gas kept) and is forgotten; one in an unloaded chunk is left alone.</summary>
    public void Update(ChunkManager chunks, Action<ushort, Vector3, int> drop, Action<ItemStack, Vector3> dropInstance)
    {
        List<(int X, int Y, int Z)>? gone = null;
        foreach (var (cell, state) in _tables)
        {
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) == null || chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z) == state.BlockId)
                continue;
            (gone ??= []).Add(cell);
            var at = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
            foreach (var (id, count) in DropManager.Piles(state.Filled)) drop(id, at, count);
            state.Filled.Clear();
            while (TakeFilling(cell, out var partial, out var emptyId, out var emptyCount))
            {
                if (partial != null) dropInstance(partial, at);
                drop(emptyId, at, emptyCount);
            }
        }
        if (gone == null) return;
        foreach (var cell in gone) _tables.Remove(cell);
    }

    /// <summary>The tables holding something or set to an aspect, for <c>stations.json</c>.</summary>
    internal List<ArcanaWorksSaveData.OrbTableData> Capture()
    {
        var list = new List<ArcanaWorksSaveData.OrbTableData>();
        foreach (var ((x, y, z), state) in _tables)
        {
            if (list.Count >= StationNetCodec.MaxEntries) break;
            if (state.IsEmpty || SaveNames.NameOf(state.BlockId) is not { } block) continue;
            list.Add(new ArcanaWorksSaveData.OrbTableData
            {
                Cell = [x, y, z],
                Block = block,
                Aspect = state.Aspect?.Id,
                Empty = state.EmptyCount > 0 ? SaveNames.NameOf(state.EmptyId) : null,
                EmptyCount = state.EmptyCount,
                FillingTier = state.FillingTier,
                FillingAspect = state.Filling.Aspect?.Id,
                FillingAmount = state.Filling.Amount,
                Filled = state.Filled.Count > 0 ? state.Filled.Select(SaveNames.NameOf).OfType<string>().ToList() : null,
            });
        }
        return list;
    }

    /// <summary>Adds the saved tables, dropping an entry whose block is no orb table or whose cell is bad, and any orb or
    /// aspect that no longer resolves; returns how many entries or parts were dropped.</summary>
    internal int Restore(IReadOnlyList<ArcanaWorksSaveData.OrbTableData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (!StationSaveCodec.TryCell(data.Cell, out var cell) || !SaveNames.TryResolve(data.Block, out var block)
                || !IsTable(block))
            {
                skipped++;
                continue;
            }
            var state = Ensure(cell, block);
            state.Aspect = data.Aspect == null ? null : ArcanaRegistry.TryGet(data.Aspect);
            if (data.Aspect != null && state.Aspect == null) skipped++;
            if (data.EmptyCount > 0)
            {
                if (SaveNames.TryResolve(data.Empty, out var empty) && EmptyTierOf(empty) is var tier and > 0 && tier <= state.Tier)
                {
                    state.EmptyId = empty;
                    state.EmptyCount = Math.Min(data.EmptyCount, ArcanaWorksConfig.TableEmptyCap);
                }
                else skipped++;
            }
            if (data.FillingTier is 1 or 2 && data.FillingTier <= state.Tier)
            {
                var aspect = data.FillingAspect == null ? null : ArcanaRegistry.TryGet(data.FillingAspect);
                state.FillingTier = data.FillingTier;
                state.Filling = aspect == null ? default
                    : new OrbFillComponent(aspect, Math.Clamp(data.FillingAmount, 0, OrbItem.Capacity(data.FillingTier) - 1));
            }
            foreach (var name in data.Filled ?? [])
            {
                if (state.Filled.Count < ArcanaWorksConfig.TableFilledCap && SaveNames.TryResolve(name, out var orb)
                    && FilledOrbOf(orb) != null)
                    state.Filled.Add(orb);
                else skipped++;
            }
        }
        return skipped;
    }

    /// <summary>Writes every tracked table, for the station broadcast.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var left = Math.Min(_tables.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var ((x, y, z), state) in _tables)
        {
            if (left-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.BlockId);
            GasCodec.WriteAspect(writer, state.Aspect);
            writer.WriteId(state.EmptyId);
            writer.Write((byte)state.EmptyCount);
            writer.Write((byte)state.FillingTier);
            GasCodec.WriteAspect(writer, state.Filling.Aspect);
            writer.Write((ushort)state.Filling.Amount);
            writer.Write((byte)state.Filled.Count);
            foreach (var id in state.Filled) writer.WriteId(id);
        }
    }

    /// <summary>Replaces the tracked tables with a snapshot written by <see cref="WriteNet"/> (a client's mirror).</summary>
    internal void ReadNet(PacketReader reader)
    {
        _tables.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var block = BlockTables.RequireAssigned(reader.ReadId());
            if (!IsTable(block)) throw new InvalidDataException("orb table snapshot of a block that is no orb table");
            var state = new OrbTableState(block)
            {
                Aspect = GasCodec.ReadAspect(reader),
                EmptyId = reader.ReadId(),
                EmptyCount = reader.ReadByte(),
                FillingTier = reader.ReadByte(),
            };
            var fillAspect = GasCodec.ReadAspect(reader);
            var amount = reader.ReadUInt16();
            state.Filling = new OrbFillComponent(fillAspect, amount);
            var filled = reader.ReadByte();
            if (state.EmptyCount > ArcanaWorksConfig.TableEmptyCap || state.FillingTier > 2
                || filled > ArcanaWorksConfig.TableFilledCap || amount > Math.Max(OrbItem.Capacity(1), OrbItem.Capacity(2)))
                throw new InvalidDataException("orb table snapshot out of range");
            for (var f = 0; f < filled; f++) state.Filled.Add(reader.ReadId());
            _tables[cell] = state;
        }
    }
}
