using System;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// The magic stalk's growth: one straight trunk that climbs to the species' ceiling
/// (<see cref="TreeSpecies.CeilingFor"/>), and short straight shoots off it in a slow spiral. From the species'
/// <c>lowestBranchHeight</c> every <see cref="ShootSpacing"/> trunk cells may hold one shoot, on the side
/// <see cref="ShootSide"/> turns a quarter further each time. A shoot runs straight out and is done once it reaches
/// <see cref="ShootReach"/>: past the trunk's current wide-trunk radius at its root, plus one more block for every
/// <see cref="ShootGrowthHeight"/> of trunk standing over it, up to <see cref="MaxShootExtra"/>. So a thickening trunk
/// and a taller stalk both reopen the shoots under them, every fed pulse has somewhere to go, and through the pipe model
/// every new shoot cell thickens the trunk below it: the more the stalk is fed, the wider it grows. Once the trunk has
/// reached its ceiling the trunk stops pulling pulses up and they go into the shoots. Stateless.
/// </summary>
internal sealed class StalkGrowthLogic : IGrowthLogic
{
    /// <summary>Trunk cells between two shoots.</summary>
    internal const int ShootSpacing = 3;

    /// <summary>Trunk height over a shoot that lengthens it by one block.</summary>
    internal const int ShootGrowthHeight = 40;

    /// <summary>The most blocks a shoot reaches past the trunk's radius.</summary>
    internal const int MaxShootExtra = 4;

    // The four sides in turning order: north (-Z), east (+X), south (+Z), west (-X), as TreeDirections indices
    private static readonly int[] Spiral = [0, 3, 1, 2];

    /// <inheritdoc />
    public string Name => "stalk";

    /// <inheritdoc />
    public int TreeEnergy(TreeSpecies species, SplitMix64 rng) => species.SignalEnergy;

    /// <inheritdoc />
    public void AdjustWeights(in GrowthSignal signal, Span<float> weights)
    {
        if (!signal.IsInTrunk)
        {
            // A shoot runs straight out until it reaches its length
            var open = signal.Graph[signal.Node].Parent >= 0
                       && Reach(signal.Graph, signal.Node) < ShootReach(signal.Graph, signal.Species, ShootRoot(signal.Graph, signal.Node));
            weights.Clear();
            if (open) weights[signal.IncomingDir] = 1f;
            return;
        }

        for (var dir = 0; dir < TreeDirections.Up; dir++)
            weights[dir] = 0f;

        // A topped-out trunk stops pulling pulses up, so they reach the shoots
        var graph = signal.Graph;
        if (graph.MaxY >= signal.Species.CeilingFor(graph.RootY))
            weights[TreeDirections.Up] = 1f;

        var lowest = signal.Species.LowestBranchHeight;
        if (signal.Height < lowest || (signal.Height - lowest) % ShootSpacing != 0) return;
        var side = ShootSide(signal.Height, lowest);
        var child = graph.ChildIn(signal.Node, side);
        if (child < 0 || Reach(graph, ShootTip(graph, child)) < ShootReach(graph, signal.Species, signal.Node))
            weights[side] = child < 0 ? 1.5f : 2f;
    }

    /// <inheritdoc />
    public int EnergyAfterTurn(in GrowthSignal signal, int chosenDir, int energy) => energy;

    /// <summary>The side the shoot at <paramref name="height"/> over the root grows on.</summary>
    internal static int ShootSide(int height, int lowest) => Spiral[(height - lowest) / ShootSpacing % Spiral.Length];

    /// <summary>How far (in blocks from the trunk's column) the shoot off trunk node <paramref name="trunkNode"/> may
    /// reach: one past the trunk's wide-trunk radius there, plus a block per <see cref="ShootGrowthHeight"/> of trunk
    /// over it.</summary>
    internal static int ShootReach(TreeGraph graph, TreeSpecies species, int trunkNode)
    {
        ref readonly var node = ref graph[trunkNode];
        var over = graph.MaxY - node.Y;
        return TreeRasterizer.BlockRadius(node.ThicknessPx) + 1 + Math.Min(MaxShootExtra, over / ShootGrowthHeight);
    }

    // Horizontal blocks from the trunk's column
    private static int Reach(TreeGraph graph, int node) =>
        Math.Abs(graph[node].X - graph.RootX) + Math.Abs(graph[node].Z - graph.RootZ);

    // The trunk node a shoot node grows off
    private static int ShootRoot(TreeGraph graph, int node)
    {
        while (graph[node].X != graph.RootX || graph[node].Z != graph.RootZ) node = graph[node].Parent;
        return node;
    }

    // The outermost node of the straight shoot starting at node
    private static int ShootTip(TreeGraph graph, int node)
    {
        var dir = graph[node].ParentDir;
        for (var next = graph.ChildIn(node, Opposite(dir)); next >= 0; next = graph.ChildIn(node, Opposite(dir))) node = next;
        return node;
    }

    private static int Opposite(int dir) => TreeDirections.Opposite(dir);
}
