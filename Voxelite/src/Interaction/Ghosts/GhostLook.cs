namespace VoxelEngine.Interaction.Ghosts;

/// <summary>How one cell of a shown build is drawn.</summary>
public enum GhostLook
{
    /// <summary>Not at all: the real block stands there.</summary>
    None,
    /// <summary>As the edges of its cell.</summary>
    Outline,
    /// <summary>As the block it wants, translucent.</summary>
    Block,
}
