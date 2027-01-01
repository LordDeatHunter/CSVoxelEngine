using System;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// Baobab growth: a tall, massive, unbranched trunk topped by a small flat crown of stubby limbs.
/// The trunk climbs to its own <see cref="TrunkTop"/> (a share of the tree's rolled energy, never
/// under the species' <c>lowestBranchHeight</c>, so a stronger tree stands taller), forks eagerly
/// (<see cref="ForkBoost"/>) only on its top <see cref="ForkBand"/> cells and stops there. The limbs
/// then spread level out to <see cref="LimbReach"/> cells from the trunk column (Chebyshev) and climb
/// at most <see cref="CrownRise"/> cells above the trunk top, so the crown is far wider than it is
/// deep. The bounds are enforced by zeroed weights, never by the energy accounting. Only lowers,
/// zeroes or multiplies the grower's weights: it never raises a weight the grower zeroed (the
/// trunk's sides below <c>lowestBranchHeight</c>, Down), which keeps <see cref="TreeGraph.FromWorld"/>'s
/// root-level buttress rule exact. Stateless.
/// </summary>
internal sealed class BaobabGrowthLogic : IGrowthLogic
{
    /// <summary>Share of the signal energy a tree may lose to its per-tree roll (size variety).</summary>
    private const float Variation = 0.25f;

    /// <summary>Share of the tree's energy its trunk climbs before the crown (<see cref="TrunkTop"/>).</summary>
    internal const float TrunkShare = 0.45f;

    /// <summary>Trunk cells under <see cref="TrunkTop"/> on which the trunk may fork.</summary>
    internal const int ForkBand = 1;

    /// <summary>Multiplier on the trunk's side weights where it may fork.</summary>
    internal const float ForkBoost = 3f;

    /// <summary>Largest Chebyshev horizontal distance of a limb node from the trunk column.</summary>
    internal const int LimbReach = 6;

    /// <summary>Multiplier on a level limb's side weights that lead away from the trunk column.</summary>
    internal const float OutwardBoost = 2f;

    /// <summary>Cells a limb may climb above <see cref="TrunkTop"/>.</summary>
    internal const int CrownRise = 3;

    /// <summary>Multiplier on a level limb's up weight: the limbs mostly spread, and climb now and then.</summary>
    internal const float ClimbDamp = 0.35f;

    /// <inheritdoc />
    public string Name => "baobab";

    /// <inheritdoc />
    public int TreeEnergy(TreeSpecies species, SplitMix64 rng) =>
        Math.Max(1, species.SignalEnergy - rng.NextInt(0, (int)(species.SignalEnergy * Variation) + 1));

    /// <summary>
    /// The height above the root where a tree that rolled <paramref name="treeEnergy"/> ends its trunk: the
    /// <see cref="TrunkShare"/> of it, never under the species' <c>lowestBranchHeight</c>.
    /// </summary>
    internal static int TrunkTop(TreeSpecies species, int treeEnergy) =>
        Math.Max(species.LowestBranchHeight, (int)MathF.Round(treeEnergy * TrunkShare));

    /// <inheritdoc />
    public int MaxSpread(TreeSpecies species) => LimbReach;

    /// <inheritdoc />
    public void AdjustWeights(in GrowthSignal signal, Span<float> weights)
    {
        if (signal.IsInTrunk)
        {
            // Every trunk step costs one energy and none is lost before the first turn, so the signal's
            // energy plus its height is the tree's own roll
            var top = TrunkTop(signal.Species, signal.Energy + signal.Height);
            var forks = signal.Height >= top - ForkBand;
            for (var dir = 0; dir < TreeDirections.Up; dir++)
                weights[dir] = forks ? weights[dir] * ForkBoost : 0f;
            if (signal.Height >= top)
                weights[TreeDirections.Up] = 0f;
            return;
        }

        // A limb spreads outward: never back toward the trunk column, never past the reach
        var rootX = signal.Graph.RootX;
        var rootZ = signal.Graph.RootZ;
        var here = Math.Max(Math.Abs(signal.NodeX - rootX), Math.Abs(signal.NodeZ - rootZ));
        for (var dir = 0; dir < TreeDirections.Up; dir++)
        {
            var dx = Math.Abs(signal.NodeX + TreeDirections.Dx[dir] - rootX);
            var dz = Math.Abs(signal.NodeZ + TreeDirections.Dz[dir] - rootZ);
            var next = Math.Max(dx, dz);
            if (next > LimbReach || next < here)
                weights[dir] = 0f;
            else if (next > here)
                weights[dir] *= OutwardBoost;
        }
        // The crown stays flat: a limb climbs only a few cells above the trunk's top
        if (signal.Height >= CrownCeiling(signal))
            weights[TreeDirections.Up] = 0f;
        else
            weights[TreeDirections.Up] *= ClimbDamp;
    }

    // The highest a limb climbs: CrownRise over the top of the tree's trunk chain
    private static int CrownCeiling(in GrowthSignal signal)
    {
        var graph = signal.Graph;
        var node = TreeGraph.Root;
        while (graph.ChildIn(node, TreeDirections.Up) is var up && up >= 0)
            node = up;
        return graph[node].Y - graph.RootY + CrownRise;
    }

    /// <inheritdoc />
    public int EnergyAfterTurn(in GrowthSignal signal, int chosenDir, int energy) => energy;
}
