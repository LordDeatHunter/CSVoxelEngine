using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>A staff's favorite aspect (<see cref="StaffArcanaLimits.Favor"/>): which spells it is, what it changes about
/// them, and that a cast and the tooltip go by it.</summary>
public sealed class StaffFavoriteTests
{
    public StaffFavoriteTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static StaffArcanaLimits Limits(string? favorite) =>
        new(1, ArcanaConfig.RingPlaces, new HashSet<AspectGroup>(Enum.GetValues<AspectGroup>()), 2, favorite);

    private static SpellReading Read(SpellCircle circle)
    {
        Assert.True(CircleCompiler.TryCompile(circle, out var reading, out var verdict), verdict.ToString());
        return reading;
    }

    [Fact]
    public void ASpellWithTheFavoriteInItsHeartOrItsRingIsCheaperAndStrongerAndNoOther()
    {
        foreach (var favorite in Catalog.Base)
        foreach (var heart in Catalog.Base)
        foreach (var beside in Catalog.Base)
        {
            var reading = Read(SpellCircle.Of(heart).With(0, new ArcanaOrb(beside)));
            var favored = Limits(favorite.Id).Favor(reading);
            Assert.Equal(reading.Key, favored.Key);
            if (heart != favorite && beside != favorite)
            {
                Assert.Same(reading, favored);
                continue;
            }
            Assert.True(favored.Cost < reading.Cost, $"{favorite} on '{reading.Circle}' is no cheaper");
            Assert.True(favored.Power > reading.Power, $"{favorite} on '{reading.Circle}' is no stronger");
        }
    }

    [Fact]
    public void AFusionCountsForBothItsParentsAndAnOrbCanceledInTheRingForNone()
    {
        Assert.NotEmpty(Catalog.Fused);
        foreach (var fused in Catalog.Fused)
        {
            var (first, second) = fused.Parents!.Value;
            var reading = Read(SpellCircle.Of(fused));
            foreach (var aspect in Catalog.Base)
                Assert.Equal(aspect == first || aspect == second, Limits(aspect.Id).Favors(reading));
        }

        var canceled = 0;
        foreach (var first in Catalog.Base)
        foreach (var second in Catalog.Base)
        {
            var heart = Catalog.Base.First(a => a != first && a != second);
            var reading = Read(SpellCircle.Of(heart).With(0, new ArcanaOrb(first)).With(1, new ArcanaOrb(second)));
            if (reading.Active.Count > 0) continue;
            canceled++;
            Assert.False(Limits(first.Id).Favors(reading));
            Assert.False(Limits(second.Id).Favors(reading));
        }
        Assert.True(canceled > 0, "no pair of neighbors canceled");
    }

    [Fact]
    public void TheHeldStaffCastsItsFavoriteAtItsOwnPriceAndAPlainOneAtTheListed()
    {
        var favorite = ArcanaRegistry.Require(StaffFixture.Staff("living_staff").Arcana!.Favorite!);
        var circle = SpellCircle.Of(favorite);
        var listed = Read(circle);
        foreach (var name in new[] { "crystal_staff", "living_staff" })
        {
            var inventory = StaffFixture.Holding(name, out var staff, out _);
            Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(inventory, 0, circle, creative: true));
            var ready = CircleCastRules.Ready(inventory)!;
            Assert.Equal(staff.Arcana!.Favorite != null, ready.Cost < listed.Cost);
            Assert.Equal(staff.Arcana.Favorite != null, ready.Power > listed.Power);
        }
    }

    [Fact]
    public void TheTooltipNamesTheFavoriteOfAStaffThatHasOne()
    {
        foreach (var name in new[] { "crystal_staff", "living_staff" })
        {
            var staff = StaffFixture.Staff(name);
            var lines = ItemTooltip.Lines(staff.Id, null);
            Assert.Equal(staff.Arcana!.Favorite != null, lines.Any(l => l.StartsWith("Favors ", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void AnEmptyFavoriteIsRefusedNamingTheFile()
    {
        var arcana = new ItemDefinition.StaffArcanaDefinition { Spells = 1, Ring = 0, Tier = 1, Groups = ["everyday"], Favorite = " " };
        var error = Assert.Throws<InvalidOperationException>(() => StaffArcanaParser.Parse(arcana, "some_staff.json"));
        Assert.Contains("some_staff.json", error.Message);
    }
}
