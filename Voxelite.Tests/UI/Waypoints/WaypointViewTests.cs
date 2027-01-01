using VoxelEngine.Map.Waypoints;
using VoxelEngine.UI.Waypoints;
using Xunit;

namespace VoxelEngine.Tests.UI.Waypoints;

/// <summary>The waypoint popup and list (<see cref="WaypointView"/>, <see cref="WaypointLayout"/>).</summary>
public sealed class WaypointViewTests
{
    [Fact]
    public void ThePopupMakesAWaypointAtItsBlockUnderTheTypedName()
    {
        var book = new WaypointBook();
        var view = new WaypointView();
        view.BeginCreate(book, 12, 70, -34);
        Assert.True(view.HasFocusedField && view.CanConfirm);
        // The suggested name is selected, so typing replaces it
        foreach (var c in "Farm") view.Name.TryAppend(c);
        view.Color = 3;

        Assert.True(view.Confirm(book));
        Assert.False(view.IsOpen);
        var made = Assert.Single(book.Items);
        Assert.Equal(new WaypointShare("Farm", 3, 12, 70, -34), made.Share);
    }
}
