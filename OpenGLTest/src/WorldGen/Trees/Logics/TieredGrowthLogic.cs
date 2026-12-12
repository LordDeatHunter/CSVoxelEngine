using System;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// Tiered growth (a spruce), driven by the species' <see cref="TreeSpecies.Tiers"/>: a straight trunk that forks only
/// at irregularly spaced tier heights, each tier throwing a hashed set of sides out as short level arms. An arm runs
/// straight out to its <see cref="TreeTiers.ArmLength"/> (longer low on the tree, shorter toward the top, so the tree
/// comes out a ragged cone), and any arm cell may sprout a one-block twig square to it, so the tips that wear the leaf
/// clusters sit along the arm as well as at its end. Every choice is a pure hash of the tree's key
/// (<see cref="TreeTiers.KeyOf"/>), never a random draw, so every pulse agrees on the tiers and a tree rebuilt from the
/// world keeps them.
/// <para>
/// The tree's energy is read off the signal: one step costs one energy and a turn costs nothing extra, so a signal at
/// height <c>h</c> on the trunk holds <c>E - h</c>, and one <c>run</c> cells out along an arm <c>E - h - run</c>. A
/// finished arm closes (weight 0), and once the trunk has reached its full height its pull drops to that of an arm, so
/// the pulses go into the unfinished arms instead of dying at the top. Only lowers or zeroes the grower's weights, so
/// the sides under <c>lowestBranchHeight</c> stay closed. Stateless.
/// </para>
/// </summary>
internal sealed class TieredGrowthLogic : IGrowthLogic
{
    /// <inheritdoc />
    public string Name => "tiered";

    /// <inheritdoc />
    public int TreeEnergy(TreeSpecies species, SplitMix64 rng)
    {
        var variation = species.Tiers!.HeightVariation;
        return Math.Max(1, species.SignalEnergy - rng.NextInt(0, (int)(species.SignalEnergy * variation) + 1));
    }

    /// <inheritdoc />
    public int MaxSpread(TreeSpecies species) => species.Tiers!.MaxArm;

    /// <inheritdoc />
    public void AdjustWeights(in GrowthSignal signal, Span<float> weights)
    {
        var tiers = signal.Species.Tiers!;
        var graph = signal.Graph;
        if (signal.IsInTrunk)
        {
            AdjustTrunk(in signal, tiers, weights);
            return;
        }

        if (signal.Turns > 1)
        {
            // A twig is one block long
            weights.Clear();
            return;
        }

        // An arm cell: straight on until the arm's length, plus its twig
        var side = signal.IncomingDir;
        var run = Math.Abs(signal.NodeX - graph.RootX) + Math.Abs(signal.NodeZ - graph.RootZ);
        var height = signal.Height;
        var energy = signal.Energy + run + height;
        var key = TreeTiers.KeyOf(graph.RootX, graph.RootY, graph.RootZ, energy);
        var length = tiers.ArmLength(key, energy, height, side);

        var outward = weights[side];
        var twig = tiers.TwigSide(key, height, side, run);
        var twigWeight = twig >= 0 ? weights[twig] : 0f;
        weights.Clear();

        var next = graph.ChildIn(signal.Node, side);
        if (run < length && (next < 0 || !ArmComplete(in signal, tiers, key, height, side, next, run + 1, length)))
            weights[side] = outward;
        if (twig >= 0 && graph.ChildIn(signal.Node, twig) < 0)
            weights[twig] = twigWeight;
    }

    // The trunk forks only at a tier, toward the tier's sides, and stops pulling once it stands at full height
    private static void AdjustTrunk(in GrowthSignal signal, TreeTiers tiers, Span<float> weights)
    {
        var graph = signal.Graph;
        var height = signal.Height;
        var energy = signal.Energy + height;
        var key = TreeTiers.KeyOf(graph.RootX, graph.RootY, graph.RootZ, energy);
        var lowest = signal.Species.LowestBranchHeight;
        var mask = height >= lowest && tiers.IsTier(key, lowest, height) ? tiers.ArmMask(key, height) : 0;

        for (var side = 0; side < TreeDirections.Up; side++)
        {
            if ((mask & (1 << side)) == 0)
            {
                weights[side] = 0f;
                continue;
            }
            var arm = graph.ChildIn(signal.Node, side);
            var length = tiers.ArmLength(key, energy, height, side);
            if (arm >= 0 && ArmComplete(in signal, tiers, key, height, side, arm, 1, length))
                weights[side] = 0f;
        }

        // A trunk at full height (the arms never climb, so the graph's top is the trunk's) pulls no harder than an arm
        if (graph.MaxY - graph.RootY >= energy)
            weights[TreeDirections.Up] = MathF.Min(weights[TreeDirections.Up], 1f);
    }

    // Whether the arm from node (run cells out) is finished: every cell out to the arm's length grown, with its twig,
    // or blocked (another arm's twig, the terrain), so an arm that can never finish stops drawing pulses
    private static bool ArmComplete(in GrowthSignal signal, TreeTiers tiers, ulong key, int height, int side,
        int node, int run, int length)
    {
        var graph = signal.Graph;
        while (true)
        {
            var twig = tiers.TwigSide(key, height, side, run);
            if (twig >= 0 && CanGrow(in signal, node, twig))
                return false;
            if (run >= length)
                return true;
            var next = graph.ChildIn(node, side);
            if (next < 0)
                return !CanGrow(in signal, node, side);
            node = next;
            run++;
        }
    }

    // Whether a new node can still grow off node toward dir: no child there yet and the cell free
    private static bool CanGrow(in GrowthSignal signal, int node, int dir)
    {
        var graph = signal.Graph;
        if (graph.ChildIn(node, dir) >= 0)
            return false;
        ref readonly var n = ref graph[node];
        int x = n.X + TreeDirections.Dx[dir], y = n.Y + TreeDirections.Dy[dir], z = n.Z + TreeDirections.Dz[dir];
        return !graph.Occupies(x, y, z) && signal.Space.IsFree(x, y, z);
    }

    /// <inheritdoc />
    public int EnergyAfterTurn(in GrowthSignal signal, int chosenDir, int energy) => energy;
}
