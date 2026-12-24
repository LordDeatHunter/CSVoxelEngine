using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.UI.Circle;
using Xunit;

namespace VoxelEngine.Tests.UI.Circle;

/// <summary>
/// The circle screen's draft (<see cref="CircleScreenView"/>): orbs go only into the places the held staff opens and
/// only of learned aspects, a move swaps, and BIND over a used slot asks exactly once.
/// </summary>
public sealed class CircleScreenViewTests
{
    public CircleScreenViewTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static StaffArcanaLimits Limits(string staff) => ((StaffItem)ContentRegistry.RequireItem(staff)).Arcana!;

    private static ArcanaStudy KnowingAll()
    {
        var study = new ArcanaStudy();
        study.Import(new ArcanaSaveData { Learned = Catalog.Base.Select(a => a.Id).ToList() });
        return study;
    }

    private static ArcanaOrb Orb(int index) => new(Catalog.Base[index]);

    [Fact]
    public void AnOrbGoesOnlyIntoAPlaceTheStaffOpens()
    {
        foreach (var staff in new[] { "wooden_staff", "crystal_staff" })
        {
            var limits = Limits(staff);
            var view = new CircleScreenView();
            Assert.True(view.Put(Orb(0), CirclePlaces.Heart, limits, KnowingAll(), false));
            for (var place = 0; place < view.Circle.Ring.Count; place++)
            {
                var open = place < limits.RingPlaces;
                Assert.Equal(open, view.Put(Orb(1), place, limits, KnowingAll(), false));
                Assert.Equal(open, view.At(place) != null);
                // A refusal says why
                Assert.Equal(open, view.Notice == null);
            }
        }
        // No staff, no place at all
        var bare = new CircleScreenView();
        Assert.False(bare.Put(Orb(0), CirclePlaces.Heart, null, KnowingAll(), false));
        Assert.NotNull(bare.Notice);
    }

    [Fact]
    public void AnUnlearnedAspectIsRefusedUnlessCreative()
    {
        var limits = Limits("crystal_staff");
        var view = new CircleScreenView();
        Assert.False(view.Put(Orb(0), CirclePlaces.Heart, limits, new ArcanaStudy(), false));
        Assert.Contains(Orb(0).Aspect.Name, view.Notice);
        Assert.Null(view.At(CirclePlaces.Heart));
        Assert.True(view.Put(Orb(0), CirclePlaces.Heart, limits, new ArcanaStudy(), creative: true));
    }

    [Fact]
    public void TheFirstFreePlaceIsTheHeartThenTheOpenRingAndAFullCircleTakesNoMore()
    {
        var limits = Limits("wooden_staff");
        var view = new CircleScreenView();
        var study = KnowingAll();
        Assert.True(view.PutFirstFree(Orb(0), limits, study, false));
        Assert.Equal(Orb(0), view.At(CirclePlaces.Heart));
        for (var i = 0; i < limits.RingPlaces; i++) Assert.True(view.PutFirstFree(Orb(1), limits, study, false));
        var full = view.Circle;
        Assert.False(view.PutFirstFree(Orb(2), limits, study, false));
        Assert.Equal(full, view.Circle);
        Assert.Equal(limits.RingPlaces, view.Circle.RingCount);
    }

    [Fact]
    public void AMoveSwapsTheTwoPlacesAndTakingAnOrbEmptiesItsPlace()
    {
        var limits = Limits("crystal_staff");
        var view = new CircleScreenView();
        var study = KnowingAll();
        view.Put(Orb(0), CirclePlaces.Heart, limits, study, false);
        view.Put(Orb(1), 2, limits, study, false);

        Assert.True(view.Move(2, CirclePlaces.Heart, limits));
        Assert.Equal(Orb(1), view.At(CirclePlaces.Heart));
        Assert.Equal(Orb(0), view.At(2));

        Assert.True(view.Move(2, 0, limits));
        Assert.Null(view.At(2));
        Assert.Equal(Orb(0), view.At(0));

        view.Take(0);
        Assert.Null(view.At(0));
        Assert.Single(view.Circle.Orbs);
    }

    [Fact]
    public void BindOverAUsedSlotAsksOnceAndAnyChangeDropsTheQuestion()
    {
        var limits = Limits("crystal_staff");
        var view = new CircleScreenView();
        var study = KnowingAll();
        view.Put(Orb(0), CirclePlaces.Heart, limits, study, false);

        // A free slot binds at once
        Assert.Equal(CircleBindStep.Bind, view.PressBind(CircleVerdict.Ok, slotUsed: false));
        // A used one asks, and the next press binds
        Assert.Equal(CircleBindStep.Asked, view.PressBind(CircleVerdict.Ok, slotUsed: true));
        Assert.True(view.Confirming);
        Assert.NotNull(view.Notice);
        Assert.Equal(CircleBindStep.Bind, view.PressBind(CircleVerdict.Ok, slotUsed: true));
        Assert.False(view.Confirming);

        // Changing the circle after the question means it is asked again
        Assert.Equal(CircleBindStep.Asked, view.PressBind(CircleVerdict.Ok, slotUsed: true));
        view.Put(Orb(1), 0, limits, study, false);
        Assert.False(view.Confirming);
        Assert.Equal(CircleBindStep.Asked, view.PressBind(CircleVerdict.Ok, slotUsed: true));

        // A refusal never asks and says why
        foreach (var verdict in System.Enum.GetValues<CircleVerdict>().Where(v => v != CircleVerdict.Ok))
        {
            Assert.Equal(CircleBindStep.Refused, view.PressBind(verdict, slotUsed: true));
            Assert.False(view.Confirming);
            Assert.Equal(SpellText.Verdict(verdict), view.Notice);
        }
    }
}
