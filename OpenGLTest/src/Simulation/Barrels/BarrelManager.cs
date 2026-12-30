using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Barrels;

/// <summary>
/// Block-entity registry for barrels (every block with a <see cref="BlockType.Barrel"/> profile), keyed by cell: what is in
/// each (<see cref="BarrelContents"/>) and the recipe running in it (<see cref="BarrelRules.Step"/>). A barrel is never
/// spilled: whatever takes its block away leaves one item, its filled form (<see cref="BarrelProfile.FilledId"/>) carrying
/// the contents, and setting that down puts them back (<see cref="Place"/>). Main thread only; the authoritative world ticks
/// it, saves it with the world and mirrors it to clients like the other stations.
/// </summary>
public sealed class BarrelManager
{
    /// <summary>One placed barrel.</summary>
    public sealed class BarrelState
    {
        /// <summary>Block id of the barrel this entry was registered with.</summary>
        public ushort BlockId;

        /// <summary>What is in it.</summary>
        public BarrelContents Contents;

        /// <summary>The barrel's profile, or null when its block is no barrel.</summary>
        public BarrelProfile? Profile => BlockType.ById[BlockId]?.Barrel;
    }

    private readonly Dictionary<(int X, int Y, int Z), BarrelState> _barrels = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();

    /// <summary>Whether any barrel is tracked.</summary>
    public bool HasAny => _barrels.Count > 0;

    /// <summary>Registers a barrel (or refreshes the block id of one already known).</summary>
    public BarrelState Ensure(Vector3 cell, ushort blockId)
    {
        var key = cell.BlockCell();
        if (!_barrels.TryGetValue(key, out var state)) _barrels[key] = state = new BarrelState();
        state.BlockId = blockId;
        return state;
    }

    /// <summary>Live state of the barrel at this cell, or null when none is tracked.</summary>
    public BarrelState? StateAt(int x, int y, int z) => _barrels.GetValueOrDefault((x, y, z));

    /// <summary>Every tracked barrel, for the render pass.</summary>
    public IEnumerable<(Vector3 Cell, BarrelState State)> View()
    {
        foreach (var (key, state) in _barrels)
            yield return (new Vector3(key.X, key.Y, key.Z), state);
    }

    /// <summary>A barrel was set down from <paramref name="carried"/>, whose contents it takes over.</summary>
    public void Place(Vector3 cell, ushort blockId, ItemStack? carried) =>
        Ensure(cell, blockId).Contents = carried?.Get<BarrelContents>() ?? default;

    /// <summary>Puts one of <paramref name="id"/> in when the barrel takes it (<see cref="BarrelRules.WhyNotInsert"/>).</summary>
    public bool TryInsert(Vector3 cell, ushort id)
    {
        if (!_barrels.TryGetValue(cell.BlockCell(), out var state) || state.Profile is not { } profile
            || BarrelRules.WhyNotInsert(state.Contents, profile, id) != null)
            return false;
        state.Contents = BarrelRules.Insert(state.Contents, id);
        return true;
    }

    /// <summary>Takes what a finished run left (its result) out into <paramref name="output"/>, one id a unit; false when
    /// none waits.</summary>
    public bool TryTakeFinished(Vector3 cell, List<ushort> output)
    {
        if (!_barrels.TryGetValue(cell.BlockCell(), out var state)
            || BarrelRules.Finished(state.Contents) is not { Count: > 0 } done)
            return false;
        state.Contents = state.Contents.WithItem(done.Id, -done.Count);
        output.AddRange(Enumerable.Repeat(done.Id, done.Count));
        return true;
    }

    /// <summary>Takes every item out into <paramref name="output"/>, one id a unit, unless a run has begun: that one is
    /// waited for. The liquid stays.</summary>
    public void TakeItems(Vector3 cell, List<ushort> output)
    {
        if (!_barrels.TryGetValue(cell.BlockCell(), out var state) || state.Contents.Progress > 0f) return;
        foreach (var stack in state.Contents.Items)
            output.AddRange(Enumerable.Repeat(stack.Id, stack.Count));
        state.Contents = state.Contents.WithoutItems();
    }

