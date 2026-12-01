using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Tests.Magic;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.SpellBuilder;
using Xunit;

namespace VoxelEngine.Tests.UI.SpellBuilder;

/// <summary>
/// The spell workbench's state (<see cref="SpellBuilderView"/>): each stage keeps one element, form and on-hit
/// rune and distinct modifiers and reagents; a payload rune opens a stage behind it and losing it drops them;
/// the live stats are the design's compile against the staff; a bound slot loads back whole; the shelves
/// follow what the player knows and holds.
/// </summary>
public sealed class SpellBuilderViewTests
{
    public SpellBuilderViewTests() => TestContent.EnsureLoaded();

    private static SpellPart[] OfKind(SpellPartKind kind) =>
        SpellPartRegistry.All.Where(p => p.Kind == kind).OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();

    private static SpellPart Payload => OfKind(SpellPartKind.Trigger).First(p => p.OnHit == SpellOnHit.Payload);

    private static StaffItem DeepStaff => ItemRegistry.All.OfType<StaffItem>().OrderByDescending(s => s.MaxStages).First();

    private static void AssertWellFormed(SpellBuilderView view)
    {
        for (var i = 0; i < view.Stages.Count; i++)
        {
            var parts = new List<SpellPart>();
            view.Stages[i].AppendParts(parts);
            Assert.True(parts.Count(p => p.Kind == SpellPartKind.Element) <= 1);
            Assert.True(parts.Count(p => p.Kind == SpellPartKind.Shape) <= 1);
            Assert.True(parts.Count(p => p.Kind == SpellPartKind.Trigger) <= 1);
            Assert.Equal(parts.Count, parts.Distinct().Count());
            // A stage is followed exactly when it casts a payload (and the limit leaves room)
            var followed = i < view.Stages.Count - 1;
            Assert.Equal(view.Stages[i].CastsPayload && (followed || view.Stages.Count < SpellConfig.MaxStages), followed);
        }
        Assert.InRange(view.Stage, 0, view.Stages.Count - 1);
        Assert.Equal(view.Design().Keys(), view.PartKeys());
        Assert.Equal(view.Stages.Count, view.Design().Stages.Count);
    }

    [Fact]
    public void AShelfScrollsOnlyWithinItsTilesAndAResetPutsItBackAtTheTop()
    {
        var view = new SpellBuilderView();
        view.Refresh(StaffFixture.Holding(DeepStaff.SourceName, out _, out _), creative: true);
        for (var shelf = 0; shelf < SpellBuilderCatalog.Shelves.Length; shelf++)
        {
            var max = SpellBuilderLayout.MaxShelfRow(view.ShelfTiles(shelf));
            view.ScrollShelf(shelf, 100);
            Assert.Equal(max, view.ShelfFirstRow(shelf));
            view.ScrollShelf(shelf, -100);
            Assert.Equal(0, view.ShelfFirstRow(shelf));
            view.ScrollShelf(shelf, 100);
        }
        view.Reset();
        for (var shelf = 0; shelf < SpellBuilderCatalog.Shelves.Length; shelf++)
            Assert.Equal(0, view.ShelfFirstRow(shelf));
    }

    [Fact]
    public void AnySequenceOfEditsLeavesEveryStageWellFormed()
    {
        var view = new SpellBuilderView();
        var all = SpellPartRegistry.All.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
        var random = new Random(1234);

        for (var i = 0; i < 600; i++)
        {
            var part = all[random.Next(all.Length)];
            switch (random.Next(4))
            {
                case 0: view.Toggle(part); break;
                case 1: view.Place(part); break;
                case 2: view.Remove(part); break;
                default: view.SelectStage(random.Next(SpellConfig.MaxStages + 1)); break;
            }
            AssertWellFormed(view);
        }
    }

    [Fact]
    public void AClickTogglesAndADropOnlyAdds()
    {
        var view = new SpellBuilderView();
        var element = OfKind(SpellPartKind.Element)[0];
        var other = OfKind(SpellPartKind.Element)[1];

        view.Toggle(element);
        Assert.Same(element, view.Active.Element);
        view.Place(element);
        Assert.Same(element, view.Active.Element);
        view.Place(other);
        Assert.Same(other, view.Active.Element);
        view.Toggle(other);
        Assert.Null(view.Active.Element);
    }

