using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>
/// The rules of the break that ends the loading screen (<see cref="LoadingMosaic"/>): the picture is whole until it
/// starts, its tiles cover it exactly, the break runs from the middle outward with the seams lighting first, a tile
/// only ever leaves, and nothing of the picture is left at the end.
/// </summary>
public sealed class LoadingMosaicTests
{
    public static TheoryData<float, float> Canvases => new()
    {
        { 1920f, 1080f }, { 1280f, 720f }, { 2560f, 1080f }, { 800f, 600f }, { 600f, 900f },
    };

    private static IEnumerable<(int Column, int Row)> Tiles(MosaicGrid grid) =>
        from row in Enumerable.Range(0, grid.Rows)
        from column in Enumerable.Range(0, grid.Columns)
        select (column, row);

    [Theory]
    [MemberData(nameof(Canvases))]
    public void ThePictureIsWholeUntilTheBreakStarts(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var grid = LoadingMosaic.GridFor(canvas);

        Assert.True(grid.Count > 1);
        Assert.Equal(1f, LoadingMosaic.CardAlpha(0f));
        foreach (var (column, row) in Tiles(grid))
            Assert.True(LoadingMosaic.Piece(grid, column, row, canvas, 0f).IsInPlace);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void NothingOfThePictureIsLeftAtTheEnd(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var grid = LoadingMosaic.GridFor(canvas);

        Assert.Equal(0f, LoadingMosaic.CardAlpha(1f));
        foreach (var (column, row) in Tiles(grid))
        {
            Assert.True(LoadingMosaic.Piece(grid, column, row, canvas, 1f).IsGone);
            // A clock that ran over is still the end
            Assert.True(LoadingMosaic.Piece(grid, column, row, canvas, 1.5f).IsGone);
        }
    }

    /// <summary>The tiles share their corners, none is turned inside out and together they are exactly the picture:
    /// no gap shows the game before the break and no part of the picture is drawn twice.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheTilesCoverThePictureExactly(float width, float height)
    {
        var grid = LoadingMosaic.GridFor(new Vector2(width, height));

        for (var row = 0; row <= grid.Rows; row++)
        {
            Assert.Equal(0f, LoadingMosaic.Corner(grid, 0, row).X);
            Assert.Equal(1f, LoadingMosaic.Corner(grid, grid.Columns, row).X);
        }
        for (var column = 0; column <= grid.Columns; column++)
        {
            Assert.Equal(0f, LoadingMosaic.Corner(grid, column, 0).Y);
            Assert.Equal(1f, LoadingMosaic.Corner(grid, column, grid.Rows).Y);
        }

        var area = 0f;
        foreach (var (column, row) in Tiles(grid))
        {
            Vector2[] ring =
            [
                LoadingMosaic.Corner(grid, column, row), LoadingMosaic.Corner(grid, column + 1, row),
                LoadingMosaic.Corner(grid, column + 1, row + 1), LoadingMosaic.Corner(grid, column, row + 1),
            ];
            for (var i = 0; i < 4; i++)
            {
                var a = ring[(i + 1) % 4] - ring[i];
                var b = ring[(i + 2) % 4] - ring[(i + 1) % 4];
                // Every turn of the outline goes the same way: a convex tile, not folded over
                Assert.True(a.X * b.Y - a.Y * b.X > 0f);
                area += (ring[i].X * ring[(i + 1) % 4].Y - ring[(i + 1) % 4].X * ring[i].Y) * 0.5f;
            }
        }
        Assert.Equal(1f, area, 3);
    }

    [Fact]
    public void SomeTilesAreUneven()
    {
        var grid = LoadingMosaic.GridFor(new Vector2(1920f, 1080f));
        var even = new Vector2(3f / grid.Columns, 2f / grid.Rows);

        Assert.NotEqual(even, LoadingMosaic.Corner(grid, 3, 2));
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheBreakRunsFromTheMiddleOutward(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var grid = LoadingMosaic.GridFor(canvas);
        float Release(int column, int row) => LoadingMosaic.ReleaseAt(grid, column, row);

        var middle = Release(grid.Columns / 2, grid.Rows / 2);
        foreach (var (column, row) in new[] { (0, 0), (grid.Columns - 1, 0), (0, grid.Rows - 1), (grid.Columns - 1, grid.Rows - 1) })
            Assert.True(middle < Release(column, row));

        foreach (var (column, row) in Tiles(grid))
        {
            var release = Release(column, row);
            // Nothing lets go at once, and every tile has its whole flight before the break is over
            Assert.True(release > 0f);
            Assert.True(release + LoadingMosaic.FlightShare <= 1f + 1e-5f);
        }
    }

    /// <summary>The crack is seen before anything moves: a tile's seams are lit while it still sits in its place.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void ATilesSeamsLightUpBeforeItComesLoose(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var grid = LoadingMosaic.GridFor(canvas);

        foreach (var (column, row) in Tiles(grid))
        {
            var release = LoadingMosaic.ReleaseAt(grid, column, row);
            var before = LoadingMosaic.Piece(grid, column, row, canvas, release * 0.9f);
            Assert.Equal(Vector2.Zero, before.Offset);
            Assert.Equal(1f, before.Scale);
            Assert.True(before.Seam > 0f);
            Assert.False(before.IsInPlace);
        }
    }

    /// <summary>A tile never comes back: once loose it stays loose, it never grows again, and its seams' glow is gone
    /// by the time it is.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void ATileOnlyEverLeaves(float width, float height)
    {
        var canvas = new Vector2(width, height);
        var grid = LoadingMosaic.GridFor(canvas);
        const int steps = 120;

        foreach (var (column, row) in Tiles(grid))
        {
            var previous = LoadingMosaic.Piece(grid, column, row, canvas, 0f);
            var wasLoose = false;
            for (var i = 1; i <= steps; i++)
            {
                var piece = LoadingMosaic.Piece(grid, column, row, canvas, i / (float)steps);
                var loose = piece.Offset != Vector2.Zero;
                Assert.True(piece.Scale <= previous.Scale);
                Assert.True(loose || !wasLoose);
                Assert.InRange(piece.Seam, 0f, 1f);
                Assert.InRange(piece.Edge, 0f, 1f);
                wasLoose = loose;
                previous = piece;
            }
            Assert.Equal(0f, previous.Seam);
        }
    }

    [Fact]
    public void TheCardIsGoneBeforeTheLastTileLetsGo()
    {
        var grid = LoadingMosaic.GridFor(new Vector2(1920f, 1080f));
        var last = Tiles(grid).Max(tile => LoadingMosaic.ReleaseAt(grid, tile.Column, tile.Row));

        var previous = 1f;
        for (var i = 0; i <= 100; i++)
        {
            var alpha = LoadingMosaic.CardAlpha(i / 100f);
            Assert.True(alpha <= previous);
            previous = alpha;
        }
        Assert.Equal(0f, LoadingMosaic.CardAlpha(last));
    }
}
