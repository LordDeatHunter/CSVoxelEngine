using System;
using System.Collections.Generic;

namespace VoxelEngine.Content.Quests;

/// <summary>
/// Every compiled quest, the pages they stand on and the labels between them, read-only once compiled. The registry
/// publishes one; tests build their own through <see cref="QuestLoader.Compile"/> and hand it to a
/// <see cref="VoxelEngine.Quests.QuestLog"/> directly.
/// </summary>
public sealed class QuestBook
{
    private readonly Dictionary<string, QuestType> _byId;

    public QuestBook(IReadOnlyList<QuestType> quests, IReadOnlyList<QuestLabel>? labels = null,
        IReadOnlyList<QuestPage>? pages = null)
    {
        Quests = quests;
        Labels = labels ?? [];
        Pages = pages is { Count: > 0 } ? pages : [QuestPage.Only];
        _byId = new Dictionary<string, QuestType>(StringComparer.Ordinal);
        foreach (var quest in quests) _byId[quest.Id] = quest;
    }

    /// <summary>Every free text label drawn in the book.</summary>
    public IReadOnlyList<QuestLabel> Labels { get; }

    /// <summary>The book's pages in list order, at least one.</summary>
    public IReadOnlyList<QuestPage> Pages { get; }

    /// <summary>The index of the page with that id, or null.</summary>
    public int? PageIndex(string? id)
    {
        for (var i = 0; i < Pages.Count; i++)
            if (Pages[i].Id == id)
                return i;
        return null;
    }

    /// <summary>A book with no quests.</summary>
    public static QuestBook Empty { get; } = new([]);

    /// <summary>Every quest, indexed by <see cref="QuestType.Index"/>.</summary>
    public IReadOnlyList<QuestType> Quests { get; }

    /// <summary>The quest with that id, if any.</summary>
    public bool TryGet(string id, out QuestType quest) => _byId.TryGetValue(id, out quest!);
}
