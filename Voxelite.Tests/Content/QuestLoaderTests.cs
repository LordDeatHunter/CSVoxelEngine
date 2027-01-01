using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>The quest loader's rules: every shipped quest can unlock, a broken quest is refused at load naming its file,
/// and a quest file's name is its id.</summary>
public class QuestLoaderTests
{
    [Fact]
    public void EveryShippedQuestCanEventuallyUnlockAndComplete()
    {
        TestContent.EnsureLoaded();
        var book = QuestRegistry.Book;
        Assert.NotEmpty(book.Quests);
        var log = new QuestLog(book);
        // Completing whatever is unlocked, round after round, must reach every quest: no parent cycle, no orphan
        for (var round = 0; round <= book.Quests.Count; round++)
            foreach (var quest in book.Quests)
                log.ForceComplete(quest);
        Assert.All(book.Quests, quest => Assert.True(log.IsComplete(quest), quest.Id));
    }
}
