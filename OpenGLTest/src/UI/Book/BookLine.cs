namespace VoxelEngine.UI.Book;

/// <summary>One line (wrapped by the renderer) of a Codex Arcana menu page.</summary>
public readonly record struct BookLine(string Text, BookLineStyle Style = BookLineStyle.Body);