    [Fact]
    public void APayloadRuneOpensAStageBehindItAndLosingItDropsWhatFollowed()
    {
        var view = new SpellBuilderView();
        var element = OfKind(SpellPartKind.Element)[0];

        view.Place(Payload);
        Assert.Equal(2, view.Stages.Count);
        Assert.Equal(0, view.Stage);

        view.SelectStage(1);
        view.Place(element);
        Assert.Same(element, view.Stages[1].Element);
        Assert.Null(view.Stages[0].Element);

        view.SelectStage(0);
        view.Remove(Payload);
        Assert.Single(view.Stages);

        // The stage being shown going away puts the circle back on the last one left
        view.Place(Payload);
        view.SelectStage(1);
        view.SelectStage(0);
        view.Toggle(Payload);
        Assert.Equal(0, view.Stage);
        Assert.Single(view.Stages);
    }

    [Fact]
    public void TheStagesNeverPassTheStaffsLimit()
    {
        foreach (var staff in ItemRegistry.All.OfType<StaffItem>())
        {
            var view = new SpellBuilderView();
            StaffFixture.Holding(staff.SourceName, out _, out var stack);
            view.SelectSlot(0, staff, stack.Get<StaffComponent>());

            for (var i = 0; i < SpellConfig.MaxStages + 2; i++)
            {
                view.SelectStage(view.Stages.Count - 1);
                view.Place(Payload);
                Assert.True(view.Stages.Count <= staff.MaxStages);
            }
            Assert.Equal(staff.MaxStages, view.Stages.Count);
        }
    }

    [Fact]
    public void LiveStatsAreTheDesignsCompileAgainstTheStaff()
    {
        var staff = DeepStaff;
        var view = new SpellBuilderView();
        StaffFixture.Holding(staff.SourceName, out _, out var stack);
        view.SelectSlot(0, staff, stack.Get<StaffComponent>());
        Assert.Equal(view.Design().Compile(staff.AllowedTags, staff.MaxStages, staff.ReagentSockets), view.StatsFor(staff));
        Assert.False(view.StatsFor(staff).IsValid);

        foreach (var part in StaffFixture.ValidRecipe(staff))
            view.Place(part);
        Assert.True(view.StatsFor(staff).IsValid);

        var plain = view.StatsFor(staff);
        view.Place(OfKind(SpellPartKind.Reagent)[0]);
        Assert.Equal(view.Design().Compile(staff.AllowedTags, staff.MaxStages, staff.ReagentSockets), view.StatsFor(staff));
        Assert.NotEqual(plain, view.StatsFor(staff) with { Verdict = plain.Verdict });
    }

    [Fact]
    public void TheVersionMovesOnEveryChangeAndOnlyThen()
    {
        var view = new SpellBuilderView();
        var element = OfKind(SpellPartKind.Element)[0];
        var staff = DeepStaff;
        StaffFixture.Holding(staff.SourceName, out _, out var stack);

        var version = view.Version;
        void Moved(Action change)
        {
            change();
            Assert.NotEqual(version, view.Version);
            version = view.Version;
        }

        Moved(() => view.Toggle(element));
        Moved(() => view.Place(Payload));
        Moved(() => view.SelectStage(1));
        Moved(() => view.SelectSlot(1, staff, stack.Get<StaffComponent>()));
        Moved(() => view.SelectStage(0));
        Moved(() => view.Remove(Payload));
        Moved(view.ClearSelection);

        view.Remove(element);
        Assert.Equal(version, view.Version);
    }

    [Fact]
    public void SelectingABoundSlotLoadsEveryStageOfItsSpell()
    {
        var staff = DeepStaff;
        Assert.True(staff.MaxStages >= 2);
        var inventory = StaffFixture.Holding(staff.SourceName, out _, out var stack);
        var stage = StaffFixture.ValidRecipe(staff);
        var design = new SpellDesign([[.. stage, Payload, OfKind(SpellPartKind.Reagent)[0]], stage]);
        Assert.True(StaffBinding.TryBind(staff, stack.Get<StaffComponent>(), 1, design, out var bound, out _));
        stack.Set(bound);

        var view = new SpellBuilderView();
        view.Refresh(inventory, creative: true);
        view.Place(OfKind(SpellPartKind.Modifier)[0]);
        view.SelectSlot(1, staff, bound);

        Assert.Equal(design.Keys().OrderBy(k => k), view.PartKeys().Where(k => k != SpellDesign.StageSeparator)
            .Concat(Enumerable.Repeat(SpellDesign.StageSeparator, view.Stages.Count - 1)).OrderBy(k => k));
        Assert.Equal(2, view.Stages.Count);
        Assert.Equal(0, view.Stage);
        Assert.True(view.StatsFor(staff).IsValid);

        // An unbound slot keeps what is on the circle, so one spell can go into several slots
        var keys = view.PartKeys();
        view.SelectSlot(0, staff, bound);
        Assert.Equal(keys, view.PartKeys());
    }