    /// <summary>The loot of a barrel that is gone: its filled form with everything in it. False for any other block and for
    /// an empty barrel, which drops as its loot table says.</summary>
    internal bool DropRemoved(ushort blockId, Vector3 cell, DropManager drops) =>
        BlockType.ById[blockId]?.Barrel != null && NotifyBlockRemoved(cell, drops);

    /// <summary>The barrel at <paramref name="cell"/> is gone: forgets it and drops its filled form when anything was in it
    /// (nothing without <paramref name="drops"/>, on a client). Returns whether something dropped.</summary>
    internal bool NotifyBlockRemoved(Vector3 cell, DropManager? drops)
    {
        if (!_barrels.Remove(cell.BlockCell(), out var state) || state.Contents.IsEmpty || drops == null
            || state.Profile is not { } profile)
            return false;
        drops.SpawnInstance(Carried(profile, state.Contents), cell + new Vector3(0.5f));
        return true;
    }

    /// <summary>What the barrel at <paramref name="cell"/> goes off as when it is lit (<see cref="BarrelRules.ChargeOf"/>);
    /// null when it holds no powder or none stands there.</summary>
    internal ExplosiveProfile? ChargeAt(Vector3 cell) =>
        _barrels.TryGetValue(cell.BlockCell(), out var state) && state.Profile is { } profile
            ? BarrelRules.ChargeOf(state.Contents, profile)
            : null;

    /// <summary>What a carried barrel goes off as in a blast; null for anything else.</summary>
    internal static ExplosiveProfile? ChargeOf(ItemStack? carried) =>
        carried != null && BlockType.ById[carried.DefinitionId] is { FilledFormOf: not 0 and var barrel }
                        && BlockType.ById[barrel]?.Barrel is { } profile
            ? BarrelRules.ChargeOf(carried.Get<BarrelContents>(), profile)
            : null;

    /// <summary>The barrel at <paramref name="cell"/> was lit: it is a <see cref="Entities.PrimedBlock"/> now, so it is
    /// forgotten here with what it held, and nothing drops.</summary>
    internal void Burn(Vector3 cell) => _barrels.Remove(cell.BlockCell());

    /// <summary>The item of a barrel holding <paramref name="contents"/>.</summary>
    internal static ItemStack Carried(BarrelProfile profile, in BarrelContents contents)
    {
        var stack = new ItemStack(0, profile.FilledId);
        stack.Set(contents);
        return stack;
    }

