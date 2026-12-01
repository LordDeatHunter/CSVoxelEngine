using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.SpellBuilder;
using Xunit;

namespace VoxelEngine.Tests.UI.SpellBuilder;

/// <summary>
/// The spell workbench's geometry (<see cref="SpellBuilderLayout"/>): everything drawn is hit at its center,
/// the sockets never overlap and stay on the panel whatever the staff's reagent sockets, the circle takes a
/// drop between them, and nothing is hit that is not shown.
/// </summary>
public class SpellBuilderLayoutTests
{
    private static readonly Vector2 Canvas = new(1920f, 1080f);

    private static SpellBuilderHit Hit(Vector2 point, int tiles = SpellBuilderLayout.TilesPerShelf, int slots = 4,
        int stages = 3, int reagentTiles = SpellBuilderLayout.MaxReagentTiles, int sockets = 3) =>
        SpellBuilderLayout.HitAt(point, Canvas, _ => tiles, slots, stages, reagentTiles, sockets);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(SpellConfig.MaxReagentSockets)]
    public void EverySocketIsHitAtItsCenterAndNoTwoOverlap(int sockets)
    {
        var all = new List<(Vector2 Center, float Radius)>();
        foreach (var kind in Enum.GetValues<SpellSocketKind>())
        {
            for (var index = 0; index < SpellBuilderLayout.SocketCount(kind, sockets); index++)
            {
                var center = SpellBuilderLayout.SocketCenter(kind, index, sockets, Canvas);
                Assert.Equal(new SpellBuilderHit(SpellBuilderHitKind.Socket, (int)kind, index), Hit(center, sockets: sockets));
                all.Add((center, SpellBuilderLayout.SocketSize(kind) * 0.5f));
            }
        }

        for (var i = 0; i < all.Count; i++)
        for (var j = 0; j < i; j++)
            Assert.True(Vector2.Distance(all[i].Center, all[j].Center) >= all[i].Radius + all[j].Radius,
                $"sockets {j} and {i} overlap with {sockets} reagent sockets");

        var panel = SpellBuilderLayout.PanelRect(Canvas);
        Assert.All(all, s => Assert.True(
            s.Center.X - s.Radius >= panel.Left && s.Center.X + s.Radius <= panel.Right
            && s.Center.Y - s.Radius >= panel.Top && s.Center.Y + s.Radius <= panel.Bottom));
    }

    [Fact]
    public void EveryTileChipSlotAndButtonIsHitAtItsCenter()
    {
        for (var shelf = 0; shelf < SpellBuilderCatalog.Shelves.Length; shelf++)
        for (var index = 0; index < SpellBuilderLayout.TilesPerShelf; index++)
            Assert.Equal(new SpellBuilderHit(SpellBuilderHitKind.Part, shelf, index),
                Hit(SpellBuilderLayout.ShelfTileRect(shelf, index, Canvas).Center));

        for (var stage = 0; stage < 3; stage++)
            Assert.Equal(new SpellBuilderHit(SpellBuilderHitKind.Stage, Index: stage),
                Hit(SpellBuilderLayout.StageChipRect(stage, 3, Canvas).Center));
        for (var tile = 0; tile < SpellBuilderLayout.MaxReagentTiles; tile++)
            Assert.Equal(new SpellBuilderHit(SpellBuilderHitKind.Reagent, Index: tile),
                Hit(SpellBuilderLayout.ReagentTileRect(tile, Canvas).Center));
        for (var slots = 1; slots <= SpellConfig.StaffMaxSlots; slots++)
        for (var slot = 0; slot < slots; slot++)
            Assert.Equal(new SpellBuilderHit(SpellBuilderHitKind.Slot, Index: slot),
                Hit(SpellBuilderLayout.SlotRect(slot, slots, Canvas).Center, slots: slots));

        Assert.Equal(SpellBuilderHitKind.Bind, Hit(SpellBuilderLayout.BindRect(Canvas).Center).Kind);
        Assert.Equal(SpellBuilderHitKind.Clear, Hit(SpellBuilderLayout.ClearRect(Canvas).Center).Kind);
    }

    [Fact]
    public void OnlyWhatIsShownIsHit()
    {
        var tile = SpellBuilderLayout.ShelfTileRect(1, 3, Canvas).Center;
        Assert.Equal(SpellBuilderHitKind.Panel, Hit(tile, tiles: 3).Kind);

        var chip = SpellBuilderLayout.StageChipRect(0, 1, Canvas).Center;
        Assert.NotEqual(SpellBuilderHitKind.Stage, Hit(chip, stages: 1).Kind);

        var reagent = SpellBuilderLayout.ReagentTileRect(2, Canvas).Center;
        Assert.NotEqual(SpellBuilderHitKind.Reagent, Hit(reagent, reagentTiles: 2).Kind);

        Assert.Equal(SpellBuilderHitKind.None, Hit(Vector2.Zero).Kind);
        Assert.Equal(SpellBuilderHitKind.None, Hit(Canvas).Kind);
    }

    [Fact]
    public void AScrolledShelfHitsTheTileItShowsAndNothingPastItsEnd()
    {
        const int tiles = SpellBuilderLayout.TilesPerShelf + 3;
        var maxRow = SpellBuilderLayout.MaxShelfRow(tiles);
        Assert.True(maxRow > 0);
        Assert.Equal(0, SpellBuilderLayout.MaxShelfRow(SpellBuilderLayout.TilesPerShelf));

        var place = SpellBuilderLayout.ShelfTileRect(2, 0, Canvas).Center;
        var scrolled = SpellBuilderLayout.HitAt(place, Canvas, _ => tiles, 4, 3, 0, 3, _ => maxRow);
        Assert.Equal(new SpellBuilderHit(SpellBuilderHitKind.Part, 2, SpellBuilderLayout.FirstShelfTile(maxRow)), scrolled);

        // At the last row, the visible places past the shelf's last tile hit nothing
        var shown = tiles - SpellBuilderLayout.FirstShelfTile(maxRow);
        for (var index = shown; index < SpellBuilderLayout.TilesPerShelf; index++)
            Assert.NotEqual(SpellBuilderHitKind.Part, SpellBuilderLayout.HitAt(
                SpellBuilderLayout.ShelfTileRect(2, index, Canvas).Center, Canvas, _ => tiles, 4, 3, 0, 3, _ => maxRow).Kind);
    }

    [Fact]
    public void TheWheelFindsTheShelfUnderItsTilesAndTrack()
    {
        for (var shelf = 0; shelf < SpellBuilderCatalog.Shelves.Length; shelf++)
        {
            Assert.Equal(shelf, SpellBuilderLayout.ShelfAt(SpellBuilderLayout.ShelfTileRect(shelf, 5, Canvas).Center, Canvas));
            Assert.Equal(shelf, SpellBuilderLayout.ShelfAt(SpellBuilderLayout.ShelfTrack(shelf, Canvas).Center, Canvas));
            Assert.True(SpellBuilderLayout.ShelfTrack(shelf, Canvas).Right
                        < SpellBuilderLayout.CircleCenter(Canvas).X - SpellBuilderLayout.OuterRadius);
        }
        Assert.Null(SpellBuilderLayout.ShelfAt(SpellBuilderLayout.CircleCenter(Canvas), Canvas));
    }

    [Fact]
    public void TheCircleTakesADropBetweenItsSocketsAndNothingOutsideIt()
    {
        var center = SpellBuilderLayout.CircleCenter(Canvas);
        // Between the middle socket and the inner ring, off every spoke socket
        var between = center + new Vector2(0.71f, 0.71f) * (SpellBuilderLayout.ElementSocket * 0.5f + 12f);
        Assert.Equal(SpellBuilderHitKind.Circle, Hit(between).Kind);
        Assert.True(SpellBuilderLayout.OnCircle(center, Canvas));

        var beyond = center + new Vector2(SpellBuilderLayout.OuterRadius + SpellBuilderLayout.DropMargin + 5f, 0f);
        Assert.False(SpellBuilderLayout.OnCircle(beyond, Canvas));
        Assert.NotEqual(SpellBuilderHitKind.Circle, Hit(beyond).Kind);
        Assert.False(SpellBuilderLayout.OnCircle(SpellBuilderLayout.ShelfTileRect(0, 0, Canvas).Center, Canvas));
        Assert.False(SpellBuilderLayout.OnCircle(SpellBuilderLayout.BindRect(Canvas).Center, Canvas));
    }

    [Fact]
    public void TheShelvesAndTheReagentsStayOnThePanel()
    {
        var panel = SpellBuilderLayout.PanelRect(Canvas);
        var last = SpellBuilderLayout.ShelfTileRect(SpellBuilderCatalog.Shelves.Length - 1,
            SpellBuilderLayout.TilesPerShelf - 1, Canvas);
        Assert.True(last.Bottom <= panel.Bottom && last.Left >= panel.Left);

        var reagent = SpellBuilderLayout.ReagentTileRect(SpellBuilderLayout.MaxReagentTiles - 1, Canvas);
        Assert.True(reagent.Bottom <= panel.Bottom);
        Assert.True(reagent.Right <= SpellBuilderLayout.ClearRect(Canvas).Left);
        Assert.True(SpellBuilderLayout.ReagentTileRect(0, Canvas).Top
                    >= SpellBuilderLayout.CircleCenter(Canvas).Y + SpellBuilderLayout.OuterRadius);
    }
}
