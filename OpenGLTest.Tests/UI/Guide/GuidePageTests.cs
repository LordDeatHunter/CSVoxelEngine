using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Guide;

/// <summary>
/// The guide's pages: every control is hit where it is drawn, a list and a plan never scroll past their ends, a plan opens
/// whole and stays in its room however it is turned, and a page
/// tells what the player knows and nothing else: bars measure against known things alone, makers and leavings that are
/// not known are never named, and only the Codex Arcana adds aspects and deeper texts.
/// </summary>
public sealed class GuidePageTests
{
    private static readonly Vector2[] Canvases = [new(1920f, 1080f), new(2560f, 1080f), new(1920f, 1440f)];

    public GuidePageTests() => TestContent.EnsureLoaded();

    private static Inventory Knowing(IEnumerable<ushort> ids)
    {
        var inventory = Inventory.Empty();
        foreach (var id in ids) inventory.MarkKnown(id);
        return inventory;
    }

    private static Inventory KnowingAll()
    {
        var inventory = Knowing(ItemRegistry.All.Select(i => i.Id));
        foreach (var kind in EntityRegistry.ByName.Keys) inventory.Creatures.Add(kind);
        return inventory;
    }

    private static GuideEntry EntryOf(GuideSection section, Func<GuideEntry, bool> which) => GuideCatalog.Of(section).First(which);

    private static string TextOf(GuideEntry entry, Inventory inventory, bool codex) =>
        string.Join("\n", GuideNotes.Describe(entry, inventory, codex).Select(line => line.Text));

    [Fact]
    public void EveryControlIsHitAtItsOwnMiddleOnEveryCanvas()
    {
        var inventory = KnowingAll();
        foreach (var canvas in Canvases)
        foreach (var section in GuideCatalog.Sections)
        {
            var view = new GuideView();
            view.Turn(section);
            view.Refresh(inventory);
            GuideHit Hit(Vector2 point) => GuideLayout.HitAt(point, canvas, view, planOpen: true);

            for (var i = 0; i < GuideCatalog.Sections.Count; i++)
                Assert.Equal(new GuideHit(GuideHitKind.Section, i), Hit(GuideLayout.SectionTab(canvas, i).Center));
            Assert.True(GuideLayout.SectionTab(canvas, 0).Left >= 0f);
            Assert.Equal(GuideHitKind.Search, Hit(GuideLayout.Search(canvas).Center).Kind);
            for (var slot = 0; slot < Math.Min(GuideLayout.SlotsOf(section), view.Listed.Count); slot++)
                Assert.Equal(new GuideHit(GuideHitKind.Entry, slot), Hit(GuideLayout.Slot(canvas, section, slot).Center));

            view.Choose(view.Listed[0]);
            if (view.Chosen!.Pattern is not { } pattern)
            {
                Assert.Equal(GuideHitKind.None, Hit(GuideLayout.ShowButton(canvas).Center).Kind);
                continue;
            }
            Assert.Equal(GuideHitKind.ShowInWorld, Hit(GuideLayout.ShowButton(canvas).Center).Kind);
            Assert.Equal(GuideHitKind.Notes, Hit(GuideLayout.NotesButton(canvas).Center).Kind);
            Assert.Equal(GuideHitKind.Plan, Hit(GuideLayout.Plan(canvas).Center).Kind);
            for (var layer = 0; layer < pattern.Size.Y; layer++)
                Assert.Equal(new GuideHit(GuideHitKind.Slider, layer), Hit(GuideLayout.Knob(canvas, layer, pattern.Size.Y).Center));
        }
    }

    [Fact]
    public void ALockedPlanHasNothingToPress()
    {
        var view = new GuideView();
        view.Turn(GuideSection.Multiblocks);
        view.Refresh(Inventory.Empty());
        view.Choose(view.Listed[0]);

        Assert.False(GuideView.IsPlanOpen(view.Chosen, Inventory.Empty()));
        Assert.Equal(GuideHitKind.None, GuideLayout.HitAt(GuideLayout.ShowButton(Canvases[0]).Center, Canvases[0], view, planOpen: false).Kind);
        Assert.Equal(GuideHitKind.None, GuideLayout.HitAt(GuideLayout.Slider(Canvases[0]).Center, Canvases[0], view, planOpen: false).Kind);
        Assert.Equal(GuideHitKind.None, GuideLayout.HitAt(GuideLayout.Plan(Canvases[0]).Center, Canvases[0], view, planOpen: false).Kind);
    }

