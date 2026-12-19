using System;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// Palm growth: one unbranched trunk that leans. Every step climbs straight up, except at a few hashed heights low on
/// the trunk where it steps one cell sideways in the tree's lean (<see cref="LeanStepAt"/>): the steps start low and
/// spread further apart as the trunk rises, so it bows out near its foot and straightens toward its crown, the last
/// <see cref="StraightTop"/> cells always straight up so the frond crown sits level on a leader tip. A diagonal lean
/// alternates its two sides. The lean (how many steps, which way, where they start) is a pure hash of the root cell
/// and the tree's energy, drawn without touching the tree's random stream, so worldgen, reactive growth and a tree
/// rebuilt from the world agree; like the cactus's arm runs it carries no world seed.
/// <para>
/// A node that already continues only lets the signal follow that continuation, so the trunk never forks and the one
/// childless node, the top, is the only tip. Only lowers or zeroes the grower's weights; never Down. Stateless.
/// </para>
/// </summary>
internal sealed class PalmGrowthLogic : IGrowthLogic
{
    /// <summary>Share of the signal energy a tree may lose to its per-tree roll: palms of clearly varied height.</summary>
    private const float Variation = 0.35f;

    /// <summary>Most sideways steps one trunk takes.</summary>
    internal const int MaxLeanSteps = 3;

    /// <summary>Cells at the top of the trunk that always climb straight up.</summary>
    internal const int StraightTop = 3;

    private const ulong LeanSalt = 0x9A1A_0A51UL;

    /// <inheritdoc />
    public string Name => "palm";

    /// <inheritdoc />
    public int TreeEnergy(TreeSpecies species, SplitMix64 rng) =>
        Math.Max(1, species.SignalEnergy - rng.NextInt(0, (int)(species.SignalEnergy * Variation) + 1));

    /// <inheritdoc />
    public int MaxSpread(TreeSpecies species) => MaxLeanSteps;

    /// <inheritdoc />
    public void AdjustWeights(in GrowthSignal signal, Span<float> weights)
    {
        var graph = signal.Graph;
        var follow = -1;
        for (var dir = 0; dir < TreeDirections.Count && follow < 0; dir++)
        {
            var child = graph.ChildIn(signal.Node, dir);
            if (child >= 0 && !graph[child].IsFeature)
                follow = dir;
        }

        var target = follow;
        if (target < 0)
        {
            var depth = Depth(graph, signal.Node);
            // Every step costs one energy, so the tree's own energy is what is left plus the path climbed
            target = LeanStepAt(graph.RootX, graph.RootY, graph.RootZ, signal.Species.LowestBranchHeight,
                signal.Energy + depth, depth);
            if (target != TreeDirections.Up
                && (!(weights[target] > 0f) || !signal.Space.IsFree(signal.NodeX + TreeDirections.Dx[target],
                    signal.NodeY, signal.NodeZ + TreeDirections.Dz[target])))
                target = TreeDirections.Up;
        }

        for (var dir = 0; dir < TreeDirections.Count; dir++)
        {
            if (dir != target)
                weights[dir] = 0f;
        }
    }

    /// <summary>
    /// The direction the trunk of the palm rooted at (<paramref name="rootX"/>, <paramref name="rootY"/>,
    /// <paramref name="rootZ"/>) with energy <paramref name="energy"/> takes out of its node <paramref name="depth"/>
    /// steps from the root: a side at each of its lean steps, otherwise <see cref="TreeDirections.Up"/>. The first
    /// step sits at <paramref name="lowest"/> or a cell above, each next one a cell further on than the gap before it,
    /// and none within <see cref="StraightTop"/> of the top. A pure function of its arguments.
    /// </summary>
    internal static int LeanStepAt(int rootX, int rootY, int rootZ, int lowest, int energy, int depth)
    {
        var hash = SplitMix64.Mix(SplitMix64.Hash(rootX, rootZ, rootY) ^ LeanSalt);
        var amount = SplitMix64.Unit(hash, 0);
        var steps = amount < 0.15f ? 0 : amount < 0.45f ? 1 : amount < 0.8f ? 2 : MaxLeanSteps;
        var side = (int)(SplitMix64.Unit(hash, 1) * 4f);
        var diagonal = SplitMix64.Unit(hash, 2) < 0.5f;
        // The side square to the lean, for a diagonal lean: X for a Z lean and Z for an X lean
        var cross = (side < 2 ? 2 : 0) + (SplitMix64.Unit(hash, 3) < 0.5f ? 0 : 1);

        var at = Math.Max(1, lowest) + (SplitMix64.Unit(hash, 4) < 0.5f ? 0 : 1);
        for (var k = 0; k < steps; k++)
        {
            if (at > energy - StraightTop) break;
            if (at == depth) return diagonal && k % 2 == 1 ? cross : side;
            at += 2 + k;
        }
        return TreeDirections.Up;
    }

    // Steps from the root to the node along its parents
    private static int Depth(TreeGraph graph, int node)
    {
        var depth = 0;
        for (var n = node; graph[n].Parent >= 0; n = graph[n].Parent)
            depth++;
        return depth;
    }

    /// <inheritdoc />
    public int EnergyAfterTurn(in GrowthSignal signal, int chosenDir, int energy) => energy;
}
