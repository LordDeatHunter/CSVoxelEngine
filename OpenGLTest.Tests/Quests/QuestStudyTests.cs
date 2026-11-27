using System.Linq;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Content.Quests;
using VoxelEngine.Magic;
using VoxelEngine.Quests;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Quests;
using Xunit;
using static VoxelEngine.Tests.Support.QuestFixtures;

namespace VoxelEngine.Tests.Quests;

/// <summary>
/// A <c>study</c> requirement: it counts the different items of its aspect the player has studied, read when an
/// item is studied and once when the quest unlocks, never for another aspect's items or a restored save.
/// </summary>
public class QuestStudyTests
{
    private static Aspect Ignis => AspectRegistry.TryGet("ignis")!;

    private static ushort Codex => ContentRegistry.RequireItem("codex_arcana").Id;

    // An inventory holding a codex, with the log listening to it
    private static Inventory Bound(QuestLog log)
    {
        var inventory = Inventory.Empty();
        inventory.Add(Codex);
        log.Bind(inventory);
        return inventory;
    }

    private static void Feed(Inventory inventory, ushort item)
    {
        inventory.Add(item, CodexStudy.CountNeeded(item));
        Assert.True(CodexStudy.TryStudy(inventory, item, creative: false, mana: null));
    }

    [Fact]
    public void EachNewItemOfTheAspectIsOneStepAndTheQuestCompletesAtItsCount()
    {
        var book = Book(Quest("fire", null, Study("ignis", 2)));
        var log = new QuestLog(book);
        var inventory = Bound(log);
        var quest = book.Of("fire");
        var items = Ignis.Items.Select(i => i.Id).ToArray();

        Feed(inventory, items[0]);
        Assert.Equal(1, log.ProgressOf(quest, 0));
        Assert.False(log.IsComplete(quest));

        // Holding more of a studied item, or studying it again, is no step
        inventory.Add(items[0], 50);
        Assert.False(CodexStudy.TryStudy(inventory, items[0], creative: false, mana: null));
        Assert.Equal(1, log.ProgressOf(quest, 0));

        Feed(inventory, items[1]);
        Assert.True(log.IsComplete(quest));
    }

    [Fact]
    public void AnotherAspectsItemsDoNotCount()
    {
        var book = Book(Quest("fire", null, Study("ignis", 1)));
        var log = new QuestLog(book);
        var inventory = Bound(log);
        var foreign = AspectRegistry.All.Where(a => a != Ignis).SelectMany(a => a.Items).Select(i => i.Id)
            .First(id => Ignis.CountOf(id) == 0);

        Feed(inventory, foreign);

        Assert.Equal(0, log.ProgressOf(book.Of("fire"), 0));
    }

    [Fact]
    public void AQuestThatUnlocksCountsWhatWasAlreadyStudied()
    {
        var book = Book(Quest("root", null, Break("stone")), Quest("fire", ["root"], Study("ignis", 2)));
        var log = new QuestLog(book);
        var inventory = Bound(log);
        var items = Ignis.Items.Select(i => i.Id).ToArray();

        Feed(inventory, items[0]);
        Feed(inventory, items[1]);
        Assert.Equal(0, log.ProgressOf(book.Of("fire"), 0));

        log.OnBroke(Id("stone"));

        Assert.True(log.IsComplete(book.Of("fire")));
    }

    [Fact]
    public void ARestoredInventoryStudiesNothingAnew()
    {
        var book = Book(Quest("fire", null, Study("ignis", 1)));
        var source = Inventory.Empty();
        source.MarkStudied(Ignis.Items[0].Id);
        var log = new QuestLog(book);
        var inventory = Bound(log);

        inventory.Import(source.Export());

        Assert.Contains(Ignis.Items[0].Id, inventory.StudiedItems);
        Assert.False(log.IsComplete(book.Of("fire")));
    }

    [Fact]
    public void TheLineNamesTheAspect()
    {
        var book = Book(Quest("fire", null, Study("ignis", 2)));

        Assert.Contains(Ignis.DisplayName, QuestText.Line(book.Of("fire").Requirements[0]));
    }

    [Fact]
    public void AnUnlockCompletesExactlyWhenTheAspectIsMastered()
    {
        // The aspect with the most stages, so mastery is more than its first rune
        var aspect = AspectRegistry.All.OrderByDescending(a => a.Stages.Count).First();
        var book = Book(Quest("master", null, UnlockAspect(aspect.Name)));
        var log = new QuestLog(book);
        var inventory = Bound(log);
        var quest = book.Of("master");

        foreach (var item in aspect.Items.Select(i => i.Id))
        {
            Feed(inventory, item);
            Assert.Equal(aspect.IsMastered(inventory.StudiedItems), log.IsComplete(quest));
            if (log.IsComplete(quest)) break;
        }
        Assert.True(log.IsComplete(quest));
    }

    [Fact]
    public void AnUnlockLineNamesTheAspectAndNoItemCount()
    {
        var book = Book(Quest("fire", null, UnlockAspect("ignis")));
        var line = QuestText.Line(book.Of("fire").Requirements[0]);

        Assert.Contains(Ignis.DisplayName, line);
        Assert.DoesNotContain(line, char.IsDigit);
    }

    [Fact]
    public void TheShippedArcanaBranchIsEarnedByStudyAndCraftAlone()
    {
        TestContent.EnsureLoaded();
        var book = QuestRegistry.Book;
        var log = new QuestLog(book);
        var inventory = Bound(log);
        var branch = book.Quests.Where(q => q.Id.StartsWith("arcana_", System.StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(branch);

        // Everything a study or a craft can give: every aspect item studied, every crafted thing crafted
        foreach (var quest in branch)
        foreach (var requirement in quest.Requirements)
            if (requirement.Kind == QuestRequirementKind.Craft) log.OnCrafted(requirement.Id, requirement.Count);
        for (var round = 0; round < branch.Length; round++)
        {
            foreach (var item in AspectRegistry.All.SelectMany(a => a.Items).Select(i => i.Id).Distinct())
                if (!inventory.StudiedItems.Contains(item)) Feed(inventory, item);
            foreach (var quest in branch)
            foreach (var requirement in quest.Requirements)
                if (requirement.Kind == QuestRequirementKind.Craft) log.OnCrafted(requirement.Id, requirement.Count);
        }

        Assert.All(branch, quest => Assert.True(log.IsComplete(quest), quest.Id));
    }
}
