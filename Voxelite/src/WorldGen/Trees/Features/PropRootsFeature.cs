using System.Collections.Generic;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Trees.Features;

/// <summary>
/// Grows a mangrove's prop roots: arching roots that leave the trunk a little over its root and stand it on the ground
/// around it, through water a wading species overgrows. Each cardinal side wins one with
/// <see cref="WorldGenerationConfig.TreePropRootChance"/>; it leaves the trunk-chain node
/// 1..<see cref="WorldGenerationConfig.TreePropRootMaxStart"/> over the root, arches out
/// 1..<see cref="WorldGenerationConfig.TreePropRootMaxReach"/> blocks (a step out, a step down, a step out, ...) and
/// then drops straight to the ground. The whole path is planned first and only kept when it ends on ground (the cell
/// under its last cell is neither free nor the tree's own) within the feature's depth of drops, so a root never
/// hangs in the air or the water: a side whose path is blocked or never lands grows nothing. Roots are feature nodes
/// (never leaf tips), <see cref="WorldGenerationConfig.TreePropRootPx"/> wide but never wider than the trunk where they
/// leave it, nor as thin as the species' leaf tips. Stateless: every side's draws are made whatever the obstacles, so the stream never depends on the
/// surroundings.
/// </summary>
internal sealed class PropRootsFeature : ITreeFeature
{
    /// <inheritdoc />
    public string Name => "prop_roots";

    /// <inheritdoc />
    public void Apply(TreeGraph graph, TreeSpecies species, ITreeSpace space, int depth, SplitMix64 rng)
    {
        var chain = new List<int>();
        TreeRasterizer.TrunkChain(graph, species, chain);
        var path = new List<int>();

        for (var dir = 0; dir < TreeDirections.Count; dir++)
        {
            if (!TreeDirections.IsSide(dir))
                continue;
            var grows = rng.NextFloat() < WorldGenerationConfig.TreePropRootChance;
            var start = rng.NextInt(1, WorldGenerationConfig.TreePropRootMaxStart + 1);
            var reach = rng.NextInt(1, WorldGenerationConfig.TreePropRootMaxReach + 1);
            if (!grows || start >= chain.Count)
                continue;
            var from = chain[start];
            if (!Plan(graph, space, from, dir, reach, depth, path))
                continue;

            // Copy before any AddChild: the node reference is invalidated by a reallocation.
            // Never as thin as a tip: the world reads any childless wood that thin as a live tip (TipHydration)
            var px = System.Math.Max(System.Math.Min(graph[from].ThicknessPx, WorldGenerationConfig.TreePropRootPx),
                species.TipMaxPx + 1);
            var pipe = System.Math.Min(graph[from].PipePx, px);
            var parent = from;
            foreach (var step in path)
            {
                parent = graph.AddChild(parent, step, px, feature: true);
                graph.SetThickness(parent, pipe, px);
            }
        }
    }

    /// <summary>
    /// Plans one root from node <paramref name="from"/> into <paramref name="path"/> (its step directions): out along
    /// <paramref name="side"/> <paramref name="reach"/> times, each step after the first preceded by a drop, then
    /// straight down until the cell under the last one is ground, with at most <paramref name="depth"/> drops in all.
    /// False when a cell is taken or the root never lands.
    /// </summary>
    private static bool Plan(TreeGraph graph, ITreeSpace space, int from, int side, int reach, int depth,
        List<int> path)
    {
        path.Clear();
        int x = graph[from].X, y = graph[from].Y, z = graph[from].Z;
        var drops = 0;
        for (var k = 0; k < reach; k++)
        {
            if (k > 0)
            {
                if (!TryStep(graph, space, ref x, ref y, ref z, TreeDirections.Down, path)) return false;
                drops++;
                if (OnGround(graph, space, x, y, z)) return true;
            }
            if (!TryStep(graph, space, ref x, ref y, ref z, side, path)) return false;
            if (OnGround(graph, space, x, y, z)) return true;
        }

        while (drops < depth)
        {
            if (!TryStep(graph, space, ref x, ref y, ref z, TreeDirections.Down, path)) return false;
            drops++;
            if (OnGround(graph, space, x, y, z)) return true;
        }
        return false;
    }

    // One planned step into a free cell the tree does not hold yet
    private static bool TryStep(TreeGraph graph, ITreeSpace space, ref int x, ref int y, ref int z, int dir,
        List<int> path)
    {
        int nx = x + TreeDirections.Dx[dir], ny = y + TreeDirections.Dy[dir], nz = z + TreeDirections.Dz[dir];
        if (graph.Occupies(nx, ny, nz) || !space.IsFree(nx, ny, nz)) return false;
        path.Add(dir);
        x = nx;
        y = ny;
        z = nz;
        return true;
    }

    // Whether the cell under (x, y, z) is ground: neither free nor held by this tree
    private static bool OnGround(TreeGraph graph, ITreeSpace space, int x, int y, int z) =>
        !graph.Occupies(x, y - 1, z) && !space.IsFree(x, y - 1, z);
}
