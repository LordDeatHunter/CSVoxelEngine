using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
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
/// hand or item pipe) and is set to one aspect (<see cref="Pick"/>). Each infusion (<see cref="ArcanaWorks.TryInfuse"/>)
/// fills one orb: it takes only that aspect's gas from the gas pipes (<see cref="Wants"/>, <see cref="Pour"/>) by the orb
/// rule (<see cref="OrbFilling.Pour"/>: own tier, one aspect, never past capacity) until the orb is full or no more gas
/// comes; an orb stopped short stands on the table with its gas for the next infusion. A full orb waits for an item pipe
/// that draws from the table, or pops out when none does (<see cref="OrbOutput"/>). Taking the orb off hands it out as a
/// partial orb (<see cref="OrbItem.PartialItemName"/>) carrying its gas. Authoritative side ticks; a client only mirrors
/// the snapshot. Main thread only.
/// </summary>
public sealed class OrbTableManager
{
    private readonly Dictionary<(int X, int Y, int Z), OrbTableState> _tables = new();

    // The tables that filled an orb since the last frame, for its sound
    private readonly HashSet<(int X, int Y, int Z)> _finished = [];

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
        if (count <= 0 || !TakesEmpty(cell, blockId, id)) return 0;
        var state = Ensure(cell, blockId);
        var taken = Math.Min(count, ArcanaWorksConfig.TableEmptyCap - state.EmptyCount);
        state.EmptyId = id;
        state.EmptyCount += taken;
        return taken;
    }

    /// <summary>Sets a partly filled orb of <paramref name="tier"/> holding <paramref name="fill"/> on the table to go on
    /// filling, and the table to the orb's aspect: only while no orb stands on it and at a tier it fills. False, changing
    /// nothing, otherwise.</summary>
    public bool TryLoadPartial((int X, int Y, int Z) cell, ushort blockId, int tier, OrbFillComponent fill)
    {
        if (!TakesPartial(cell, blockId, tier)) return false;
        if (fill.Aspect != null) Pick(cell, blockId, fill.Aspect);
        var state = Ensure(cell, blockId);
        state.FillingTier = tier;
        state.Filling = fill;
        return true;
    }

    /// <summary>Whether <see cref="TryLoadPartial"/> would take an orb of <paramref name="tier"/>.</summary>
    public bool TakesPartial((int X, int Y, int Z) cell, ushort blockId, int tier) =>
        tier is 1 or 2 && tier <= OrbTableState.TierOf(blockId) && StateAt(cell) is null or { FillingTier: 0 };

    /// <summary>Whether <see cref="TryLoad"/> would take any empty orb <paramref name="id"/>.</summary>
    public bool TakesEmpty((int X, int Y, int Z) cell, ushort blockId, ushort id)
    {
        var tier = EmptyTierOf(id);
        if (tier == 0 || tier > OrbTableState.TierOf(blockId)) return false;
        return StateAt(cell) is not { EmptyCount: > 0 } state
               || (state.EmptyId == id && state.EmptyCount < ArcanaWorksConfig.TableEmptyCap);
    }

    /// <summary>Takes every filled orb into <paramref name="output"/> (an item pipe's draw); false when there were none.</summary>
    public bool TakeFilled((int X, int Y, int Z) cell, List<ushort> output)
    {
        if (StateAt(cell) is not { Filled.Count: > 0 } state) return false;
        output.AddRange(state.Filled);
        state.Filled.Clear();
        return true;
    }

    /// <summary>Takes up to <paramref name="count"/> filled orbs <paramref name="id"/> (0 for all of them), the newest first;
    /// returns how many.</summary>
    public int TakeFilled((int X, int Y, int Z) cell, ushort id, int count)
    {
        if (StateAt(cell) is not { } state) return 0;
        var taken = 0;
        for (var i = state.Filled.Count - 1; i >= 0 && (count <= 0 || taken < count); i--)
        {
            if (state.Filled[i] != id) continue;
            state.Filled.RemoveAt(i);
            taken++;
        }
        return taken;
    }

    /// <summary>Puts back up to <paramref name="count"/> filled orbs <paramref name="id"/> a pipe drew and nothing took;
    /// returns how many the output had room for.</summary>
    public int PutBackFilled((int X, int Y, int Z) cell, ushort id, int count)
    {
        if (StateAt(cell) is not { } state || FilledOrbOf(id) == null) return 0;
        var back = Math.Clamp(count, 0, ArcanaWorksConfig.TableFilledCap - state.Filled.Count);
        for (var i = 0; i < back; i++) state.Filled.Add(id);
        return back;
    }

    /// <summary>Takes the orb standing on the table as a partial orb carrying its gas, which ends its infusion; null when
    /// none stands there.</summary>
    public ItemStack? TakePartial((int X, int Y, int Z) cell)
    {
        if (StateAt(cell) is not { FillingTier: > 0 } state
            || !ContentRegistry.TryResolveItem(OrbItem.PartialItemName(state.FillingTier), out var id)) return null;
        var partial = new ItemStack(0, id);
        if (state.Filling.Amount > 0) partial.Set(state.Filling);
        state.FillingTier = 0;
        state.Filling = default;
        state.Infusing = false;
        return partial;
    }

    /// <summary>Takes up to <paramref name="count"/> waiting empty orbs (0 for all of them); returns how many, of
    /// <paramref name="id"/>.</summary>
    public int TakeEmpties((int X, int Y, int Z) cell, int count, out ushort id)
    {
        id = 0;
        if (StateAt(cell) is not { EmptyCount: > 0 } state) return 0;
        id = state.EmptyId;
        var taken = count <= 0 ? state.EmptyCount : Math.Min(count, state.EmptyCount);
        state.EmptyCount -= taken;
        if (state.EmptyCount == 0) state.EmptyId = 0;
        return taken;
    }

    /// <summary>Sets the table to <paramref name="aspect"/>, or to none. Another aspect than it had ends an infusion; the
    /// orb standing there keeps its gas.</summary>
    public void Pick((int X, int Y, int Z) cell, ushort blockId, ArcanaAspect? aspect)
    {
        var state = Ensure(cell, blockId);
        if (state.Aspect == aspect) return;
        state.Aspect = aspect;
        state.Infusing = false;
    }

    /// <summary>Starts infusing one orb, or stops. Whether it may start is <see cref="ArcanaWorks.TryInfuse"/>'s.</summary>
    internal void SetInfusing((int X, int Y, int Z) cell, bool on)
    {
        if (StateAt(cell) is not { } state || state.Infusing == on) return;
        state.Infusing = on;
        state.DrySeconds = 0f;
        state.BubbleSeconds = 0f;
    }

    /// <summary>The gas the table at <paramref name="cell"/> takes now and how many units at most: its aspect at the tier of
    /// the orb on it (or the one it would start), never more than <see cref="ArcanaWorksConfig.GasUnitsPerTransfer"/> or the
    /// orb's room; null unless it is infusing, and when it has no orb to fill, its output is full, its orb holds another
    /// aspect or no filled orb item of that gas exists.</summary>
    public (ArcanaOrb Gas, int Units)? Wants((int X, int Y, int Z) cell)
    {
        if (StateAt(cell) is not { Infusing: true, Aspect: { } aspect } state
            || state.Filled.Count >= ArcanaWorksConfig.TableFilledCap || state.NextTier is not (var tier and > 0)
            || (state.Filling.Aspect != null && state.Filling.Aspect != aspect))
            return null;
        var gas = new ArcanaOrb(aspect, tier);
        if (InventoryOrbLedger.IdOf(OrbItem.Filled(gas)) == null) return null;
        var units = Math.Min(ArcanaWorksConfig.GasUnitsPerTransfer, OrbItem.Capacity(tier) - state.Filling.Amount);
        return units > 0 ? (gas, units) : null;
    }

    /// <summary>Pours up to <paramref name="units"/> of <paramref name="gas"/> into the table's orb, starting one from its
    /// empty stack when none stands on it; returns how many units it took (0 for a gas it does not take). A full orb goes to
    /// the output and ends the infusion: one press fills one orb.</summary>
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
        if (pour.Taken > 0) state.DrySeconds = 0f;
        if (pour.Full)
        {
            state.Filled.Add(InventoryOrbLedger.IdOf(OrbItem.Filled(gas))!.Value);
            state.FillingTier = 0;
            state.Filling = default;
            state.Infusing = false;
            _finished.Add(cell);
        }
        return pour.Taken;
    }

    /// <summary>One authoritative frame, after the gas pipes: an infusion that got no gas for
    /// <see cref="ArcanaWorksConfig.InfuseGraceSeconds"/> or lost its orb stops, and filled orbs no item pipe draws pop out
    /// (<see cref="OrbOutput"/>). A table whose block is gone drops its orbs (the one being filled as a partial orb, its gas
    /// kept) and is forgotten; one in an unloaded chunk is left alone.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IArcanaWorksOutlet outlet)
    {
        List<(int X, int Y, int Z)>? gone = null;
        foreach (var (cell, state) in _tables)
        {
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) == null) continue;
            if (chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z) != state.BlockId)
            {
                (gone ??= []).Add(cell);
                Spill(cell, state, outlet);
                continue;
            }
            if (_finished.Contains(cell)) outlet.Sound(SfxLibrary.OrbFullGroup, TopOf(cell));
            if (state.Infusing) Tend(cell, state, deltaTime, outlet);
            if (state.Filled.Count > 0 && OrbOutput.IsSettled(chunks, cell)
                                       && !OrbOutput.HasPipe(chunks, outlet.ItemPipeSides, cell))
                PopOut(cell, state, chunks, outlet);
        }
        _finished.Clear();
        if (gone == null) return;
        foreach (var cell in gone) _tables.Remove(cell);
    }

    private static Vector3 TopOf((int X, int Y, int Z) cell) => new(cell.X + 0.5f, cell.Y + 1f, cell.Z + 0.5f);

    // An infusion running on: its gas bubbles while it comes, and it ends once none came for the grace or no orb is left
    private static void Tend((int X, int Y, int Z) cell, OrbTableState state, float deltaTime, IArcanaWorksOutlet outlet)
    {
        state.DrySeconds += deltaTime;
        if (state.NextTier == 0 || state.DrySeconds >= ArcanaWorksConfig.InfuseGraceSeconds)
        {
            state.Infusing = false;
            return;
        }
        state.BubbleSeconds -= deltaTime;
        if (state.BubbleSeconds > 0f || state.FillingTier == 0) return;
        state.BubbleSeconds = ArcanaWorksConfig.InfuseBubbleSeconds;
        outlet.Sound(SfxLibrary.OrbBubbleGroup, TopOf(cell));
    }

    private static void PopOut((int X, int Y, int Z) cell, OrbTableState state, ChunkManager chunks, IArcanaWorksOutlet outlet)
    {
        var (at, hop) = OrbOutput.ExitOf(chunks, cell);
        foreach (var (id, count) in DropManager.Piles(state.Filled)) outlet.Drop(id, at, count, hop);
        state.Filled.Clear();
        outlet.Sound(SfxLibrary.OrbPopGroup, at);
    }

    // Everything the gone table held falls where it stood
    private void Spill((int X, int Y, int Z) cell, OrbTableState state, IArcanaWorksOutlet outlet)
    {
        var at = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
        foreach (var (id, count) in DropManager.Piles(state.Filled)) outlet.Drop(id, at, count);
        state.Filled.Clear();
        if (TakePartial(cell) is { } partial) outlet.DropInstance(partial, at);
        var empties = TakeEmpties(cell, 0, out var emptyId);
        if (empties > 0) outlet.Drop(emptyId, at, empties);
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
                Infusing = state.Infusing,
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
            state.Infusing = data.Infusing;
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
            writer.Write(state.Infusing);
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
            state.Infusing = reader.ReadBool();
            var filled = reader.ReadByte();
            if (state.EmptyCount > ArcanaWorksConfig.TableEmptyCap || state.FillingTier > 2
                || filled > ArcanaWorksConfig.TableFilledCap || amount > Math.Max(OrbItem.Capacity(1), OrbItem.Capacity(2)))
                throw new InvalidDataException("orb table snapshot out of range");
            for (var f = 0; f < filled; f++) state.Filled.Add(reader.ReadId());
            _tables[cell] = state;
        }
    }
}
