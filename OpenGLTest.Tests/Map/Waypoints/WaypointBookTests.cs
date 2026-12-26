using System.Linq;
using VoxelEngine.Map.Waypoints;
using Xunit;

namespace VoxelEngine.Tests.Map.Waypoints;

/// <summary>
/// The player's waypoints (<see cref="WaypointBook"/>): a shared one is taken once, each death moves the one death waypoint,
/// which can be deleted but never edited, and a saved book comes back without what no waypoint can be.
/// </summary>
public sealed class WaypointBookTests
{
    private static WaypointShare At(int x, int z, string name = "Home", byte color = 1) => new(name, color, x, 64, z);

    [Fact]
    public void ASharedWaypointIsTakenOnceAndOneOnAnotherBlockToo()
    {
        var book = new WaypointBook();

        Assert.Equal(WaypointAdd.Added, book.AddShared(At(10, -20)));
        // The same block under another name and color is still the same place
        Assert.Equal(WaypointAdd.Known, book.AddShared(At(10, -20, "Base", 3)));
        Assert.Equal(WaypointAdd.Added, book.AddShared(At(11, -20)));

        Assert.Equal(["Home", "Home"], book.Items.Select(w => w.Name));
    }

    [Fact]
    public void ASharedWaypointIsTakenWhereOnlyTheDeathWaypointStands()
    {
        var book = new WaypointBook();
        book.MarkDeath(10, 64, -20, "day 1 12:00");

        Assert.Equal(WaypointAdd.Added, book.AddShared(At(10, -20)));
    }

    [Fact]
    public void EachDeathMovesTheOneDeathWaypoint()
    {
        var book = new WaypointBook();
        book.Create(At(1, 1));
        book.MarkDeath(5, 60, 5, "day 1 12:00");
        var first = book.Death!.Value;
        book.MarkDeath(-7, 30, 9, "day 2 03:15");

        var death = Assert.Single(book.Items, w => w.IsDeath);
        Assert.Equal((-7, 30, 9), (death.X, death.Y, death.Z));
        Assert.Contains("day 2 03:15", death.Name);
        Assert.Null(book.Find(first.Id));
        Assert.Equal(2, book.Items.Count);
    }

    [Fact]
    public void ADeathFarBelowTheWorldStillLeavesItsWaypoint()
    {
        var book = new WaypointBook();
        book.MarkDeath(5, int.MinValue, 5, "day 1 12:00");

        Assert.NotNull(book.Death);
    }

    [Fact]
    public void TheDeathWaypointIsDeletedButNeverEdited()
    {
        var book = new WaypointBook();
        book.MarkDeath(5, 60, 5, "day 1 12:00");
        var death = book.Death!.Value;

        Assert.False(book.Edit(death.Id, "Loot", 2));
        Assert.Equal(death, book.Death);
        Assert.True(book.Delete(death.Id));
        Assert.Empty(book.Items);
    }

    [Fact]
    public void EveryChangeMovesTheVersionAndNothingElseDoes()
    {
        var book = new WaypointBook();
        var version = book.Version;
        bool Moved()
        {
            var moved = book.Version != version;
            version = book.Version;
            return moved;
        }

        book.Create(At(1, 1));
        Assert.True(Moved());
        var id = book.Items[0].Id;
        Assert.True(book.Edit(id, "Farm", 4));
        Assert.True(Moved());
        Assert.True(book.Edit(id, "Farm", 4));
        Assert.False(Moved());
        Assert.Equal(WaypointAdd.Known, book.AddShared(At(1, 1)));
        Assert.False(Moved());
        Assert.False(book.Delete(id + 1));
        Assert.False(Moved());
        book.MarkDeath(0, 0, 0, "day 1 12:00");
        Assert.True(Moved());
        Assert.True(book.Delete(id));
        Assert.True(Moved());
    }

    [Fact]
    public void AFullBookTakesNoMoreButADeathStillMarks()
    {
        var book = new WaypointBook();
        for (var i = 0; i < WaypointConfig.MaxCount; i++) Assert.Equal(WaypointAdd.Added, book.Create(At(i, 0)));

        Assert.Equal(WaypointAdd.Full, book.Create(At(-1, 0)));
        Assert.Equal(WaypointAdd.Full, book.AddShared(At(-1, 0)));
        // One it holds is known, not one too many
        Assert.Equal(WaypointAdd.Known, book.AddShared(At(0, 0)));
        book.MarkDeath(3, 3, 3, "day 1 12:00");
        Assert.NotNull(book.Death);
    }

    [Fact]
    public void ANewWaypointIsOfferedANameNoOtherOneHas()
    {
        var book = new WaypointBook();
        var first = book.NextName();
        book.Create(At(1, 1, first));
        var second = book.NextName();
        book.Create(At(2, 2, second));

        Assert.NotEqual(first, second);
        book.Delete(book.Items[0].Id);
        Assert.Equal(first, book.NextName());
    }

    [Fact]
    public void ARestoredBookDropsWhatNoWaypointCanBeAndKeepsTheLastDeath()
    {
        var book = new WaypointBook();
        book.Create(At(9, 9, "Old"));
        book.Restore([
            new Waypoint(0, "Home", 1, 1, 64, 1),
            new Waypoint(0, "   ", 1, 2, 64, 2),
            new Waypoint(0, "Far", 1, int.MaxValue, 64, 2),
            new Waypoint(0, "Odd color", byte.MaxValue, 3, 64, 3),
            new Waypoint(0, "Death, day 1", 0, 4, 64, 4, IsDeath: true),
            new Waypoint(0, "Death, day 2", 0, 5, 64, 5, IsDeath: true),
        ]);

        Assert.Equal(["Home", "Death, day 2"], book.Items.Select(w => w.Name));
        Assert.Equal(book.Items.Count, book.Items.Select(w => w.Id).Distinct().Count());
    }
}
