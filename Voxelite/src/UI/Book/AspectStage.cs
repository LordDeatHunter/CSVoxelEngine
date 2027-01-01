namespace VoxelEngine.UI.Book;

/// <summary>How far a player's study of one aspect has come, as the Codex Arcana's aspect page shows it.</summary>
public enum AspectStage
{
    /// <summary>Nothing that carries it was studied: the page gives a hint only.</summary>
    Unknown,
    /// <summary>Something that carries it was studied, not enough to know it.</summary>
    InProgress,
    Learned,
}
