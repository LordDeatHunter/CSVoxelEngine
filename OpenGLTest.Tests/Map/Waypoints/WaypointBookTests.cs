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
