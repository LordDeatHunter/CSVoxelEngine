using System;

namespace VoxelEngine.WorldGen.Trees.Features;

/// <summary>
/// Root flares: wood blocks as thick as the root standing on the ground right beside a thick root, one per cardinal side that
/// wins its <see cref="WorldGenerationConfig.TreeRootFlareChance"/> draw, 1..depth blocks tall (a spruce's swollen
/// base). A flare grows only into cells the graph and the space leave free, its lowest block only over a cell the
/// space blocks (the ground), and a root thinner than <see cref="WorldGenerationConfig.TreeRootFlareMinRootPx"/> (a
/// young tree's) grows none. A flare takes the root's own thickness, so a parent is never thinner than its child. Flares are feature nodes, so never leaf tips, and the parent of a flare's first
/// block is the root, so the root carries them. Stateless: both draws are made for every side whatever the obstacles,
/// so the stream never depends on the surroundings.
/// </summary>
internal sealed class RootFlaresFeature : ITreeFeature
{
    /// <summary>The feature's <c>type</c> in a species' <c>features</c>.</summary>
    internal const string FeatureName = "root_flares";

    /// <inheritdoc />
    public string Name => FeatureName;

    /// <inheritdoc />
    public void Apply(TreeGraph graph, TreeSpecies species, ITreeSpace space, int depth, SplitMix64 rng)
    {
        // Copy before any AddChild: the node reference is invalidated by a reallocation.
        float rootPx = graph[TreeGraph.Root].ThicknessPx;
        float rootPipe = graph[TreeGraph.Root].PipePx;
        int x0 = graph.RootX, y0 = graph.RootY, z0 = graph.RootZ;
        bool thick = rootPx >= WorldGenerationConfig.TreeRootFlareMinRootPx;
        float flarePx = Math.Min(rootPx, WoodState.PixelsPerBlock);
        // Neither the pipe nor the thickness ever exceeds the root's (parent at least child)
        float flarePipe = Math.Min(rootPipe, flarePx);

        for (int dir = 0; dir < TreeDirections.Up; dir++)
        {
            bool grows = rng.NextFloat() < WorldGenerationConfig.TreeRootFlareChance;
            int height = rng.NextInt(1, depth + 1);
            if (!thick || !grows)
                continue;

            int x = x0 + TreeDirections.Dx[dir], z = z0 + TreeDirections.Dz[dir];
            if (space.IsFree(x, y0 - 1, z))
                continue;
            int parent = TreeGraph.Root;
            int step = dir;
            for (int k = 0; k < height; k++)
            {
                int y = y0 + k;
                if (graph.Occupies(x, y, z) || !space.IsFree(x, y, z))
                    break;
                parent = graph.AddChild(parent, step, flarePx, feature: true);
                graph.SetThickness(parent, flarePipe, flarePx);
                step = TreeDirections.Up;
            }
        }
    }
}
