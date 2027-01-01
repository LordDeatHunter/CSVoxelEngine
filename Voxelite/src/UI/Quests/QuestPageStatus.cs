using System.Collections.Generic;
using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;
using VoxelEngine.Saves;

namespace VoxelEngine.UI.Quests;

/// <summary>
/// What the page list says of a page: how many of its quests are done, and whether it holds something new, a quest that can
/// be earned and has not been on an open page yet. A gateway belongs to its own page only, so the pages add up to the whole
/// book; opening any page it stands on takes it as seen. Quests complete by themselves, so there is nothing to claim. GL-free.
/// </summary>
internal static class QuestPageStatus
{
    /// <summary>How many of the quests that belong to page <paramref name="page"/> are complete, and how many there are.</summary>
    public static (int Done, int Total) Tally(QuestLog log, int page)
    {
        var done = 0;
        var total = 0;
        foreach (var quest in log.Book.Quests)
        {
            if (quest.Page != page) continue;
            total++;
            if (log.IsComplete(quest)) done++;
        }
        return (done, total);
    }

    /// <summary>Whether <paramref name="quest"/> is unlocked, not complete and not seen yet.</summary>
    public static bool IsNew(QuestLog log, QuestViewData view, QuestType quest) =>
        !log.IsComplete(quest) && log.IsUnlocked(quest) && view.Seen?.Contains(quest.Id) != true;

    /// <summary>Whether a quest that belongs to page <paramref name="page"/> is new.</summary>
    public static bool HasNew(QuestLog log, QuestViewData view, int page)
    {
        foreach (var quest in log.Book.Quests)
            if (quest.Page == page && IsNew(log, view, quest))
                return true;
        return false;
    }

    /// <summary>Marks every new quest that stands on page <paramref name="page"/> as seen, adding each one's index to
    /// <paramref name="fresh"/>.</summary>
    public static void MarkSeen(QuestLog log, QuestViewData view, int page, ISet<int> fresh)
    {
        foreach (var quest in log.Book.Quests)
        {
            if (quest.PlaceOn(page) == null || !IsNew(log, view, quest)) continue;
            (view.Seen ??= []).Add(quest.Id);
            fresh.Add(quest.Index);
        }
    }
}
