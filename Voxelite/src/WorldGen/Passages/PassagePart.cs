namespace VoxelEngine.WorldGen.Passages;

/// <summary>What a passage makes of one column.</summary>
internal enum PassagePart : byte
{
    /// <summary>Off the passage: left as it is.</summary>
    None,

    /// <summary>Whole rock beside the opening, kept shut to the caves.</summary>
    Wall,

    /// <summary>A cutting in front of a mouth: the ground is taken down to <see cref="PassageCell.Floor"/>.</summary>
    Open,

    /// <summary>The way under the rock: open from over <see cref="PassageCell.Floor"/> up to <see cref="PassageCell.Top"/>.</summary>
    Roofed,
}
