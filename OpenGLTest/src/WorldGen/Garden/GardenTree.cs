using System;
using System.Collections.Generic;
using System.Diagnostics;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// The one giant old tree on a garden's hill, an <c>ancient_oak</c> grown like any other tree
/// (<see cref="TreeGrower"/>) in the open air over the hill, with amber bellflowers hung under its leaves. Its wood and
/// leaves are ordinary: it can be felled, and the dungeon's locked shell under it stays. Immutable once grown.
/// </summary>
internal sealed class GardenTree
{
    private const ulong FlowerSalt = 0x47464CUL;

    private readonly Dictionary<(int X, int Y, int Z), int> _cells;

    private GardenTree(Dictionary<(int X, int Y, int Z), int> cells, int minY, int maxY)
    {
        _cells = cells;
        MinY = minY;
        MaxY = maxY;
    }

    /// <summary>The lowest and the highest row the tree writes.</summary>
    internal int MinY { get; }
    internal int MaxY { get; }

    /// <summary>Whether the tree writes the world cell, and what (a packed <see cref="StructureCell"/>).</summary>
    internal bool TryGetCell(int x, int y, int z, out int cell) => _cells.TryGetValue((x, y, z), out cell);

    /// <summary>Grows the tree of <paramref name="site"/>: a pure function of the site and the seed.</summary>
    internal static GardenTree Grow(GardenSite site)
    {
        var start = Stopwatch.GetTimestamp();
        var species = GardenPalette.Tree;
        var space = new Space(site);
        var rootY = GardenShape.TopAt(site, site.CenterX, site.CenterZ) + 1;
        var graph = TreeGrower.GrowToMaturity(species, site.CenterX, rootY, site.CenterZ, space);
        var grown = TreeRasterizer.Rasterize(graph, species, space, out var woodCount);

        var cells = new Dictionary<(int X, int Y, int Z), int>();
        int minY = int.MaxValue, maxY = int.MinValue;
        foreach (var cell in grown)
        {
            // Wood comes first and wins over a leaf in its cell
            cells.TryAdd((cell.X, cell.Y, cell.Z), StructureCell.Pack(cell.Block, cell.State));
            minY = Math.Min(minY, cell.Y);
            maxY = Math.Max(maxY, cell.Y);
        }

        for (var i = woodCount; i < grown.Count; i++)
        {
            int x = grown[i].X, y = grown[i].Y - 1, z = grown[i].Z;
            if (!space.IsFree(x, y, z) || cells.ContainsKey((x, y, z))) continue;
            var hash = SplitMix64.Mix(SplitMix64.Hash(x, z, y) ^ FlowerSalt ^ site.Hash);
            if (SplitMix64.Unit(hash, 0) < GardenConfig.TreeFlowerChance) cells.Add((x, y, z), GardenPalette.Bellflower);
        }
        WorldgenStats.AddGrow(Stopwatch.GetTimestamp() - start);
        return new GardenTree(cells, Math.Min(minY, rootY) - 1, maxY);
    }

    // The open air over the garden's own hill, within the reach and the rows the tree is allowed
    private sealed class Space(GardenSite site) : ITreeSpace
    {
        private readonly Dictionary<(int X, int Z), int> _tops = [];

        public bool IsFree(int x, int y, int z)
        {
            if (y > site.TopY || Math.Abs(x - site.CenterX) > GardenConfig.TreeReach
                              || Math.Abs(z - site.CenterZ) > GardenConfig.TreeReach)
                return false;
            if (!_tops.TryGetValue((x, z), out var top)) _tops[(x, z)] = top = GardenShape.TopAt(site, x, z);
            return y > top;
        }
    }
}
