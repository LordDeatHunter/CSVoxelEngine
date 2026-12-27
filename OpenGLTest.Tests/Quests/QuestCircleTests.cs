using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Quests;

/// <summary>The spell circles' quest requirements.</summary>
public class QuestCircleTests
{
    public QuestCircleTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData("arcanum")]
    [InlineData("arcana_codex")]
    public void ASavedQuestOfEitherFormerBookCountsAsTheCodexArcanas(string former)
    {
        var book = QuestRegistry.Book;
        Assert.False(book.TryGet(former, out _));
        var log = new QuestLog(book);

        log.Import(new QuestSaveData { Completed = [former] });

        Assert.True(book.TryGet("codex_arcana", out var codex));
        Assert.True(log.IsComplete(codex));
    }
}
