using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Lod;

/// <summary>Collects whole compact trees, source-owned tiles, and finite tile Y bounds.</summary>
internal sealed class LodTreeProxyEmitter
{
    private readonly LodLevelSpec _spec;
    private readonly IWorldSource _source;
    private readonly bool[] _supplied;
    private readonly Func<int, int, LodTreeAnchor.HeightColumn> _anchorColumnAt;
    private readonly int _x0, _z0, _baseCx, _baseCz, _prefetchSpan, _ownedSpan;
    private readonly ulong[] _generated;
    private readonly int[] _yMin, _yMax;
    private readonly LodTreeMaterialTable _materials = new();
    private readonly List<LodTreeInstance> _instances = [];
    private Dictionary<(int X, int Z), bool>? _outsideSupply;

    internal LodTreeProxyEmitter(LodLevelSpec spec, IWorldSource source, bool[] supplied,
        Func<int, int, LodTreeAnchor.HeightColumn> anchorColumnAt,
        int baseFineX, int baseFineZ, int baseChunkX, int baseChunkZ,
        int chunkSpan, int regionChunkX, int regionChunkZ, int regionChunkSpan)
    {
        _spec = spec; _source = source; _supplied = supplied; _anchorColumnAt = anchorColumnAt;
        _x0 = baseFineX; _z0 = baseFineZ; _baseCx = baseChunkX; _baseCz = baseChunkZ;
        _prefetchSpan = chunkSpan; _ownedSpan = regionChunkSpan;
        _yMin = new int[_ownedSpan * _ownedSpan];
        _yMax = new int[_yMin.Length];
        _generated = new ulong[(_yMin.Length + 63) / 64];
        Array.Fill(_yMin, int.MaxValue);
        Array.Fill(_yMax, int.MinValue);
        for (var x = 0; x < _ownedSpan; x++)
        for (var z = 0; z < _ownedSpan; z++)
        {
            var c = x * _ownedSpan + z;
            if (!supplied[(x + 1) * chunkSpan + z + 1])
                _generated[c >> 6] |= 1UL << (c & 63);
        }
    }

    internal LodTreeBuild Build(ReadOnlySpan<Vector3> grass, ReadOnlySpan<Vector3> foliage,
        out int minY, out int maxY)
    {
        minY = int.MaxValue; maxY = int.MinValue;
        if (LodProxyOwnership.HasGeneratedOwnedColumn(_supplied, _prefetchSpan, _ownedSpan))
        {
            var reach = _spec.ProxyCanopy ? TreeGenerator.ProxyReach : TreeGenerator.ReachHorizontal;
            if (TreeCanopy.HasAdded)
            {
                for (var i = 0; i < _spec.Cells; i++)
                for (var j = 0; j < _spec.Cells; j++)
                {
                    var bx = _x0 + i * _spec.CellSize;
                    var bz = _z0 + j * _spec.CellSize;
                    var top = int.MinValue;
                    var bottom = int.MaxValue;
                    var hasWood = false;
                    var block = BlockType.Air;
                    for (var dx = 0; dx < _spec.CellSize; dx++)
                    for (var dz = 0; dz < _spec.CellSize; dz++)
                    {
                        if (!TreeCanopy.TryGetAdded(bx + dx, bz + dz, out var y, out var runBottom, out var wood, out var id))
                            continue;
                        if (y > top) { top = y; block = id; }
                        if (!wood) continue;
                        hasWood = true;
                        bottom = Math.Min(bottom, runBottom);
                    }
                    if (top != int.MinValue) AddGrown(bx, bz, top, bottom, hasWood, block);
                }
            }
            AddSkyIslands();
            if (_spec.ProxyCanopy)
            {
                var roots = new List<LodTreeProxy>();
                LodProxyOwnership.CollectFarCached(_supplied, _prefetchSpan, _ownedSpan,
                    _x0, _z0, _spec.RegionBlocks, reach, RootSupplied,
                    LodFarRootCache.Natural.ReadColumn, roots);
                foreach (var root in roots) TryAddNatural(root);
            }
            else
            {
                for (var cx = TreeGenerator.CellOf(_x0 - reach);
                     cx <= TreeGenerator.CellOf(_x0 + _spec.RegionBlocks - 1 + reach); cx++)
                for (var cz = TreeGenerator.CellOf(_z0 - reach);
                     cz <= TreeGenerator.CellOf(_z0 + _spec.RegionBlocks - 1 + reach); cz++)
                foreach (var shape in TreeBatches.BatchOf(cx, cz).Trees)
                    if (shape.Species.HasLeaves && !RootSupplied(shape.X, shape.Z))
                        TryAddNatural(LodTreeProxy.FromGrown(shape));
            }
        }
        foreach (var instance in _instances)
        { minY = Math.Min(minY, instance.BaseY); maxY = Math.Max(maxY, instance.CrownTop); }
        var side = _ownedSpan + 1;
        var tint = _instances.Count == 0 ? null : new LodTreeTintLattice(_ownedSpan,
            grass[..(side * side)], foliage[..(side * side)]);
        return new LodTreeBuild([.. _instances], [.. _materials.Materials], tint,
            _generated, _yMin, _yMax);
    }

