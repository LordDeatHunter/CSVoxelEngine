using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>
/// The rules of the reveal that ends the loading screen (<see cref="LoadingMosaic"/>, <see cref="MosaicPattern"/>): the
/// picture is whole until it starts, its tiles go in place in batches that overlap and are each scattered over the
/// whole picture, a tile only ever shrinks, and nothing of the picture is left at the end.
/// </summary>
public sealed class LoadingMosaicTests
{
    public static TheoryData<float, float> Canvases => new()
    {
        { 1920f, 1080f }, { 1280f, 720f }, { 2560f, 1080f }, { 800f, 600f }, { 600f, 900f },
    };

    private static MosaicPattern PatternFor(float width, float height) =>
        new(LoadingMosaic.GridFor(new Vector2(width, height)));

    private static IEnumerable<(int Column, int Row)> Tiles(MosaicGrid grid) =>
        from row in Enumerable.Range(0, grid.Rows)
        from column in Enumerable.Range(0, grid.Columns)
        select (column, row);

    [Theory]
    [MemberData(nameof(Canvases))]
    public void ThePictureIsWholeUntilTheRevealStarts(float width, float height)
    {
        var pattern = PatternFor(width, height);

        Assert.True(pattern.Grid.Count > 1);
        Assert.Equal(1f, LoadingMosaic.CardAlpha(0f));
        foreach (var (column, row) in Tiles(pattern.Grid))
            Assert.True(pattern.Piece(column, row, 0f).IsInPlace);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void EveryTileIsGoneAtTheEnd(float width, float height)
    {
        var pattern = PatternFor(width, height);

        Assert.Equal(0f, LoadingMosaic.CardAlpha(1f));
        foreach (var (column, row) in Tiles(pattern.Grid))
            Assert.True(pattern.Piece(column, row, 1f).IsGone);
    }

    /// <summary>The tiles are near-square whatever the window's shape.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheTilesAreNearSquare(float width, float height)
    {
        var grid = LoadingMosaic.GridFor(new Vector2(width, height));
        var aspect = width / grid.Columns / (height / grid.Rows);

        Assert.InRange(aspect, 0.9f, 1.1f);
    }

    /// <summary>The card has faded before the first tile starts to go, so the picture never loses a tile under it.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheCardIsGoneBeforeTheFirstTileGoes(float width, float height)
    {
        var pattern = PatternFor(width, height);
        var first = Tiles(pattern.Grid).Min(tile => pattern.StartAt(tile.Column, tile.Row));

        Assert.Equal(0f, LoadingMosaic.CardAlpha(first));
        Assert.True(first > 0f);
    }

    /// <summary>A tile only ever shrinks: once it started to go it never grows back.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void ATileOnlyEverShrinks(float width, float height)
    {
        var pattern = PatternFor(width, height);

        foreach (var (column, row) in Tiles(pattern.Grid))
        {
            var last = 1f;
            for (var step = 0; step <= 200; step++)
            {
                var scale = pattern.Piece(column, row, step / 200f).Scale;
                Assert.True(scale <= last);
                last = scale;
            }
        }
    }

    /// <summary>A tile goes quickly: a small part of the whole reveal, the same for every tile.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void EveryTileGoesWithinTheSameShortTime(float width, float height)
    {
        var pattern = PatternFor(width, height);

        foreach (var (column, row) in Tiles(pattern.Grid))
        {
            var start = pattern.StartAt(column, row);
            var end = start + LoadingMosaicConfig.TileShare;
            Assert.True(end <= 1f);
            Assert.True(pattern.Piece(column, row, start).IsInPlace);
            Assert.True(pattern.Piece(column, row, end).IsGone);
        }
        Assert.True(LoadingMosaicConfig.TileShare < 0.25f);
    }

    /// <summary>The batches go one after another, each starting before the one before it has finished, and inside a
    /// batch the tiles do not all start at once.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheBatchesGoInOrderAndOverlap(float width, float height)
    {
        var pattern = PatternFor(width, height);
        var batches = Tiles(pattern.Grid)
            .GroupBy(tile => pattern.BatchOf(tile.Column, tile.Row))
            .OrderBy(batch => batch.Key)
            .Select(batch => batch.Select(tile => pattern.StartAt(tile.Column, tile.Row)).ToList())
            .ToList();

        Assert.Equal(LoadingMosaic.BatchCount, batches.Count);
        for (var i = 1; i < batches.Count; i++)
        {
            Assert.True(batches[i].Min() > batches[i - 1].Min());
            Assert.True(batches[i].Min() < batches[i - 1].Max() + LoadingMosaicConfig.TileShare);
        }
        Assert.All(batches.Where(batch => batch.Count > 3), batch => Assert.True(batch.Max() > batch.Min()));
    }

    /// <summary>Few tiles go first and last, most in the middle.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheMiddleBatchesAreTheBigOnes(float width, float height)
    {
        var pattern = PatternFor(width, height);
        var sizes = new int[LoadingMosaic.BatchCount];
        foreach (var (column, row) in Tiles(pattern.Grid))
            sizes[pattern.BatchOf(column, row)]++;

        var biggest = Array.IndexOf(sizes, sizes.Max());
        Assert.InRange(biggest, 1, sizes.Length - 2);
        Assert.True(sizes[0] < sizes[biggest] / 2);
        Assert.True(sizes[^1] < sizes[biggest] / 2);
        Assert.All(sizes, size => Assert.True(size > 0));
    }

    /// <summary>
    /// A batch is scattered over the whole picture, not gathered into a front or a clump: every quarter of the picture
    /// holds about its share of each larger batch, and far fewer of a batch's tiles touch each other than a random
    /// pick of as many tiles would.
    /// </summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void EveryBatchIsScatteredOverTheWholePicture(float width, float height)
    {
        var pattern = PatternFor(width, height);
        var grid = pattern.Grid;

        foreach (var batch in Tiles(grid).GroupBy(tile => pattern.BatchOf(tile.Column, tile.Row)))
        {
            var tiles = batch.ToHashSet();
            if (tiles.Count < 40) continue;

            var quarters = new int[4];
            foreach (var (column, row) in tiles)
                quarters[(column * 2 / grid.Columns) + 2 * (row * 2 / grid.Rows)]++;
            Assert.All(quarters, count => Assert.InRange(count, tiles.Count / 8, tiles.Count / 2));

            // Each tile's right and lower neighbor: a random pick has share * count such pairs per direction
            var touching = tiles.Count(tile => tiles.Contains((tile.Column + 1, tile.Row)))
                           + tiles.Count(tile => tiles.Contains((tile.Column, tile.Row + 1)));
            var byChance = 2f * tiles.Count * tiles.Count / grid.Count;
            Assert.True(touching < byChance * 0.6f, $"batch {batch.Key}: {touching} touching, {byChance:0} by chance");
        }
    }

    /// <summary>No batch lines up as rows, columns or a checkerboard: no line of the grid and neither color of the
    /// checkerboard holds much more than its share of a batch.</summary>
    [Fact]
    public void NoBatchFormsRowsOrACheckerboard()
    {
        var pattern = PatternFor(1920f, 1080f);
        var grid = pattern.Grid;

        foreach (var batch in Tiles(grid).GroupBy(tile => pattern.BatchOf(tile.Column, tile.Row)))
        {
            var tiles = batch.ToList();
            if (tiles.Count < 40) continue;

            var share = tiles.Count / (float)grid.Count;
            Assert.All(tiles.GroupBy(tile => tile.Row), line => Assert.True(line.Count() <= share * grid.Columns * 2f + 2f));
            Assert.All(tiles.GroupBy(tile => tile.Column), line => Assert.True(line.Count() <= share * grid.Rows * 2f + 2f));
            var even = tiles.Count(tile => (tile.Column + tile.Row) % 2 == 0);
            Assert.InRange(even, tiles.Count * 0.3f, tiles.Count * 0.7f);
        }
    }

    /// <summary>The picture empties steadily: it is not nearly bare long before the end, and tiles are still going in
    /// the last fifth.</summary>
    [Theory]
    [MemberData(nameof(Canvases))]
    public void TilesAreStillGoingInTheLastFifth(float width, float height)
    {
        var pattern = PatternFor(width, height);
        int Left(float progress) => Tiles(pattern.Grid).Count(tile => !pattern.Piece(tile.Column, tile.Row, progress).IsGone);

        Assert.True(Left(0.8f) > pattern.Grid.Count / 50);
        Assert.True(Left(0.5f) > Left(0.8f) * 2);
    }

    /// <summary>The same grid always goes the same way, so a reveal looks the same in every session and on every client.</summary>
    [Fact]
    public void AGridsPatternIsAlwaysTheSame()
    {
        var first = PatternFor(1920f, 1080f);
        var second = PatternFor(1920f, 1080f);

        foreach (var (column, row) in Tiles(first.Grid))
            Assert.Equal(first.StartAt(column, row), second.StartAt(column, row));
    }
}
