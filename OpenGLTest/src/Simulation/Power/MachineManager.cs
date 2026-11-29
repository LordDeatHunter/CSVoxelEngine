using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// The powered machines (plans/TODO.md P-21): the machine blocks of the power networks (<see cref="PowerKind.Machine"/>)
/// worked at their network's speed. A crusher or a sawmill holds a stack of one input (up to
/// <see cref="MachineConfig.InputCap"/>, put in by right-click, <see cref="TryInsert"/>) and works one unit for its block's
/// <see cref="PowerProfile.Seconds"/> at speed 1, throwing the recipe's result and byproducts out on top of itself; a
/// mechanical bellows strokes the tuyere it stands against every <see cref="MachineConfig.BellowsStrokeSeconds"/> at speed
/// 1. Everything here is the authoritative side's (singleplayer, the server): a client sees the drops and the spinning
/// shafts. A machine whose block is gone drops what it held. Main thread only.
/// </summary>
public sealed class MachineManager
{
    /// <summary>What one crusher or sawmill holds: its input, how many, and how far the unit being worked is.</summary>
    public sealed class MachineState
    {
        public ushort InputId;
        public int Count;

        /// <summary>Seconds of work done on the current unit, at speed 1.</summary>
        public float Progress;
    }

    private readonly Dictionary<(int X, int Y, int Z), MachineState> _machines = new();
    private readonly Dictionary<(int X, int Y, int Z), float> _strokeClocks = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();

    /// <summary>What the machine at <paramref name="cell"/> holds, or null when it holds nothing.</summary>
    public MachineState? StateAt((int X, int Y, int Z) cell) => _machines.GetValueOrDefault(cell);

    /// <summary>The recipe a <paramref name="kind"/> machine works <paramref name="inputId"/> by, or null for none.</summary>
    public static CrushRecipe? RecipeFor(MachineKind kind, ushort inputId) => kind switch
    {
        MachineKind.Crush => ContentRegistry.CrushRecipeForInput(inputId),
        MachineKind.Saw => ContentRegistry.SawRecipeForInput(inputId),
        _ => null,
    };

    /// <summary>The machine kind of the block at <paramref name="cell"/> (<see cref="MachineKind.None"/> for none).</summary>
    public static MachineKind KindAt(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BlockType.ById[id]?.Power is { } power
            ? power.Machine
            : MachineKind.None;

    /// <summary>
    /// Puts up to <paramref name="count"/> of <paramref name="inputId"/> into the <paramref name="kind"/> machine at
    /// <paramref name="cell"/>: only an input it has a recipe for, only onto an empty machine or a stack of the same
    /// input, and only up to <see cref="MachineConfig.InputCap"/>. Returns how many it took.
    /// </summary>
    public int TryInsert((int X, int Y, int Z) cell, MachineKind kind, ushort inputId, int count)
    {
        if (count <= 0 || RecipeFor(kind, inputId) == null) return 0;
        if (!_machines.TryGetValue(cell, out var state))
        {
            state = new MachineState();
            _machines[cell] = state;
        }
        if (state.Count > 0 && state.InputId != inputId) return 0;
        var taken = Math.Min(count, MachineConfig.InputCap - state.Count);
        if (taken <= 0) return 0;
        state.InputId = inputId;
        state.Count += taken;
        return taken;
    }

    /// <summary>Takes everything the machine at <paramref name="cell"/> holds out of it; false when it holds nothing.</summary>
    public bool TryTake((int X, int Y, int Z) cell, out ushort inputId, out int count)
    {
        inputId = 0;
        count = 0;
        if (!_machines.Remove(cell, out var state) || state.Count <= 0) return false;
        inputId = state.InputId;
        count = state.Count;
        return true;
    }

    /// <summary>
    /// One authoritative frame: drops what a machine whose block is gone held, then works every machine of
    /// <paramref name="power"/>'s turning networks. A finished unit throws its recipe out on top of the machine; a bellows
    /// stroke calls <paramref name="pumpBellows"/> with its cell and <see cref="MachineConfig.BellowsStrokeFallBlocks"/>.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, PowerManager power, DropManager drops,
        Func<(int X, int Y, int Z), float, bool> pumpBellows)
    {
        if (deltaTime <= 0f) return;
        SweepGone(chunks, drops);
        foreach (var (cell, profile, speed) in power.Machines())
        {
            if (profile.Machine == MachineKind.Bellows)
            {
                Stroke(cell, speed, deltaTime, pumpBellows);
                continue;
            }
            if (speed <= 0f || !_machines.TryGetValue(cell, out var state) || state.Count <= 0) continue;
            state.Progress += deltaTime * speed;
            if (state.Progress < profile.Seconds) continue;
            state.Progress = 0f;
            state.Count--;
            if (RecipeFor(profile.Machine, state.InputId) is { } recipe)
                drops.SpawnCrushed(recipe, new Vector3(cell.X, cell.Y + 1, cell.Z));
            if (state.Count == 0) _machines.Remove(cell);
        }
    }

