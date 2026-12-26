using System.Linq;
using System.Numerics;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI;
using VoxelEngine.UI.Waypoints;
using Xunit;

namespace VoxelEngine.Tests.UI.Waypoints;

/// <summary>
/// The waypoint popup and list (<see cref="WaypointView"/>, <see cref="WaypointLayout"/>): the popup makes or edits, the X
/// deletes on its second click only, the list is searched and sorted by distance, Escape steps back page by page, and a click
/// lands on what was drawn there.
/// </summary>
public sealed class WaypointViewTests
{
    private static readonly Vector2 Canvas = UiCanvas.ReferenceSize;

    private static WaypointBook Book(params (string Name, int X)[] waypoints)
    {
        var book = new WaypointBook();
        foreach (var (name, x) in waypoints) book.Create(new WaypointShare(name, 0, x, 0, 0));
        return book;
    }

    private static void Refresh(WaypointView view, WaypointBook book) =>
        view.Refresh(book, Vector3.Zero, (_, _, _) => WaystoneRealm.Surface);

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

    [Fact]
    public void AnEmptyNameIsNotConfirmedAndACanceledPopupChangesNothing()
    {
        var book = new WaypointBook();
        var view = new WaypointView();
        view.BeginCreate(book, 1, 2, 3);
        view.Name.Set("  ");

        Assert.False(view.Confirm(book));
        Assert.Equal(WaypointPage.Edit, view.Page);
        Assert.True(view.Back());
        Assert.False(view.IsOpen);
        Assert.Empty(book.Items);
    }

    [Fact]
    public void ThePencilEditsNameAndColorAndGoesBackToTheList()
    {
        var book = Book(("Home", 5));
        var view = new WaypointView();
        view.OpenList();
        Assert.True(view.BeginEdit(book, book.Items[0].Id));
        view.Name.Set("Base");
        view.Color = 6;
        Assert.True(view.Confirm(book));

        Assert.Equal(WaypointPage.List, view.Page);
        var edited = Assert.Single(book.Items);
        Assert.Equal(new WaypointShare("Base", 6, 5, 0, 0), edited.Share);
    }

    [Fact]
    public void TheDeathWaypointOpensNoPopup()
    {
        var book = new WaypointBook();
        book.MarkDeath(1, 2, 3, "day 1 12:00");
        var view = new WaypointView();
        view.OpenList();

        Assert.False(view.BeginEdit(book, book.Death!.Value.Id));
        Assert.Equal(WaypointPage.List, view.Page);
    }

    [Fact]
    public void AWaypointGoesOnTheSecondClickOfItsOwnX()
    {
        var book = Book(("A", 1), ("B", 2));
        var view = new WaypointView();
        view.OpenList();
        var (a, b) = (book.Items[0].Id, book.Items[1].Id);

        view.ClickDelete(book, a);
        view.ClickDelete(book, b);
        Assert.Equal(2, book.Items.Count);
        view.ClickDelete(book, b);
        Assert.Equal(["A"], book.Items.Select(w => w.Name));
        Assert.Null(view.Armed);
    }

    [Fact]
    public void TheListIsNearestFirstAndSearchedByName()
    {
        var book = Book(("Far farm", -900), ("Home", 10), ("Near FARM", 40));
        var view = new WaypointView();
        view.OpenList();
        Refresh(view, book);
        Assert.Equal(["Home", "Near FARM", "Far farm"], view.Rows.Select(r => r.Waypoint.Name));

        view.Listing.SearchFocused = true;
        foreach (var c in "farm") view.Listing.Type(c);
        Refresh(view, book);
        Assert.Equal(["Near FARM", "Far farm"], view.Rows.Select(r => r.Waypoint.Name));
    }

    [Fact]
    public void EscapeLeavesTheSearchThenTheListThenNothingIsLeft()
    {
        var view = new WaypointView();
        view.OpenList();
        view.Listing.SearchFocused = true;

        Assert.True(view.Back());
        Assert.Equal(WaypointPage.List, view.Page);
        Assert.False(view.HasFocusedField);
        Assert.True(view.Back());
        Assert.False(view.IsOpen);
        Assert.False(view.Back());
    }

    [Fact]
    public void ARowsButtonsAreHitWhereTheyAreDrawnAndTheDeathRowHasOnlyTheX()
    {
        var book = Book(("Home", 100));
        book.MarkDeath(1, 0, 0, "day 1 12:00");
        var view = new WaypointView();
        view.OpenList();
        Refresh(view, book);
        WaypointHit Hit(Vector2 at) => WaypointLayout.HitAt(WaypointPage.List, at, Canvas, view.Rows, 0f);

        var death = WaypointLayout.ListLayout(Canvas).RowRect(0, 0f);
        var home = WaypointLayout.ListLayout(Canvas).RowRect(1, 0f);
        Assert.Equal(new WaypointHit(WaypointHitKind.Delete, 0), Hit(WaypointLayout.DeleteButton(death).Center));
        Assert.Equal(new WaypointHit(WaypointHitKind.Row, 0), Hit(WaypointLayout.EditButton(death).Center));
        Assert.Equal(new WaypointHit(WaypointHitKind.Row, 0), Hit(WaypointLayout.ShareButton(death).Center));
        Assert.Equal(new WaypointHit(WaypointHitKind.Delete, 1), Hit(WaypointLayout.DeleteButton(home).Center));
        Assert.Equal(new WaypointHit(WaypointHitKind.Edit, 1), Hit(WaypointLayout.EditButton(home).Center));
        Assert.Equal(new WaypointHit(WaypointHitKind.Share, 1), Hit(WaypointLayout.ShareButton(home).Center));
        Assert.Equal(new WaypointHit(WaypointHitKind.Row, 1), Hit(new Vector2(home.Left + 4f, home.Center.Y)));
        Assert.Equal(WaypointHitKind.Search, Hit(WaypointLayout.ListLayout(Canvas).SearchBox.Center).Kind);
        Assert.Equal(WaypointHitKind.Outside, Hit(Vector2.Zero).Kind);
    }

    [Fact]
    public void ThePopupsControlsAreHitWhereTheyAreDrawnAndInsideIt()
    {
        WaypointHit Hit(Vector2 at) => WaypointLayout.HitAt(WaypointPage.Edit, at, Canvas, [], 0f);
        var popup = WaypointLayout.Popup(Canvas);

        Assert.Equal(WaypointHitKind.Ok, Hit(WaypointLayout.OkButton(Canvas).Center).Kind);
        Assert.Equal(WaypointHitKind.Cancel, Hit(WaypointLayout.CancelButton(Canvas).Center).Kind);
        for (var i = 0; i < WaypointPalette.Count; i++)
        {
            var swatch = WaypointLayout.Swatch(Canvas, i);
            Assert.Equal(new WaypointHit(WaypointHitKind.Color, i), Hit(swatch.Center));
            Assert.True(swatch.Left > popup.Left && swatch.Right < popup.Right);
        }
        Assert.Equal(WaypointHitKind.Outside, Hit(Vector2.Zero).Kind);
    }
}
