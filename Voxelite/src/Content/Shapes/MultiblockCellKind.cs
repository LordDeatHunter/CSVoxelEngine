namespace VoxelEngine.Content.Shapes;

/// <summary>What a multiblock's pattern says about one cell of its volume.</summary>
public enum MultiblockCellKind : byte
{
    /// <summary>No part of the structure: whatever stands there is left alone.</summary>
    Outside,

    /// <summary>No part of the structure either, but it has to be air for the structure to form.</summary>
    Empty,

    /// <summary>A block of the structure.</summary>
    Block,

    /// <summary>A cell inside a cube that no face touches: it may be built of the block or left empty, becomes part of
    /// the structure either way, and a revert leaves it empty.</summary>
    Inside,
}
