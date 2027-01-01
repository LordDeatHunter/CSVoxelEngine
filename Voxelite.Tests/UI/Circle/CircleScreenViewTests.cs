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
}
