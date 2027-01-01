using Voxelite.Quests;
using Voxelite.Saves;
using Voxelite.UI.Quests;
using Xunit;
using static Voxelite.Tests.Support.QuestFixtures;

namespace Voxelite.Tests.UI;

/// <summary>The equipped quest: one at a time, only an open readable quest can be equipped, and finishing it
/// unequips it.</summary>
public class QuestTrackerTests
{
    [Fact]
    public void ASavedIdThatNamesNoQuestShowsNothing()
    {
        var log = new QuestLog(Book(Quest("a", null, Break("stone"))));
        var view = new QuestViewData { Equipped = "gone" };

        Assert.Null(QuestTracker.Current(log, view));
    }
}