    // The sky islands over the region: each coarse cell of an island column is a stack of boxes, one per layer the column
    // is built of (its biome's core, soil and top block), with a lake island's water over its basin.
    // A render approximation like the trees: worldgen alone, the full-detail chunks cover it once they draw.
    private void AddSkyIslands()
    {
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(_x0, _z0, _x0 + _spec.RegionBlocks - 1, _z0 + _spec.RegionBlocks - 1, islands);
        if (islands.Count == 0) return;

        var size = _spec.CellSize;
        for (var i = 0; i < _spec.Cells; i++)
        for (var j = 0; j < _spec.Cells; j++)
        {
            var bx = _x0 + i * size;
            var bz = _z0 + j * size;
            var x = bx + size / 2;
            var z = bz + size / 2;
            if (RootSupplied(x, z)) continue;
            foreach (var island in islands)
            {
                var dx = x - island.CenterX;
                var dz = z - island.CenterZ;
                if (dx * dx + dz * dz >= island.Radius * island.Radius) continue;
                if (!SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top, out var water)) continue;

                // The column's own layers (SkyIslandPalette.BlockAt): core, soil, the top cell, and a lake's water over it
                var palette = SkyBiomes.Palette(SkyBiomes.OfColumn(island, x, z));
                var soil = Math.Max(bottom, top - palette.SoilDepth);
                AddIslandLayer(bx, bz, bottom, soil, palette.Core, palette.Core);
                AddIslandLayer(bx, bz, soil, top, palette.Core, palette.Soil);
                AddIslandLayer(bx, bz, top, top + 1, palette.Core, palette.Top);
                AddIslandLayer(bx, bz, top + 1, water + 1, palette.Core, TerrainGenerator.SeaBlock);
            }
        }
    }

    // One layer [from, to) of a sky island cell: a column box wearing that layer's block
    private void AddIslandLayer(int bx, int bz, int from, int to, ushort core, ushort block)
    {
        if (to <= from) return;
        TryAdd(new LodTreeProxy(bx, bz, from, from, to, bx, bx + _spec.CellSize, bz, bz + _spec.CellSize, 1,
            core, block, LodCrownProfile.Column), false);
    }

    // A grown tree's coarse cell: a trunk from its run's bottom when the run holds wood, wearing a two-block leaf cap
    // when its top is a leaf; else the cap alone
    private void AddGrown(int bx, int bz, int top, int bottom, bool hasWood, ushort block)
    {
        var size = _spec.CellSize;
        var leafTop = TreeGenerator.IsLeaf(block);
        if (hasWood && bottom < top && TreeSpeciesRegistry.ForBlock(block) is { } species)
        {
            TryAdd(new LodTreeProxy(bx + size / 2, bz + size / 2, bottom, leafTop ? top - 1 : top + 1, top + 1,
                bx, bx + size, bz, bz + size, size, species.WoodId, leafTop ? block : (ushort)0,
                LodCrownProfile.Column), false);
            return;
        }
        if (leafTop)
            TryAdd(new LodTreeProxy(bx, bz, top - 1, top - 1, top + 1,
                bx, bx + size, bz, bz + size, 1, 0, block, LodCrownProfile.Column), true);
    }

    private bool RootSupplied(int x, int z)
    {
        var cx = x >> Chunk.SizeShift; var cz = z >> Chunk.SizeShift;
        var pi = cx - _baseCx; var pj = cz - _baseCz;
        if ((uint)pi < (uint)_prefetchSpan && (uint)pj < (uint)_prefetchSpan)
            return _supplied[pi * _prefetchSpan + pj];
        _outsideSupply ??= new Dictionary<(int X, int Z), bool>();
        if (_outsideSupply.TryGetValue((cx, cz), out var supplied)) return supplied;
        supplied = _source.Supplies(cx, cz);
        _outsideSupply.Add((cx, cz), supplied);
        return supplied;
    }

    private bool Intersects(LodProxyBox box) => box.HasVolume &&
        box.MaxX > _x0 && box.MinX < _x0 + _spec.RegionBlocks &&
        box.MaxZ > _z0 && box.MinZ < _z0 + _spec.RegionBlocks;

    private void TryAddNatural(LodTreeProxy tree)
    {
        if (!Intersects(tree.Trunk()) && (!tree.HasCrown || !Intersects(tree.Crown()))) return;
        if (TreeCanopy.AnyDisturbed(tree.MinX, tree.MinZ, tree.MaxX, tree.MaxZ)) return;
        tree = tree with { BaseY = LodTreeAnchor.ClampToRoot(tree.BaseY,
            LodTreeAnchor.ForRoot(tree.RootX, tree.RootZ, _anchorColumnAt)) };
        TryAdd(tree, false);
    }

    private void TryAdd(LodTreeProxy tree, bool added)
    {
        if (!Intersects(tree.Trunk()) && (!tree.HasCrown || !Intersects(tree.Crown()))) return;
        var wood = LodTreeInstance.NoMaterial;
        var leaf = LodTreeInstance.NoMaterial;
        if (!added)
        {
            if (tree.WoodId >= BlockType.ById.Length || BlockType.ById[tree.WoodId] is not { } woodBlock ||
                !LodTreeMaterial.TryFromBlock(woodBlock, out var woodMaterial)) return;
            wood = _materials.Add(tree.WoodId, woodMaterial);
        }
        if (tree.HasCrown)
        {
            if (tree.LeavesId >= BlockType.ById.Length || BlockType.ById[tree.LeavesId] is not { } leafBlock ||
                !LodTreeMaterial.TryFromBlock(leafBlock, out var leafMaterial)) return;
            leaf = _materials.Add(tree.LeavesId, leafMaterial);
        }
        if (!LodTreeInstance.TryCreate(tree, wood, leaf, _materials.Count, added, out var instance) ||
            !instance.TryRegionProxy(_x0, _z0, out _))
            throw new InvalidOperationException("Admitted tree exceeds the compact LOD contract.");
        _instances.Add(instance);
        // A sky box's interval is derived apart from the ground trees' (LodTreeBuild.SkyRanges)
        if (instance.IsSky) return;
        if (!added) Mark(tree.Trunk());
        if (tree.HasCrown)
        {
            Mark(tree.Crown());
            if (tree.Profile != LodCrownProfile.Column) Mark(tree.Cap());
        }
    }

    private void Mark(LodProxyBox box)
    {
        if (!Intersects(box)) return;
        var x0 = Math.Clamp((int)MathF.Floor(box.MinX - _x0) >> Chunk.SizeShift, 0, _ownedSpan - 1);
        var x1 = Math.Clamp(((int)MathF.Ceiling(box.MaxX - _x0) - 1) >> Chunk.SizeShift, 0, _ownedSpan - 1);
        var z0 = Math.Clamp((int)MathF.Floor(box.MinZ - _z0) >> Chunk.SizeShift, 0, _ownedSpan - 1);
        var z1 = Math.Clamp(((int)MathF.Ceiling(box.MaxZ - _z0) - 1) >> Chunk.SizeShift, 0, _ownedSpan - 1);
        for (var x = x0; x <= x1; x++)
        for (var z = z0; z <= z1; z++)
        {
            var c = x * _ownedSpan + z;
            if ((_generated[c >> 6] & (1UL << (c & 63))) == 0) continue;
            _yMin[c] = Math.Min(_yMin[c], (int)MathF.Floor(box.MinY));
            _yMax[c] = Math.Max(_yMax[c], (int)MathF.Ceiling(box.MaxY));
        }
    }
}
