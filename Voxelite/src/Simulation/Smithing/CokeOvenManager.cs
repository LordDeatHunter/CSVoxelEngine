using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Smithing;

/// <summary>
/// The coke ovens of a world, keyed by the structure's anchor cell: any fuel burns in the firebox, a batch dry-burns in
/// the chamber above it and what it sweats out gathers in the trough. The batch itself is <see cref="CokeOvenState"/>'s.
/// Like <see cref="BloomeryManager"/>, <see cref="Update"/> doubles as the structure's integrity sweep, and the whole state
/// is saved and mirrored to clients (<see cref="CokeOvenSnapshots"/>). Main thread only.
/// </summary>
public sealed class CokeOvenManager
{
    private readonly Dictionary<(int X, int Y, int Z), CokeOvenState> _ovens = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();
    private readonly List<Vector3> _litCells = new();
    private readonly List<Vector3> _flueCells = new();

    /// <summary>Whether any oven is tracked.</summary>
    public bool HasAny => _ovens.Count > 0;

    /// <summary>Particle and light origins of every lit oven, in the form <see cref="KilnManager.LitCells"/> uses.</summary>
    public IReadOnlyList<Vector3> LitCells => _litCells;

    /// <summary>Smoke origins of every lit oven, its vent's mouth, in the same form.</summary>
    public IReadOnlyList<Vector3> FlueCells => _flueCells;

    /// <summary>Registers an oven (or refreshes the facing and anchor id of one already known).</summary>
    public CokeOvenState Ensure(Vector3 anchor, int facing, ushort anchorId)
    {
        var key = VoxelCoords.BlockCellOf(anchor);
        if (!_ovens.TryGetValue(key, out var state)) _ovens[key] = state = new CokeOvenState();
        state.Facing = facing;
        state.AnchorId = anchorId;
        state.Profile = ProfileOf(anchorId);
        return state;
    }

    /// <summary>The profile of block <paramref name="anchorId"/>, or <see cref="CokeOvenProfile.Default"/> when it is no
    /// coke oven.</summary>
    public static CokeOvenProfile ProfileOf(ushort anchorId) => BlockType.ById[anchorId]?.CokeOven ?? CokeOvenProfile.Default;

    /// <summary>The oven anchored at this cell, or null when none is tracked.</summary>
    public CokeOvenState? StateAt(Vector3 anchor) => _ovens.GetValueOrDefault(VoxelCoords.BlockCellOf(anchor));

    /// <summary>Every tracked oven, for the render pass.</summary>
    public IEnumerable<(Vector3 Anchor, CokeOvenState State)> View()
    {
        foreach (var (key, state) in _ovens)
            yield return (new Vector3(key.X, key.Y, key.Z), state);
    }

    /// <summary>Loads one unit of <paramref name="id"/> into the chamber (<see cref="CokeOvenState.AddLoad"/>).</summary>
    public bool TryLoad(Vector3 anchor, ushort id) => StateAt(anchor)?.AddLoad(id, 1) == 1;

    /// <summary>Puts one unit of <paramref name="fuel"/> into the firebox: anything that burns, one kind at a time.</summary>
    public bool TryAddFuel(Vector3 anchor, Item fuel)
    {
        if (StateAt(anchor) is not { } state || !StationFuel.Accepts(null, fuel)) return false;
        if (state.Fuel >= state.Profile.FuelCap || (state.Fuel > 0 && state.FuelItemId != fuel.Id)) return false;
        state.FuelItemId = fuel.Id;
        state.FuelSeconds = fuel.FuelSeconds;
        state.Fuel++;
        return true;
    }

    /// <summary>Whether a strike would light the oven: unlit, with fuel and at least one whole charge.</summary>
    public bool CanIgnite(Vector3 anchor) => StateAt(anchor) is { Lit: false, Fuel: > 0, Charges: > 0 };

    /// <summary>Lights the oven, spending its first unit of fuel.</summary>
    public bool Ignite(Vector3 anchor)
    {
        if (!CanIgnite(anchor)) return false;
        var state = StateAt(anchor)!;
        state.Fuel--;
        state.Lit = true;
        state.BurnLeft = state.FuelSeconds;
        RefreshCells();
        return true;
    }

    /// <summary>Hands over what a finished batch left; false when nothing waits.</summary>
    public bool TryCollect(Vector3 anchor, List<ushort> output)
    {
        if (StateAt(anchor) is not { ResultCount: > 0 } state) return false;
        for (var i = 0; i < state.ResultCount; i++) output.Add(state.ResultId);
        (state.ResultId, state.ResultCount) = (0, 0);
        return true;
    }

    /// <summary>Takes the raw load back out of an oven that is not burning; false for a lit or an empty one.</summary>
    public bool TryUnload(Vector3 anchor, List<ushort> output)
    {
        if (StateAt(anchor) is not { Lit: false, Load: > 0 } state) return false;
        Unload(state, output);
        return true;
    }

