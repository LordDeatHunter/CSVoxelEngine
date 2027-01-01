namespace VoxelEngine.Content.Quests;

/// <summary>One compiled page of the quest book: its place in the list (<see cref="Index"/>, also its index in
/// <see cref="QuestBook.Pages"/>), its id (the file name; a save names the open page by it), its name and its icon, a
/// block or item id or an entity's file name.</summary>
public sealed record QuestPage(int Index, string Id, string Name, ushort IconId, string? IconEntity)
{
    /// <summary>The page of a book that has no page files: every quest and label is on it.</summary>
    public static QuestPage Only { get; } = new(0, "quests", "Quests", 0, null);
}