    /// <summary>Runs every barrel for one frame and sweeps those whose block went some way nobody told of
    /// (<see cref="NotifyBlockRemoved"/>). A barrel in an unloaded chunk is left alone.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops)
    {
        if (deltaTime <= 0f || _barrels.Count == 0) return;
        _stale.Clear();
        foreach (var (key, state) in _barrels)
        {
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _) || id != state.BlockId || state.Profile == null)
                _stale.Add(key);
            else state.Contents = BarrelRules.Step(state.Contents, deltaTime);
        }
        foreach (var key in _stale)
            NotifyBlockRemoved(new Vector3(key.X, key.Y, key.Z), drops);
    }

    /// <summary>Every barrel with something in it, by content name, for <c>stations.json</c>.</summary>
    internal List<StationSaveData.BarrelData> Capture()
    {
        var result = new List<StationSaveData.BarrelData>();
        foreach (var ((x, y, z), state) in _barrels)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            if (state.Contents.IsEmpty || SaveNames.NameOf(state.BlockId) is not { } block) continue;
            result.Add(new StationSaveData.BarrelData
            {
                Cell = [x, y, z],
                Block = block,
                Contents = BarrelSaveCodec.Export(state.Contents),
            });
        }
        return result;
    }

    /// <summary>Adds the barrels saved by <see cref="Capture"/> and the tanning vats of a save from before there were
    /// barrels. An entry whose block no longer resolves to a barrel is dropped; returns how many were.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.BarrelData>? saved, IReadOnlyList<StationSaveData.VatData>? vats)
    {
        var skipped = 0;
        var lost = new List<string>();
        foreach (var data in (saved ?? []).Take(StationNetCodec.MaxEntries))
            if (!TryRestore(data.Cell, data.Block, profile => BarrelSaveCodec.Import(data.Contents, profile, lost))) skipped++;
        foreach (var data in (vats ?? []).Take(StationNetCodec.MaxEntries))
            if (!TryRestore(data.Cell, data.Block, profile => BarrelSaveCodec.FromVat(data, profile))) skipped++;
        if (lost.Count > 0) Log.Warn($"Station save: dropped from barrels: {string.Join(", ", lost)}");
        return skipped;
    }

    private bool TryRestore(int[]? cell, string? name, Func<BarrelProfile, BarrelContents> contents)
    {
        if (!StationSaveCodec.TryCell(cell, out var key) || !SaveNames.TryResolve(name, out var block)
            || BlockType.ById[block]?.Barrel is not { } profile)
            return false;
        _barrels[key] = new BarrelState { BlockId = block, Contents = contents(profile) };
        return true;
    }

    /// <summary>Writes every tracked barrel, for the station broadcast.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var left = Math.Min(_barrels.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var ((x, y, z), state) in _barrels)
        {
            if (left-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.BlockId);
            writer.Write((byte)state.Contents.Liquids.Count);
            foreach (var (liquid, ml) in state.Contents.Liquids)
            {
                writer.Write(liquid.FluidId != 0);
                if (liquid.FluidId != 0) writer.WriteId(liquid.FluidId);
                else writer.WriteMaterial(liquid.MaterialId);
                writer.Write((ushort)ml);
            }
            writer.Write((byte)state.Contents.Items.Count);
            foreach (var (id, count) in state.Contents.Items)
            {
                writer.WriteId(id);
                writer.Write((byte)count);
            }
            writer.Write(state.Contents.Progress);
        }
    }

    /// <summary>Replaces the tracked barrels with a snapshot written by <see cref="WriteNet"/> (a client's mirror).</summary>
    internal void ReadNet(PacketReader reader)
    {
        _barrels.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var state = new BarrelState { BlockId = BlockTables.RequireAssigned(reader.ReadId()) };
            var liquids = new BarrelFill[ReadKinds(reader)];
            for (var l = 0; l < liquids.Length; l++)
                liquids[l] = new BarrelFill(reader.ReadBool()
                    ? BarrelLiquid.Fluid(BlockTables.RequireAssigned(reader.ReadId()))
                    : BarrelLiquid.Material(reader.ReadMaterial()), reader.ReadUInt16());
            var items = new BarrelStack[ReadKinds(reader)];
            for (var n = 0; n < items.Length; n++)
                items[n] = new BarrelStack(BlockTables.RequireAssigned(reader.ReadId()), reader.ReadByte());
            var progress = StationNetCodec.ReadFinite(reader);
            if (state.Profile is not { } profile || progress is < 0f or >= 1f || liquids.Sum(l => l.Ml) > profile.CapacityMl
                || liquids.Any(l => !ContentRegistry.IsBarrelLiquid(l.Liquid)))
                throw new InvalidDataException("barrel snapshot out of range");
            state.Contents = new BarrelContents(liquids, items, progress);
            _barrels[key] = state;
        }
    }

    private static int ReadKinds(PacketReader reader) => reader.ReadByte() is var kinds and <= BarrelContents.MaxKinds
        ? kinds
        : throw new InvalidDataException("barrel snapshot holds too many kinds");
}