    /// <summary>Takes the load, lit or not, and the unburnt fuel back out into <paramref name="output"/>, one id per unit;
    /// the fire the batch has had is lost. What a finished batch left stays, and so does a liquid fuel.</summary>
    public void TakeInputs(Vector3 anchor, List<ushort> output)
    {
        if (StateAt(anchor) is not { } state) return;
        Unload(state, output);
        if (!StationFuel.IsSolid(state.FuelItemId)) return;
        for (var i = 0; i < state.Fuel; i++) output.Add(state.FuelItemId);
        state.Fuel = 0;
    }

    private static void Unload(CokeOvenState state, List<ushort> output)
    {
        for (var i = 0; i < state.Load; i++) output.Add(state.InputId);
        (state.InputId, state.Load, state.Progress) = (0, 0, 0f);
    }

    /// <summary>Takes up to <paramref name="maxMl"/> of liquid out of the trough and returns how much it was.</summary>
    public int Drain(Vector3 anchor, int maxMl)
    {
        if (StateAt(anchor) is not { } state) return 0;
        var ml = Math.Clamp(maxMl, 0, state.LiquidMl);
        state.LiquidMl -= ml;
        return ml;
    }

    /// <summary>Drops a broken oven's load, fuel and products at <paramref name="dropCell"/> and forgets it.</summary>
    public void NotifyBlockRemoved(Vector3 anchor, Vector3 dropCell, DropManager? drops)
    {
        if (!_ovens.Remove(VoxelCoords.BlockCellOf(anchor), out var state)) return;
        SpawnContents(state, dropCell, drops);
        RefreshCells();
    }

    /// <summary>
    /// Runs the fires and sweeps broken structures: an oven that lost a cell to anything but mining (a blast) is reverted
    /// to its blocks, drops what it held and is forgotten. One with a cell in an unloaded chunk freezes instead.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops)
    {
        if (deltaTime <= 0f || _ovens.Count == 0) return;
        _stale.Clear();
        var changed = false;
        foreach (var (key, state) in _ovens)
        {
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _)) continue;
            var anchor = new Vector3(key.X, key.Y, key.Z);
            if (id != state.AnchorId || BlockType.ById[id] is not { Multiblock: not null } type
                || (!Multiblock.IsIntact(chunks, anchor, state.Facing, type, out var anyUnloaded) && !anyUnloaded))
            {
                _stale.Add(key);
                continue;
            }
            changed |= state.Tick(deltaTime);
        }

        foreach (var key in _stale)
        {
            _ovens.Remove(key, out var state);
            changed = true;
            var anchor = new Vector3(key.X, key.Y, key.Z);
            Revert(chunks, state!, anchor);
            SpawnContents(state!, anchor, drops);
        }
        if (changed) RefreshCells();
    }

    private static void Revert(ChunkManager chunks, CokeOvenState state, Vector3 anchor)
    {
        if (BlockType.ById[state.AnchorId] is not { Multiblock: not null } type) return;
        var touched = new HashSet<Vector3>();
        Multiblock.Revert(chunks, anchor, state.Facing, type, null, touched);
        foreach (var chunkPos in touched)
            if (chunks.Chunks.TryGetValue(chunkPos, out var chunk))
                chunk.RemeshAfterBatchEdit(chunks);
    }

    // The liquid runs into the ground
    private static void SpawnContents(CokeOvenState state, Vector3 cell, DropManager? drops)
    {
        if (drops == null) return;
        if (state.Load > 0) drops.Spawn(state.InputId, cell, state.Load);
        if (state.Fuel > 0 && StationFuel.IsSolid(state.FuelItemId)) drops.Spawn(state.FuelItemId, cell, state.Fuel);
        if (state.ResultCount > 0) drops.Spawn(state.ResultId, cell, state.ResultCount);
    }

    private void RefreshCells()
    {
        _litCells.Clear();
        _flueCells.Clear();
        foreach (var (key, state) in _ovens)
        {
            if (!state.Lit) continue;
            var anchor = new Vector3(key.X, key.Y, key.Z);
            _litCells.Add(CokeOvenLayout.ToWorld(anchor, state.Facing, CokeOvenLayout.FireLocal) - FireParticleSystem.SpawnOffset);
            _flueCells.Add(CokeOvenLayout.ToWorld(anchor, state.Facing, CokeOvenLayout.VentLocal) - FireParticleSystem.SpawnOffset);
        }
    }

    internal List<StationSaveData.CokeOvenData> Capture() => CokeOvenSnapshots.Capture(_ovens);

    internal int Restore(IReadOnlyList<StationSaveData.CokeOvenData>? saved)
    {
        var skipped = CokeOvenSnapshots.Restore(saved, _ovens);
        RefreshCells();
        return skipped;
    }

    internal void WriteNet(PacketWriter writer) => CokeOvenSnapshots.Write(writer, _ovens);

    /// <summary>Replaces the ovens with the server's: a client's mirror, which never runs <see cref="Update"/>.</summary>
    internal void ReadNet(PacketReader reader)
    {
        CokeOvenSnapshots.Read(reader, _ovens);
        RefreshCells();
    }
}
