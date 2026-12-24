using System;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Quests;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Quests;
using Xunit;
using static VoxelEngine.Tests.Support.QuestFixtures;

namespace VoxelEngine.Tests.Quests;

/// <summary>
/// The spell circles' quest requirements: <c>learn</c> and <c>discover</c> read the player's own study (when an aspect
/// is learned or a spell first cast, and once when the quest unlocks), <c>bind</c> and <c>selfcast</c> count each
/// accepted bind and self cast, none of them names a target, and the shipped book leads from the Codex Arcana to a first
/// cast and on to a first cast on yourself.
/// </summary>
public class QuestCircleTests
{
    public QuestCircleTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static Inventory Bound(QuestLog log)
    {
        var inventory = Inventory.Empty();
        log.Bind(inventory);
        return inventory;
    }

    // Scans the things of the world one by one until `aspects` base aspects are known
    private static void LearnByScanning(Inventory inventory, int aspects)
    {
        int Known() => Catalog.Base.Count(a => inventory.Arcana.Knows(a, 1));
        var things = ContentRegistry.BlockIds.Values.Concat(ContentRegistry.ItemIds.Values)
            .Select(ArcanaThings.Of).OfType<string>().Concat(ArcanaSources.Table.Mobs.Select(ArcanaThings.Mob));
        foreach (var thing in things)
        {
            if (Known() >= aspects) return;
            inventory.Arcana.Scan(thing);
        }
        Assert.True(Known() >= aspects, $"scanning everything taught only {Known()} aspects");
    }

    private static SpellReading Reading(int heart)
    {
        Assert.True(CircleCompiler.TryCompile(SpellCircle.Of(Catalog.Base[heart]), out var reading, out _));
        return reading;
    }

    [Fact]
    public void LearningAspectsWithTheCodexAdvancesALearnRequirementToItsCount()
    {
        var book = Book(Quest("two", null, Circle("learn", 2)));
        var log = new QuestLog(book);
        var inventory = Bound(log);
        var quest = book.Of("two");

        LearnByScanning(inventory, 1);
        Assert.Equal(1, log.ProgressOf(quest, 0));
        Assert.False(log.IsComplete(quest));

        LearnByScanning(inventory, 2);
        Assert.True(log.IsComplete(quest));
    }

    [Fact]
    public void AFirstCastAdvancesADiscoverRequirementAndTheSameSpellAgainDoesNot()
    {
        var book = Book(Quest("two", null, Circle("discover", 2)));
        var log = new QuestLog(book);
        var inventory = Bound(log);
        var quest = book.Of("two");

        Assert.True(inventory.Arcana.Discover(Reading(0)));
        Assert.False(inventory.Arcana.Discover(Reading(0)));
        Assert.Equal(1, log.ProgressOf(quest, 0));

        Assert.True(inventory.Arcana.Discover(Reading(1)));
        Assert.True(log.IsComplete(quest));
    }

    [Fact]
    public void EachBindIsOneStepOfABindRequirementAndOfNothingElse()
    {
        var book = Book(Quest("bind", null, Circle("bind", 2)), Quest("learn", null, Circle("learn")),
            Quest("cast", null, Circle("discover")));
        var log = new QuestLog(book);
        Bound(log);

        log.OnCircleBound();
        Assert.Equal(1, log.ProgressOf(book.Of("bind"), 0));
        log.OnCircleBound();
        Assert.True(log.IsComplete(book.Of("bind")));
        Assert.False(log.IsComplete(book.Of("learn")));
        Assert.False(log.IsComplete(book.Of("cast")));
    }

    [Fact]
    public void EachSelfCastIsOneStepOfASelfCastRequirementAndOfNothingElse()
    {
        var book = Book(Quest("self", null, Circle("selfcast", 2)), Quest("bind", null, Circle("bind")));
        var log = new QuestLog(book);
        Bound(log);

        log.OnSelfCast();
        Assert.Equal(1, log.ProgressOf(book.Of("self"), 0));
        log.OnSelfCast();
        Assert.True(log.IsComplete(book.Of("self")));
        Assert.False(log.IsComplete(book.Of("bind")));
    }

    [Fact]
    public void AQuestThatUnlocksCountsWhatTheStudyAlreadyHolds()
    {
        var book = Book(Quest("gate", null, Circle("bind")), Quest("learned", ["gate"], Circle("learn")),
            Quest("cast", ["gate"], Circle("discover")));
        var log = new QuestLog(book);
        var inventory = Bound(log);
        // Known and cast before the quests open: a saved study, say
        inventory.Arcana.Import(new ArcanaSaveData { Learned = [Catalog.Base[0].Id] });
        inventory.Arcana.Discover(Reading(0));
        Assert.False(log.IsComplete(book.Of("learned")));
        Assert.False(log.IsComplete(book.Of("cast")));

        log.OnCircleBound();

        Assert.True(log.IsComplete(book.Of("learned")));
        Assert.True(log.IsComplete(book.Of("cast")));
    }

    [Fact]
    public void ACircleRequirementNamesNothingAndSaysWhatToDo()
    {
        foreach (var type in new[] { "learn", "bind", "discover", "selfcast" })
        {
            var targeted = Circle(type);
            targeted.Item = "stone";
            var error = Assert.Throws<InvalidOperationException>(() => Book(Quest("q", null, targeted)));
            Assert.Contains(type, error.Message);

            var one = QuestText.Line(Book(Quest("q", null, Circle(type))).Of("q").Requirements[0]);
            var many = QuestText.Line(Book(Quest("q", null, Circle(type, 3))).Of("q").Requirements[0]);
            Assert.False(string.IsNullOrWhiteSpace(one));
            Assert.Contains("3", many);
            Assert.DoesNotContain("  ", one + many);
        }
        // More aspects than there are can never be learned
        Assert.Throws<InvalidOperationException>(() => Book(Quest("q", null, Circle("learn", Catalog.Base.Count + 1))));
    }

    [Fact]
    public void TheShippedBookLeadsFromTheCodexThroughAnOrbAndABindToAFirstCast()
    {
        var book = QuestRegistry.Book;
        QuestType With(Func<QuestRequirement, bool> requirement) =>
            Assert.Single(book.Quests, q => q.Requirements.Any(requirement));
        bool Under(QuestType quest, QuestType ancestor) =>
            quest.Parents.Any(p => book.Quests[p] == ancestor || Under(book.Quests[p], ancestor));

        var codex = With(r => r.Kind == QuestRequirementKind.Craft && r.Id == ContentRegistry.RequireItem("codex_arcana").Id);
        var learn = With(r => r.Kind == QuestRequirementKind.Learn);
        var alembic = With(r => r.Kind == QuestRequirementKind.Craft && r.Id == ContentRegistry.RequireBlock("alembic").Id);
        var filled = Catalog.All.SelectMany(a => new[] { new ArcanaOrb(a), new ArcanaOrb(a, 2) })
            .Select(o => InventoryOrbLedger.IdOf(OrbItem.Filled(o))).OfType<ushort>().ToHashSet();
        var orb = With(r => r.Kind == QuestRequirementKind.Obtain && r.Members != null && r.Members.IsSubsetOf(filled));
        var bind = With(r => r.Kind == QuestRequirementKind.Bind);
        var cast = With(r => r.Kind == QuestRequirementKind.Discover);
        var self = With(r => r.Kind == QuestRequirementKind.SelfCast);

        var path = new[] { codex, learn, alembic, orb, bind, cast, self };
        for (var i = 1; i < path.Length; i++)
            Assert.True(Under(path[i], path[i - 1]), $"'{path[i].Id}' does not come after '{path[i - 1].Id}'");
    }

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
