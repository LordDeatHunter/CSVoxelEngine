using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Simulation;

/// <summary>
/// The saplings planted in the world (an acorn, or any <see cref="ItemUseAction.PlantTree"/> use),
/// GL-free and main thread only: each is one cell with a species and a clock, and every
/// <see cref="SimulationConfig.SaplingPulseSeconds"/> (jittered per pulse) the manager grows
/// it one <see cref="TreeGrower.GrowFurther"/> pulse through the same reactive path a player's
/// ash uses (<see cref="Simulation.Growing.TreeTending.TryGrowTree"/>), until the species' own maturity step
/// (<see cref="TreeGrower.MaturityStepsAt"/>) — so a sapling becomes a tree over a few minutes.
/// A cell in an unloaded chunk waits (nothing is judged from air); a cell whose wood is gone
/// (mined, or grown over) is forgotten. Saved with the stations (<see cref="Capture"/>/<see cref="Restore"/>,
/// <c>stations.json</c>'s <c>Saplings</c>), so a reload carries every clock on where it was.
/// </summary>
public sealed class SaplingManager
{
    /// <summary>One scheduled sapling: the species and its root cell.</summary>
    private struct Sapling
    {
        public string Species;
        public int X, Y, Z;
        public float Age;
        public float NextSeconds;
        public int Pulses;
    }

    private readonly List<Sapling> _saplings = [];

    /// <summary>Saplings still growing (for tests and diagnostics).</summary>
    public int Count => _saplings.Count;

    /// <summary>
    /// Schedules a freshly planted sapling's root cell; a cell already scheduled keeps its clock
    /// (a second acorn on the same sapling changes nothing).
    /// </summary>
    public void Schedule(string species, int x, int y, int z, Random? random = null)
    {
        if (string.IsNullOrEmpty(species)) return;
        foreach (var sapling in _saplings)
        {
            if (sapling.X == x && sapling.Y == y && sapling.Z == z) return;
        }
        _saplings.Add(new Sapling
        {
            Species = species, X = x, Y = y, Z = z,
            NextSeconds = PulseSeconds(random ?? Random.Shared),
        });
    }

    /// <summary>Every growing sapling and its clock, for <c>stations.json</c>.</summary>
    public List<StationSaveData.SaplingData> Capture()
    {
        var saved = new List<StationSaveData.SaplingData>(_saplings.Count);
        foreach (var sapling in _saplings)
            saved.Add(new StationSaveData.SaplingData
            {
                Species = sapling.Species, Cell = [sapling.X, sapling.Y, sapling.Z], Age = sapling.Age,
                NextSeconds = sapling.NextSeconds, Pulses = sapling.Pulses,
            });
        return saved;
    }

    /// <summary>Takes back what <see cref="Capture"/> saved, replacing nothing already scheduled; returns how many
    /// entries were skipped (no species, no cell, a cell scheduled twice). An unknown species waits like an unloaded
    /// cell (<see cref="Update"/>), so a pack that comes back later finds it.</summary>
    public int Restore(List<StationSaveData.SaplingData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved)
        {
            if (data?.Cell is not { Length: 3 } cell || string.IsNullOrEmpty(data.Species)
                || Contains(cell[0], cell[1], cell[2]))
            {
                skipped++;
                continue;
            }
            _saplings.Add(new Sapling
            {
                Species = data.Species, X = cell[0], Y = cell[1], Z = cell[2],
                Age = float.IsFinite(data.Age) ? Math.Max(0f, data.Age) : 0f,
                NextSeconds = float.IsFinite(data.NextSeconds) && data.NextSeconds > 0f
                    ? data.NextSeconds : SimulationConfig.SaplingPulseSeconds,
                Pulses = Math.Max(0, data.Pulses),
            });
        }
        return skipped;
    }

    /// <summary>Whether a cell already has a scheduled sapling.</summary>
    public bool Contains(int x, int y, int z)
    {
        foreach (var sapling in _saplings)
        {
            if (sapling.X == x && sapling.Y == y && sapling.Z == z) return true;
        }
        return false;
    }

    /// <summary>
    /// Ages every sapling by <paramref name="deltaTime"/> and pulses the ones whose clock is up:
    /// one growth pulse through <paramref name="grow"/> (the world's reactive grow), and the
    /// sapling is forgotten once it has taken its species' maturity step, or once its wood is
    /// gone. An unloaded read or a refused grow (a covered sapling) leaves the sapling waiting
    /// with its clock reset, never dropping it.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, Func<string, int, int, int, int, TreeGrowthResult> grow,
        Random? random = null)
    {
        if (deltaTime <= 0f || chunks == null || grow == null || _saplings.Count == 0) return;
        var rng = random ?? Random.Shared;

        for (var i = _saplings.Count - 1; i >= 0; i--)
        {
            var sapling = _saplings[i];
            sapling.Age += deltaTime;
            if (sapling.Age < sapling.NextSeconds)
            {
                _saplings[i] = sapling;
                continue;
            }
            sapling.Age = 0f;
            sapling.NextSeconds = PulseSeconds(rng);

            var species = TreeSpeciesRegistry.TryGet(sapling.Species);
            if (species == null || !chunks.TryGetCell(sapling.X, sapling.Y, sapling.Z, out var id, out _))
            {
                // An unknown species or an unloaded cell: keep the sapling and wait
                _saplings[i] = sapling;
                continue;
            }
            if (id != species.WoodId)
            {
                // Its wood is gone (mined, or grown into something else): forget it
                _saplings.RemoveAt(i);
                continue;
            }

            var maturity = TreeGrower.MaturityStepsAt(species, sapling.X, sapling.Y, sapling.Z,
                WorldGenerationConfig.Seed);
            if (sapling.Pulses >= maturity)
            {
                _saplings.RemoveAt(i);
                continue;
            }

            if (grow(sapling.Species, sapling.X, sapling.Y, sapling.Z, 1).Status == TreeGrowthStatus.NotGrowable)
            {
                _saplings[i] = sapling;
                continue;
            }

            sapling.Pulses++;
            if (sapling.Pulses >= maturity)
            {
                _saplings.RemoveAt(i);
                continue;
            }
            _saplings[i] = sapling;
        }
    }

    // The gap before the next pulse: the configured seconds, jittered up to half either way so a
    // row of saplings planted together does not pulse in lockstep.
    private static float PulseSeconds(Random rng) =>
        SimulationConfig.SaplingPulseSeconds
        * (1f - SimulationConfig.SaplingPulseJitter * 0.5f + SimulationConfig.SaplingPulseJitter * rng.NextSingle());
}