    [Fact]
    public void TheShelvesFollowWhatThePlayerKnowsAndForgettingARuneTakesItOffTheCircle()
    {
        var inventory = Inventory.Empty();
        var view = new SpellBuilderView();
        var element = OfKind(SpellPartKind.Element)[0];
        var shape = OfKind(SpellPartKind.Shape)[0];

        view.Refresh(inventory, creative: false);
        Assert.All(SpellBuilderCatalog.Shelves, kind => Assert.Empty(view.Shelf(kind)));

        inventory.LearnParts([element.Key, shape.Key]);
        view.Refresh(inventory, creative: false);
        Assert.Equal(new[] { element }, view.Shelf(SpellPartKind.Element));
        Assert.Equal(new[] { shape }, view.Shelf(SpellPartKind.Shape));

        view.Place(element);
        view.Place(shape);
        inventory.ReplaceKnownParts([shape.Key]);
        view.Refresh(inventory, creative: false);

        Assert.Empty(view.Shelf(SpellPartKind.Element));
        Assert.Null(view.Active.Element);
        Assert.Same(shape, view.Active.Shape);
    }

    [Fact]
    public void CreativeListsEveryRuneAndReagentAndSurvivalOnlyTheReagentsItHolds()
    {
        var inventory = Inventory.Empty();
        var view = new SpellBuilderView();
        var reagent = OfKind(SpellPartKind.Reagent)[0];

        view.Refresh(inventory, creative: true);
        foreach (var kind in SpellBuilderCatalog.Shelves)
        {
            Assert.Equal(OfKind(kind), view.Shelf(kind));
            Assert.Equal(OfKind(kind).Length, SpellBuilderCatalog.Total(kind));
        }
        Assert.Equal(OfKind(SpellPartKind.Reagent), view.Reagents);

        view.Refresh(inventory, creative: false);
        Assert.Empty(view.Reagents);
        inventory.Add(reagent.ItemId, reagent.ItemCount);
        view.Refresh(inventory, creative: false);
        Assert.Equal(new[] { reagent }, view.Reagents);
        inventory.Remove(reagent.ItemId, 1);
        view.Refresh(inventory, creative: false);
        // One short of what a bind spends is not enough to offer it
        Assert.Empty(view.Reagents);
    }

    [Fact]
    public void TheSentenceNamesEveryPartInStageOrder()
    {
        var staff = DeepStaff;
        var stage = StaffFixture.ValidRecipe(staff);
        var modifier = OfKind(SpellPartKind.Modifier)[0];
        var design = new SpellDesign([[.. stage, Payload], [.. stage, modifier]]);

        var sentence = SpellBuilderText.Describe(design);

        var at = 0;
        foreach (var part in design.AllParts)
        {
            at = sentence.IndexOf(part.DisplayName, at, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{sentence}' does not name {part.DisplayName} in order.");
            at += part.DisplayName.Length;
        }
        Assert.All(SpellPartRegistry.All, part => Assert.StartsWith(part.DisplayName, SpellBuilderText.Explain(part)));
    }

    [Fact]
    public void ResetEmptiesTheCircleAndClosesTheView()
    {
        var view = new SpellBuilderView { IsOpen = true };
        view.Place(OfKind(SpellPartKind.Element)[0]);
        view.Place(Payload);
        view.SelectStage(1);

        view.Reset();

        Assert.False(view.IsOpen);
        Assert.Single(view.Stages);
        Assert.Equal(0, view.Stage);
        Assert.Equal(0, view.Slot);
        Assert.Empty(view.PartKeys());
    }
}
