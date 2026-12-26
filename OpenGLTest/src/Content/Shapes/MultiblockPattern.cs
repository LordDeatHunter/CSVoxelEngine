using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// How a multiblock is built, read off its anchor block (the block JSON's <c>multiblock</c> object, which the converter
/// builds by too): what goes into every cell of its volume and how many of each block that takes. Cells are named the way
/// a builder in front of it sees them: steps to the right, up, and back from the front bottom left corner. The wiki's
/// structure page derives the same layers from the same JSON. GL-free.
/// </summary>
public sealed class MultiblockPattern
{
    /// <summary>One cell: the block it takes, and whether it may be left empty instead (the inside of a shell).</summary>
    public readonly record struct Cell(ushort Id, bool Optional);

    /// <summary>One block of the build: how many the structure needs, and how many more it has room for inside.</summary>
    public readonly record struct Material(ushort Id, int Required, int Optional);

    private MultiblockPattern(BlockType anchor)
    {
        Anchor = anchor;
        Materials = Offsets().Select(o => CellAt(o.Right, o.Up, o.Back)).GroupBy(cell => cell.Id)
            .Select(cells => new Material(cells.Key, cells.Count(c => !c.Optional), cells.Count(c => c.Optional))).ToList();
    }

    /// <summary>The pattern of a multiblock's anchor block; null for any other block.</summary>
    public static MultiblockPattern? Of(BlockType? block) =>
        block is { Renderer: BlockRenderer.Multiblock, MultiblockSourceId: not 0 } ? new MultiblockPattern(block) : null;

    /// <summary>The structure's anchor block, whose name and texts are the structure's.</summary>
    public BlockType Anchor { get; }

    /// <summary>Cells along every edge, which is also how many layers there are.</summary>
    public int Size => Anchor.MultiblockSize;

    /// <summary>What the structure takes, one entry per block.</summary>
    public IReadOnlyList<Material> Materials { get; }

    /// <summary>What goes into the cell that many steps right, up and back from the front bottom left corner.</summary>
    public Cell CellAt(int right, int up, int back) =>
        new(Anchor.MultiblockSourceId, Multiblock.IsInterior(right, up, back, Size));

    /// <summary>Every cell's steps, a layer at a time from the ground up.</summary>
    public IEnumerable<(int Right, int Up, int Back)> Offsets()
    {
        for (var up = 0; up < Size; up++)
        for (var back = 0; back < Size; back++)
        for (var right = 0; right < Size; right++)
            yield return (right, up, back);
    }
}
