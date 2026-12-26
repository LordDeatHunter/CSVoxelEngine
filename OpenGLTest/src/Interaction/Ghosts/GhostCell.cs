namespace VoxelEngine.Interaction.Ghosts;

/// <summary>How one cell of a shown build stands in the world.</summary>
public enum GhostCell
{
    /// <summary>Nothing solid is there yet.</summary>
    Missing,
    /// <summary>It holds what the build wants (or may stay empty and is).</summary>
    Done,
    /// <summary>Another block is in the way.</summary>
    Wrong,
}
