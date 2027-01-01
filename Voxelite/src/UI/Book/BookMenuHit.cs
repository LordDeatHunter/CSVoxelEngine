namespace VoxelEngine.UI.Book;

/// <summary>A hit on the Codex Arcana menu: what it is and, for a listed thing, which one.</summary>
public readonly record struct BookMenuHit(BookMenuHitKind Kind, int Index = 0);