    // A bellows strokes once its clock has run a stroke's length at its network's speed; a still one starts over
    private void Stroke((int X, int Y, int Z) cell, float speed, float deltaTime,
        Func<(int X, int Y, int Z), float, bool> pumpBellows)
    {
        if (speed <= 0f)
        {
            _strokeClocks.Remove(cell);
            return;
        }
        var clock = _strokeClocks.GetValueOrDefault(cell) + deltaTime * speed;
        if (clock >= MachineConfig.BellowsStrokeSeconds)
        {
            clock -= MachineConfig.BellowsStrokeSeconds;
            pumpBellows(cell, MachineConfig.BellowsStrokeFallBlocks);
        }
        _strokeClocks[cell] = clock;
    }

    // A loaded machine cell that no longer holds a machine its input fits drops the input where it stood
    private void SweepGone(ChunkManager chunks, DropManager drops)
    {
        _stale.Clear();
        foreach (var (cell, state) in _machines)
        {
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) == null) continue;
            if (RecipeFor(KindAt(chunks, cell), state.InputId) == null) _stale.Add(cell);
        }
        foreach (var cell in _stale)
        {
            _machines.Remove(cell, out var state);
            for (var i = 0; i < state!.Count; i++)
                drops.Spawn(state.InputId, new Vector3(cell.X, cell.Y, cell.Z));
        }
        foreach (var cell in _strokeClocks.Keys.Where(c => chunks.ChunkAt(c.X, c.Y, c.Z) != null
                     && KindAt(chunks, c) != MachineKind.Bellows).ToList())
            _strokeClocks.Remove(cell);
    }

    /// <summary>Every machine holding something by content name, for <c>stations.json</c> (at most
    /// <see cref="StationNetCodec.MaxEntries"/>).</summary>
    internal List<StationSaveData.MachineData> Capture() => _machines
        .Take(StationNetCodec.MaxEntries)
        .Select(pair => new StationSaveData.MachineData
        {
            Cell = [pair.Key.X, pair.Key.Y, pair.Key.Z],
            Input = SaveNames.NameOf(pair.Value.InputId),
            Count = pair.Value.Count,
            Progress = pair.Value.Progress,
        })
        .ToList();

    /// <summary>Adds the machines saved by <see cref="Capture"/>; an entry with a bad cell, count or an input that no
    /// longer resolves is dropped. Returns how many were dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.MachineData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var cell) || data.Input == null
                || !SaveNames.TryResolve(data.Input, out var input) || data.Count <= 0)
            {
                skipped++;
                continue;
            }
            _machines[cell] = new MachineState
            {
                InputId = input,
                Count = Math.Min(data.Count, MachineConfig.InputCap),
                Progress = float.IsFinite(data.Progress) ? Math.Max(0f, data.Progress) : 0f,
            };
        }
        return skipped;
    }
}
