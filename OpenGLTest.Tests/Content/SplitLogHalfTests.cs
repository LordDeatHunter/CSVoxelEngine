using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Graphics;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Rules of a log split on a stump (<see cref="SplitLogHalf"/>): every log that splits names a cut-face tile, a log shares
/// it with the hollow log wearing its bark, each half is its own side of the model cropped (not squashed) so its UVs
/// cover only their half of the tile, and the cut face closes the half at the cut, facing the other half.
/// </summary>
public sealed class SplitLogHalfTests
{
    private const float Epsilon = 1e-4f;

    public SplitLogHalfTests() => TestContent.EnsureLoaded();

    private static IEnumerable<BlockType> SplitLogs() =>
        BlockType.ById.Where(t => t is { SplitLoot: not null, BakedModel: not null })!;

    private static List<BakedQuad> Half(BlockType log, int side) =>
        SplitLogHalf.Build(log.BakedModel!.Quads, log.Hitboxes, log.SplitFaceTile, side);

    [Fact]
    public void EverySplitLogShowsWoodOtherThanItsOwnFacesOnTheCut()
    {
        var logs = SplitLogs().ToList();
        Assert.NotEmpty(logs);
        foreach (var log in logs)
        {
            Assert.True(log.SplitFaceTile < TextureAtlas.TileNames.Count, $"{log.Name} has no cut-face tile");
            // The faces on the cell's sides: the bark and the end rings (a hollow log's inside wears its inner wood)
            Assert.DoesNotContain(log.SplitFaceTile, log.BakedModel!.Quads.Where(q => q.CullFace >= 0).Select(q => q.Tile));
        }
    }

    [Fact]
    public void ALogSharesItsCutFaceWithTheHollowLogWearingItsBark()
    {
        var hollows = SplitLogs().Where(t => t.StandsOnStump).ToList();
        Assert.NotEmpty(hollows);
        foreach (var hollow in hollows)
        {
            var bark = hollow.BakedModel!.Quads[0].Tile;
            foreach (var log in SplitLogs().Where(t => !t.StandsOnStump && t.FaceTiles.Contains(bark)))
                Assert.Equal(hollow.SplitFaceTile, log.SplitFaceTile);
        }
    }

    [Fact]
    public void EachHalfStaysOnItsOwnSideOfTheCut()
    {
        foreach (var log in SplitLogs())
        foreach (var side in new[] { -1, 1 })
        foreach (var quad in Half(log, side))
        foreach (var position in quad.Positions)
            Assert.True(side * (position.X - SplitLogHalf.Cut) >= -Epsilon, $"{log.Name} half {side} reaches across the cut");
    }

    [Fact]
    public void ACutQuadsHalvesShareItsTileWithoutStretching()
    {
        foreach (var log in SplitLogs())
        {
            var halves = new[] { Half(log, -1), Half(log, 1) };
            foreach (var source in log.BakedModel!.Quads.Where(q => Crosses(q.Positions)))
            {
                // The two pieces of a crossing quad split its UV area between them, at its own texel density
                var pieces = halves.Select(h => h.Single(q => q.Tile == source.Tile && Inside(q, source))).ToList();
                Assert.Equal(UvArea(source), pieces.Sum(UvArea), 3);
                foreach (var piece in pieces)
                    Assert.Equal(UvArea(source) / Area(source.Positions), UvArea(piece) / Area(piece.Positions), 3);
            }
        }
    }

    [Fact]
    public void TheCutFaceClosesEachHalfFacingTheOther()
    {
        foreach (var log in SplitLogs())
        foreach (var side in new[] { -1, 1 })
        {
            var cut = Half(log, side)
                .Where(q => q.Tile == log.SplitFaceTile && q.Positions.All(p => MathF.Abs(p.X - SplitLogHalf.Cut) < Epsilon))
                .ToList();
            Assert.NotEmpty(cut);
            foreach (var quad in cut)
            {
                Assert.Equal(-side, Math.Sign(quad.Normal.X));
                Assert.Equal(Area(quad.Positions), UvArea(quad), 3);
            }

            // A solid log closes its whole section; a hollow log leaves its hole open
            var area = cut.Sum(q => Area(q.Positions));
            if (log.StandsOnStump)
                Assert.InRange(area, Epsilon, 1f - Epsilon);
            else
                Assert.Equal(1f, area, 3);
        }
    }

    private static bool Crosses(Vector3[] positions) =>
        positions.Min(p => p.X) < SplitLogHalf.Cut - Epsilon && positions.Max(p => p.X) > SplitLogHalf.Cut + Epsilon;

    // Whether a cropped piece lies within its source quad's plane and bounds
    private static bool Inside(BakedQuad piece, BakedQuad source)
    {
        if (piece.Face != source.Face) return false;
        var min = source.Positions.Aggregate(Vector3.Min) - new Vector3(Epsilon);
        var max = source.Positions.Aggregate(Vector3.Max) + new Vector3(Epsilon);
        return piece.Positions.All(p => p.X >= min.X && p.Y >= min.Y && p.Z >= min.Z
                                        && p.X <= max.X && p.Y <= max.Y && p.Z <= max.Z);
    }

    private static float Area(Vector3[] p) => Vector3.Cross(p[1] - p[0], p[3] - p[0]).Length();

    private static float UvArea(BakedQuad quad)
    {
        var a = quad.Uvs[1] - quad.Uvs[0];
        var b = quad.Uvs[3] - quad.Uvs[0];
        return MathF.Abs(a.X * b.Y - a.Y * b.X);
    }
}