    [Fact]
    public void TheListAndThePlanStopAtTheirEnds()
    {
        var canvas = Canvases[0];
        var left = GuideLayout.Search(canvas).Center;
        var right = GuideLayout.ShowButton(canvas).Center;
        var view = new GuideView();
        view.Refresh(KnowingAll());

        view.Scroll(left, canvas, 3);
        Assert.Equal(0, view.Row);
        view.Scroll(left, canvas, -100000);
        var first = GuideLayout.FirstShown(view.Section, view.Row);
        Assert.InRange(view.Listed.Count, first + 1, first + GuideLayout.SlotsOf(view.Section));

        view.Turn(GuideSection.Multiblocks);
        view.Refresh(KnowingAll());
        Assert.Equal(0, view.Row);
        view.Choose(view.Listed[0]);
        // It opens with every layer shown
        Assert.Equal(view.Chosen!.Pattern!.Size.Y - 1, view.Layer);
        view.Scroll(right, canvas, -100);
        Assert.Equal(0, view.Layer);
        view.Scroll(right, canvas, 100);
        Assert.Equal(view.Chosen!.Pattern!.Size.Y - 1, view.Layer);
    }

    [Fact]
    public void ADraggedPlanStaysInItsRoomAndIsNeverSeenFromBelow()
    {
        var room = GuideLayout.Plan(Canvases[0]).Size;
        var tops = GuideCatalog.Of(GuideSection.Multiblocks).Select(e => e.Pattern!.Size).Distinct().ToList();
        Assert.NotEmpty(tops);
        var pose = PlanPose.Start;
        for (var i = 0; i < 200; i++)
        {
            pose = pose.Dragged(new Vector2(7f, i % 50 < 25 ? 9f : -9f));
            foreach (var size in tops)
            {
                var toRoom = pose.Fit(room, size);
                foreach (var x in (int[])[0, size.X - 1])
                foreach (var y in (int[])[0, size.Y - 1])
                foreach (var z in (int[])[0, size.Z - 1])
                {
                    // The build's own corner beyond the middle of its corner cell
                    var center = PlanPose.CellCenter(x, y, z, size);
                    var corner = Vector3.Transform(center + new Vector3(MathF.Sign(center.X), MathF.Sign(center.Y), MathF.Sign(center.Z)) * 0.5f, toRoom);
                    Assert.True(MathF.Abs(corner.X) <= room.X * 0.5f + 0.01f && MathF.Abs(corner.Y) <= room.Y * 0.5f + 0.01f, $"{pose}: {corner}");
                }
                Assert.True(Vector3.TransformNormal(Vector3.UnitY, toRoom).Z > 0f);
            }
        }
    }

    [Fact]
    public void APlanOpensWithItsFrontToTheReaderAndADragCarriesItAlong()
    {
        var room = new Vector2(100f);
        // Toward the reader is +z, and the first row of a structure is its front
        float Depth(PlanPose pose, int back) => Vector3.Transform(PlanPose.CellCenter(0, 0, back, VolumeSize.Cube(2)), pose.Fit(room, VolumeSize.Cube(2))).Z;
        Assert.True(PlanPose.Start.ShowsFront);
        Assert.True(Depth(PlanPose.Start, 0) > Depth(PlanPose.Start, 1));

        float FrontX(PlanPose pose) => Vector3.Transform(PlanPose.FrontFoot(VolumeSize.Cube(2)), pose.Fit(room, VolumeSize.Cube(2))).X;
        Assert.True(FrontX(PlanPose.Start.Dragged(new Vector2(4f, 0f))) > FrontX(PlanPose.Start));
        Assert.True(FrontX(PlanPose.Start.Dragged(new Vector2(-4f, 0f))) < FrontX(PlanPose.Start));
    }

    [Fact]
    public void ABarMeasuresAgainstTheBestThePlayerKnowsOfItsKind()
    {
        var kind = ItemRegistry.All.Where(i => i.MaxDurability > 0 && GuideStats.KindOf(i) != null)
            .GroupBy(i => GuideStats.KindOf(i)).First(g => g.Select(i => i.MaxDurability).Distinct().Count() > 1);
        var worst = kind.MinBy(i => i.MaxDurability)!;
        var best = kind.MaxBy(i => i.MaxDurability)!;
        float Durability(Inventory inventory) => GuideStats.Of(worst, inventory).Single(s => s.Label == "Durability").Share;

        // The better one is still to be found, so the page does not hint at it
        Assert.Equal(1f, Durability(Knowing([worst.Id])));
        Assert.Equal((float)worst.MaxDurability / best.MaxDurability, Durability(Knowing([worst.Id, best.Id])), 4);
    }

