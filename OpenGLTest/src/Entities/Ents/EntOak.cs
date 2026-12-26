using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Entities.Ents;

/// <summary>
/// The oak a sleeping <see cref="ForestEnt"/> passes for: a mature one grown by the forest's own growth engine, so it has
/// the trunk, the branches and the crown of its neighbors. Its shape is a function of the cell it stands on alone, which a
/// client knows as well as the server, so nothing of it goes over the wire. It is only ever drawn (<see cref="EntOakMesh"/>):
/// no cell of it is in the world. GL-free.
/// </summary>
public static class EntOak
{
    private const string SpeciesName = "oak";

    // Not the world's seed, which a client's worldgen is never set to
    private const int Seed = 0;

    /// <summary>The cells of the oak on (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), its lowest trunk
    /// cell, as it grows on level ground, without the roots under it. Its lowest
    /// <see cref="ForestEntConfig.TellBlocks"/> cells are full logs with no leaf beside them: what gives the ent away lies
    /// on them.</summary>
    public static List<TreeCell> Grow(int x, int y, int z)
    {
        var species = TreeSpeciesRegistry.Require(SpeciesName);
        var space = new VirtualTreeSpace((_, _) => y - 1);
        var steps = TreeGrower.MaturityStepsAt(species, x, y, z, Seed);
        var graph = TreeGrower.GrowSteps(species, x, y, z, space, Seed, steps, applyFeatures: false);

        var cells = new List<TreeCell>();
        foreach (var cell in TreeRasterizer.Rasterize(graph, species, space))
        {
            if (cell.Y >= y + ForestEntConfig.TellBlocks) cells.Add(cell);
            else if (cell.Block == species.WoodId)
                cells.Add(cell with { State = WoodState.WithThickness(cell.State, WoodState.FullCube) });
        }
        return cells;
    }

    /// <summary>What of <paramref name="oak"/> shows in the world: all its wood, and every leaf whose cell is free. A
    /// neighbor's crown or a player's block keeps its place, as it would against a growing tree.</summary>
    public static List<TreeCell> Standing(IReadOnlyList<TreeCell> oak, ChunkManager chunks)
    {
        var cells = new List<TreeCell>(oak.Count);
        foreach (var cell in oak)
            if (BlockType.IsTreeWood(cell.Block) || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)
                || id == BlockType.Air)
                cells.Add(cell);
        return cells;
    }

    /// <summary>Whether <paramref name="columns"/> has every chunk column the cells' mesh takes its foliage tint from; a
    /// client's arrive one by one.</summary>
    public static bool HasColumns(IReadOnlyList<TreeCell> cells, IColumnSource columns)
    {
        foreach (var cell in cells)
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
                if (!columns.IsReady((cell.X >> Chunk.SizeShift) + dx, (cell.Z >> Chunk.SizeShift) + dz))
                    return false;
        return true;
    }
}
