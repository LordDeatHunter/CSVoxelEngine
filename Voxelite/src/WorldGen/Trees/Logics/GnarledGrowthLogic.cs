using System;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// Gnarled growth: a thick trunk that leans out and bends back under a wide, flat crown. The tree follows its own
/// <see cref="GnarledTreePlan"/>: every signal walks to the first planned cell that is still missing and can grow, and
/// adds it, so the skeleton fills in from the root up; a cell that is blocked leaves out only what would have grown from
/// it. A plan is a pure function of the root cell and the tree's energy (read off the signal: every step costs one), so
/// the plan cache holds nothing that is not. Only lowers or zeroes the grower's weights. Stateless apart from that cache.
/// </summary>
internal sealed class GnarledGrowthLogic : IGrowthLogic
{
    /// <summary>Share of the signal energy a tree may lose to its per-tree roll: from low spreading trees to giants.</summary>
    private const float Variation = 0.46f;

    private static readonly GenerationalCache<(int X, int Y, int Z, int Lowest, int Energy), GnarledTreePlan> Plans = new(1024, 4);

    private static readonly Func<(int X, int Y, int Z, int Lowest, int Energy), GnarledTreePlan> BuildFor =
        static key => GnarledTreePlan.Build(key.X, key.Y, key.Z, key.Lowest, key.Energy);

    /// <inheritdoc />
    public string Name => "gnarled";

    /// <inheritdoc />
    public bool LeansTrunk => true;

    /// <inheritdoc />
    public int TreeEnergy(TreeSpecies species, SplitMix64 rng) =>
        Math.Max(1, species.SignalEnergy - rng.NextInt(0, (int)(species.SignalEnergy * Variation) + 1));

    /// <inheritdoc />
    public int MaxSpread(TreeSpecies species) => GnarledTreePlan.MaxSpread;

    /// <inheritdoc />
    public void AdjustWeights(in GrowthSignal signal, Span<float> weights)
    {
        var graph = signal.Graph;
        var depth = 0;
        for (var n = signal.Node; graph[n].Parent >= 0; n = graph[n].Parent) depth++;
        var plan = Plans.GetOrAdd((graph.RootX, graph.RootY, graph.RootZ, signal.Species.LowestBranchHeight,
            signal.Energy + depth), BuildFor);

        var step = StepToward(plan, in signal, NextCell(plan, in signal));
        for (var dir = 0; dir < TreeDirections.Count; dir++)
            if (dir != step)
                weights[dir] = 0f;
    }

    // The first planned cell the tree lacks whose parent it has and whose own cell is free. The tree grew in the plan's
    // order, so none before its own node count is missing unless one was cut: only then the whole plan is searched
    private static int NextCell(GnarledTreePlan plan, in GrowthSignal signal)
    {
        var grown = Math.Min(signal.Graph.Count, plan.Cells.Count);
        for (var i = grown; i < plan.Cells.Count; i++)
            if (CanGrow(plan, i, in signal)) return i;
        for (var i = 1; i < grown; i++)
            if (CanGrow(plan, i, in signal)) return i;
        return -1;
    }

    private static bool CanGrow(GnarledTreePlan plan, int index, in GrowthSignal signal)
    {
        var graph = signal.Graph;
        var cell = plan.Cells[index];
        int x = graph.RootX + cell.X, y = graph.RootY + cell.Y, z = graph.RootZ + cell.Z;
        if (graph.Occupies(x, y, z) || !signal.Space.IsFree(x, y, z)) return false;
        var parent = plan.Cells[cell.Parent];
        return graph.NodeAt(graph.RootX + parent.X, graph.RootY + parent.Y, graph.RootZ + parent.Z) is var node and >= 0
               && !graph[node].IsFeature;
    }

    // The direction from the signal's node to the next cell on the planned path to the target, or -1 off that path
    private static int StepToward(GnarledTreePlan plan, in GrowthSignal signal, int target)
    {
        int x = signal.NodeX - signal.Graph.RootX, y = signal.NodeY - signal.Graph.RootY, z = signal.NodeZ - signal.Graph.RootZ;
        for (var i = target; i > 0; i = plan.Cells[i].Parent)
        {
            var parent = plan.Cells[plan.Cells[i].Parent];
            if (parent.X != x || parent.Y != y || parent.Z != z) continue;
            for (var dir = 0; dir < TreeDirections.Count; dir++)
                if (TreeDirections.Dx[dir] == plan.Cells[i].X - x && TreeDirections.Dy[dir] == plan.Cells[i].Y - y
                    && TreeDirections.Dz[dir] == plan.Cells[i].Z - z)
                    return dir;
        }
        return -1;
    }

    /// <inheritdoc />
    public int EnergyAfterTurn(in GrowthSignal signal, int chosenDir, int energy) => energy;
}
