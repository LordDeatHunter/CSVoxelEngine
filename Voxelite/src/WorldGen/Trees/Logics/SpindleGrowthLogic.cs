using System;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// The growth of a tree that races for the light out of a deep cleft (the ironbark): one tall bare trunk, straight but for
/// up to two steps aside, that opens into a small sparse crown only in its last <see cref="CrownEnergy"/> of growth. Where
/// the trunk steps, and which way, is a pure hash of the root cell, as a palm's lean is (<see cref="PalmGrowthLogic"/>), so
/// worldgen, reactive growth and a tree rebuilt from the world agree. In the crown a limb climbs one cell and runs level the
/// next, as an oak's does. Stateless.
/// </summary>
internal sealed class SpindleGrowthLogic : IGrowthLogic
{
    /// <summary>Share of the signal energy a tree may lose to its per-tree roll.</summary>
    private const float Variation = 0.22f;

    /// <summary>The steps of a full signal left for the crown.</summary>
    private const int CrownEnergy = 6;

    private const int MaxSteps = 2;
    private const ulong LeanSalt = 0x59A1_D1E0UL;

    /// <inheritdoc />
    public string Name => "spindle";

    /// <inheritdoc />
    public int TreeEnergy(TreeSpecies species, SplitMix64 rng) =>
        Math.Max(1, species.SignalEnergy - rng.NextInt(0, (int)(species.SignalEnergy * Variation) + 1));

    /// <inheritdoc />
    public int MaxSpread(TreeSpecies species) => CrownEnergy + MaxSteps;

    /// <inheritdoc />
    public void AdjustWeights(in GrowthSignal signal, Span<float> weights)
    {
        if (signal.Energy <= CrownEnergy)
        {
            if (!TreeDirections.IsVertical(signal.IncomingDir)) weights[TreeDirections.Up] = 1.5f;
            else if (signal.Energy < CrownEnergy && !signal.IsInTrunk) weights[TreeDirections.Up] *= 0.4f;
            return;
        }

        var target = Trunk(in signal);
        for (var dir = 0; dir < TreeDirections.Count; dir++)
            if (dir != target) weights[dir] = 0f;
        if (target >= 0 && weights[target] <= 0f) weights[target] = 1f;
    }

    /// <inheritdoc />
    public int EnergyAfterTurn(in GrowthSignal signal, int chosenDir, int energy) => energy;

    // The one way on for a signal still in the trunk: the trunk it follows, or up, or aside at a step
    private static int Trunk(in GrowthSignal signal)
    {
        for (var dir = 0; dir < TreeDirections.Count; dir++)
        {
            var child = signal.Graph.ChildIn(signal.Node, dir);
            if (child >= 0 && !signal.Graph[child].IsFeature) return dir;
        }

        // Right after a step aside the trunk climbs again
        if (!TreeDirections.IsVertical(signal.IncomingDir)) return TreeDirections.Up;
        var graph = signal.Graph;
        var hash = SplitMix64.Mix(SplitMix64.Hash(graph.RootX, graph.RootZ, graph.RootY) ^ LeanSalt);
        var steps = (int)(SplitMix64.Unit(hash, 0) * (MaxSteps + 1));
        var side = (int)(SplitMix64.Unit(hash, 1) * 4f);
        for (var step = 0; step < steps; step++)
        {
            var at = signal.Species.LowestBranchHeight + (int)((step + SplitMix64.Unit(hash, 2 + step)) * 9f);
            if (signal.Height == at && signal.Space.IsFree(signal.NodeX + TreeDirections.Dx[side], signal.NodeY,
                    signal.NodeZ + TreeDirections.Dz[side])) return side;
        }
        return TreeDirections.Up;
    }
}
