using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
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

    // The height of the rig's own trunk, the middle of its crown over the foot, and how ragged the crown goes
    private const int RigTrunkBlocks = 6;
    private const float CrownMiddleBlocks = 7f;
    private const float ShedRaggedBlocks = 2.5f;

    /// <summary>The cells of the oak on (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), its lowest trunk
    /// cell, as it grows on level ground, without the roots under it. Its lowest
    /// <see cref="ForestEntConfig.TellBlocks"/> cells are full logs with no leaf beside them: what gives the ent away lies
    /// on them.</summary>
    public static List<TreeCell> Grow(int x, int y, int z)
    {
        var cells = new List<TreeCell>();
        foreach (var cell in Aged(x, y, z, 1f))
        {
            if (cell.Y >= y + ForestEntConfig.TellBlocks) cells.Add(cell);
            else if (BlockType.IsTreeWood(cell.Block))
                cells.Add(cell with { State = WoodState.WithThickness(cell.State, WoodState.FullCube) });
        }
        return cells;
    }

    /// <summary>The same oak younger, <paramref name="age"/> of the way (0..1) from a seedling to what
    /// <see cref="Grow"/> gives: the growth engine only ever adds to a tree, so one age grows into the next.</summary>
    public static IReadOnlyList<TreeCell> Aged(int x, int y, int z, float age)
    {
        var species = TreeSpeciesRegistry.Require(SpeciesName);
        var space = new VirtualTreeSpace((_, _) => y - 1);
        var steps = TreeGrower.MaturityStepsAt(species, x, y, z, Seed);
        var graph = TreeGrower.GrowSteps(species, x, y, z, space, Seed, (int)MathF.Round(steps * age), applyFeatures: false);
        return [.. TreeRasterizer.Rasterize(graph, species, space)];
    }

    /// <summary>What comes off the <paramref name="oak"/> on <paramref name="foot"/> as the ent wakes, the first to go first:
    /// its leaves and branches, roughly from the outside of the crown in. The trunk below the rig's own top is left out, as
    /// that is what the rig stands in for.</summary>
    public static List<TreeCell> ShedOrder(IEnumerable<TreeCell> oak, (int X, int Y, int Z) foot)
    {
        return [.. oak
            .Where(cell => cell.X != foot.X || cell.Z != foot.Z || cell.Y >= foot.Y + RigTrunkBlocks)
            .OrderByDescending(FromTheMiddle)];

        float FromTheMiddle(TreeCell cell)
        {
            var (dx, dy, dz) = (cell.X - foot.X, cell.Y - foot.Y - CrownMiddleBlocks, cell.Z - foot.Z);
            var ragged = (SplitMix64.Hash(cell.X * 31 + cell.Y, cell.Z, Seed) & 0xFF) / 255f;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz) + ragged * ShedRaggedBlocks;
        }
    }

    /// <summary>How many of <paramref name="count"/> blocks are off at <paramref name="stage"/> of
    /// <see cref="ForestEntConfig.ShedStages"/>.</summary>
    public static int ShedBy(int stage, int count) => count * stage / ForestEntConfig.ShedStages;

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
