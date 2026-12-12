using System;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// Tiered growth (a spruce), driven by the species' <see cref="TreeSpecies.Tiers"/>: a straight trunk that forks only
/// at irregularly spaced tier heights, each tier throwing a hashed set of sides out as short level arms. An arm runs
/// straight out to its <see cref="TreeTiers.ArmLength"/> (longest at the lowest tier, shrinking with the height to
/// nothing under the bare spike top, so the tree comes out a ragged cone), a long arm's last cell droops one block
/// (<see cref="TreeTiers.Droops"/>), and any arm cell may sprout a one-block twig square to it, so the tips that wear
/// the leaf clusters sit along the arm as well as at its end. Every choice is a pure hash of the tree's key
/// (<see cref="TreeTiers.KeyOf"/>), never a random draw, so every pulse agrees on the tiers and a tree rebuilt from the
/// world keeps them.
/// <para>
/// The tree's energy is read off the signal: one step costs one energy and a turn costs nothing extra, so a signal at
/// height <c>h</c> on the trunk holds <c>E - h</c>, and one <c>run</c> cells out along an arm <c>E - h - run</c>. A
/// finished arm closes (weight 0), and once the trunk has reached its full height its pull drops to that of an arm, so
/// the pulses go into the unfinished arms instead of dying at the top. The droop is the one step down any growth logic
/// takes (<see cref="MayDescend"/>); it is only taken over <see cref="TreeGraph.FeatureLevels"/>, so a tree rebuilt
/// from the world never reads a drooped tip as a feature. Otherwise only lowers or zeroes the grower's weights, so the
/// sides under <c>lowestBranchHeight</c> stay closed. Stateless.
/// </para>
/// </summary>
internal sealed class TieredGrowthLogic : IGrowthLogic
{
    /// <inheritdoc />
    public string Name => "tiered";

    /// <inheritdoc />
    public bool MayDescend => true;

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
            // A twig or a drooped tip is one block long
            weights.Clear();
            return;
        }

        // An arm cell: straight on until the arm's length (the last step down when it droops), plus its twig
        var side = signal.IncomingDir;
        var run = Math.Abs(signal.NodeX - graph.RootX) + Math.Abs(signal.NodeZ - graph.RootZ);
        var height = signal.Height;
        var energy = signal.Energy + run + height;
        var key = TreeTiers.KeyOf(graph.RootX, graph.RootY, graph.RootZ, energy);
        var length = tiers.ArmLength(key, energy, signal.Species.LowestBranchHeight, height, side);
        var droops = Droops(signal.Species, tiers, height, length);
        var step = droops && run == length - 1 ? TreeDirections.Down : side;

        var outward = weights[side];
        var twig = tiers.TwigSide(key, height, side, run);
        var twigWeight = twig >= 0 ? weights[twig] : 0f;
        weights.Clear();

        var next = graph.ChildIn(signal.Node, step);
        if (run < length && (next < 0 || !ArmComplete(in signal, tiers, key, height, side, next, run + 1, length, droops)))
            weights[step] = step == side ? outward : 1f;
        if (twig >= 0 && graph.ChildIn(signal.Node, twig) < 0)
            weights[twig] = twigWeight;
    }

    // The trunk forks only at a tier, toward the tier's sides with an arm, and stops pulling once it stands at full
    // height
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
            var length = (mask & (1 << side)) == 0 ? 0 : tiers.ArmLength(key, energy, lowest, height, side);
            if (length == 0)
            {
                weights[side] = 0f;
                continue;
            }
            var arm = graph.ChildIn(signal.Node, side);
            var droops = Droops(signal.Species, tiers, height, length);
            if (arm >= 0 && ArmComplete(in signal, tiers, key, height, side, arm, 1, length, droops))
                weights[side] = 0f;
        }

        // A trunk at full height (the arms never climb, so the graph's top is the trunk's) pulls no harder than an arm
        if (graph.MaxY - graph.RootY >= energy)
            weights[TreeDirections.Up] = MathF.Min(weights[TreeDirections.Up], 1f);
    }

    // Whether the arm of the tier at height droops: a long enough arm, and its drooped tip above the levels a tree
    // rebuilt from the world reads as features
    private static bool Droops(TreeSpecies species, TreeTiers tiers, int height, int length) =>
        tiers.Droops(length) && height - 1 >= TreeGraph.FeatureLevels(species);

    // Whether the arm from node (run cells out) is finished: every cell out to the arm's length grown, with its twig,
    // or blocked (another arm's twig, the terrain), so an arm that can never finish stops drawing pulses. A drooped
    // tip grows no twig.
    private static bool ArmComplete(in GrowthSignal signal, TreeTiers tiers, ulong key, int height, int side,
        int node, int run, int length, bool droops)
    {
        var graph = signal.Graph;
        while (true)
        {
            var twig = droops && run == length ? -1 : tiers.TwigSide(key, height, side, run);
            if (twig >= 0 && CanGrow(in signal, node, twig))
                return false;
            if (run >= length)
                return true;
            var step = droops && run == length - 1 ? TreeDirections.Down : side;
            var next = graph.ChildIn(node, step);
            if (next < 0)
                return !CanGrow(in signal, node, step);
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