    [Fact]
    public void AMaterialHasNoBars()
    {
        var inventory = KnowingAll();
        Assert.Empty(GuideStats.Of(ItemRegistry.TryGet(ContentRegistry.RequireBlock("stone").Id)!, inventory));
    }

    [Fact]
    public void AnIngredientNotKnownYetIsCountedAndNeverNamed()
    {
        // Made by hand from named things alone, so no station's or tag's name can stand for one
        var made = ItemRegistry.All.First(i => ContentRegistry.WorkRecipeForResult(i.Id) == null
                                               && ContentRegistry.RecipeForResult(i.Id) is { NeedsStation: false } r
                                               && r.Ingredients.Length > 1 && r.Ingredients.All(p => !p.IsTag && p.Id != i.Id));
        var parts = ContentRegistry.RecipeForResult(made.Id)!.Ingredients.Select(p => p.Id).ToList();

        var before = string.Join("\n", GuideSources.Of(made.Id, Knowing([made.Id])));
        Assert.All(parts, id => Assert.DoesNotContain(Inventory.DisplayName(id), before));
        Assert.Contains("not known yet", before);

        var after = string.Join("\n", GuideSources.Of(made.Id, Knowing([made.Id, .. parts])));
        Assert.All(parts, id => Assert.Contains(Inventory.DisplayName(id), after));
    }

    [Fact]
    public void WhatACreatureLeavesIsNamedOnceHeldAndTheCreatureOnceHit()
    {
        var creature = EntryOf(GuideSection.Creatures, e => e.Creature!.LootTable?.PossibleItems().Count > 0).Creature!;
        var item = creature.LootTable!.PossibleItems().First();
        var inventory = Inventory.Empty();

        Assert.DoesNotContain(Inventory.DisplayName(item), GuideSources.LeftBy(creature, inventory));
        inventory.MarkKnown(item);
        Assert.Contains(Inventory.DisplayName(item), GuideSources.LeftBy(creature, inventory));

        Assert.DoesNotContain(GuideSources.Of(item, inventory), line => line.Contains(creature.DisplayName));
        inventory.Creatures.Add(creature.Name);
        Assert.Contains(GuideSources.Of(item, inventory), line => line.Contains(creature.DisplayName));
    }

    [Fact]
    public void OnlyTheCodexAddsAspectsAndTheDeeperText()
    {
        var inventory = KnowingAll();
        var entry = EntryOf(GuideSection.Creatures, e => GuideLore.Written(e) != null && GuideLore.CarriesAspects(e));
        var lore = GuideLore.Written(entry)!;
        inventory.Arcana.Scan(entry.Thing!);

        Assert.DoesNotContain(lore, TextOf(entry, inventory, codex: false));
        Assert.DoesNotContain(GuideNotes.Describe(entry, inventory, codex: false), line => line.Kind == GuideLineKind.Aspects);
        Assert.Contains(lore, TextOf(entry, inventory, codex: true));
        Assert.Contains(GuideNotes.Describe(entry, inventory, codex: true), line => line.Kind == GuideLineKind.Aspects);
    }

    [Fact]
    public void ResearchingACreatureTellsEveryFoodItLikes()
    {
        var inventory = Knowing([]);
        var entry = EntryOf(GuideSection.Creatures, e => e.Creature!.Tame != null && GuideLore.CarriesAspects(e));
        var foods = entry.Creature!.Tame!.Foods().Select(Inventory.DisplayName).ToList();
        inventory.Creatures.Add(entry.Creature.Name);
        Assert.All(foods, food => Assert.DoesNotContain(food, TextOf(entry, inventory, codex: false)));

        inventory.Arcana.Scan(entry.Thing!);

        Assert.All(foods, food => Assert.Contains(food, TextOf(entry, inventory, codex: false)));
    }

    [Fact]
    public void EveryPageCanBeWritten()
    {
        var inventory = KnowingAll();
        foreach (var entry in GuideCatalog.Sections.SelectMany(GuideCatalog.Of))
        {
            var lines = GuideNotes.Describe(entry, inventory, codex: true);
            Assert.True(lines.Count > 0, entry.Name);
            Assert.All(lines.Where(l => l.Kind == GuideLineKind.Stat), l => Assert.InRange(l.Stat.Share, 0f, 1f));
        }
    }
}
