using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>The scars (<see cref="Scars"/>): where they lie on the body and which go together.</summary>
public sealed class ScarTests
{
    // Half of a limb's half width, in blocks: farther out from its bone lie the two sides
    private const float OuterHalf = 0.05f;

    public ScarTests() => TestContent.EnsureLoaded();

    private static IEnumerable<BodySheet.Spot> SpotsOf(Scar scar) => ScarOverlap.SpotsOf(scar.Paint).Values.SelectMany(spots => spots);

    private static LookImage Painted(params (int X, int Y)[] texels)
    {
        var pixels = new byte[BodySheet.Width * BodySheet.Height * 4];
        foreach (var (x, y) in texels) pixels[(y * BodySheet.Width + x) * 4 + 3] = byte.MaxValue;
        return new LookImage(pixels, BodySheet.Width, BodySheet.Height);
    }

    private static bool Touch((int X, int Y) a, (int X, int Y) b) =>
        ScarOverlap.Touch(ScarOverlap.SpotsOf(Painted(a)), ScarOverlap.SpotsOf(Painted(b)));

    // The first texel of a part that lies nearest to a point, both in units
    private static (int X, int Y) TexelAt(string part, float x, float y, float z) =>
        (from column in Enumerable.Range(0, BodySheet.Width)
            from row in Enumerable.Range(0, BodySheet.Height)
            let spot = BodySheet.At(column, row)
            where spot is { } found && found.Part == part
            orderby Vector3.DistanceSquared(spot.Value.Point, new Vector3(x, y, z) / 16f)
            select (column, row)).First();

    [Fact]
    public void TheSheetSaysWhereTheBodyShowsEachTexel()
    {
        var body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));
        foreach (var (name, part) in body.Parts)
            foreach (var face in part.Cubes.SelectMany(cube => cube.Outline()))
            {
                var uv = face.Uvs.Aggregate(Vector2.Zero, (sum, corner) => sum + corner) / face.Uvs.Length;
                var point = face.Positions.Aggregate(Vector3.Zero, (sum, corner) => sum + corner) / face.Positions.Length + part.Pivot;
                var spot = BodySheet.At((int)(uv.X * body.TextureWidth), (int)(uv.Y * body.TextureHeight));
                Assert.NotNull(spot);
                Assert.Equal(name, spot.Value.Part);
                // What stands on the middle of a part (the inner side of the thumb) may borrow its texel from either half of it
                if (MathF.Abs(point.X - part.Pivot.X) > OuterHalf)
                    Assert.True((spot.Value.Point.X - part.Pivot.X) * (point.X - part.Pivot.X) > 0f, $"{name} at {point * 16f}");
            }
    }

    [Fact]
    public void ScarsTouchWithoutATexelOfSkinBetweenThem()
    {
        var spot = TexelAt("Torso", 0.1f, 17f, -2f);
        Assert.True(Touch(spot, spot));
        Assert.True(Touch(spot, (spot.X + 1, spot.Y + 1)));
        Assert.False(Touch(spot, (spot.X + 2, spot.Y)));
        Assert.False(Touch(spot, (spot.X, spot.Y + 2)));
    }

    [Theory]
    [InlineData("Head", 3.4f, 25f, 3.4f)]
    [InlineData("Torso", 4f, 17f, 2f)]
    public void FacesThatMeetOnTheBodyTouchWhereverTheSheetPutsThem(string part, float x, float y, float z)
    {
        var front = TexelAt(part, x - 0.1f, y, -z);
        var side = TexelAt(part, x, y, -z + 0.1f);
        var otherSide = TexelAt(part, -x, y, -z + 0.1f);
        Assert.True(Touch(front, side));
        Assert.False(Touch(front, otherSide));
    }

    [Fact]
    public void TwoScarsExcludeEachOtherExactlyWhenTheyShareAPlaceOrTouch()
    {
        var spots = Scars.All.ToDictionary(scar => scar, scar => ScarOverlap.SpotsOf(scar.Paint));
        foreach (var a in Scars.All)
            foreach (var b in Scars.All.Where(b => b != a))
                Assert.True(Scars.Exclude(a.Id, b.Id) == (a.SharesPlaceWith(b) || ScarOverlap.Touch(spots[b], spots[a])), $"{a.Id}, {b.Id}");
    }

    [Fact]
    public void AScarThisBuildDoesNotHaveExcludesNone() =>
        Assert.All(Scars.All, scar => Assert.False(Scars.Exclude(scar.Id, "from_the_future") || Scars.Exclude("from_the_future", scar.Id)));

    [Fact]
    public void ScarsOfDifferentPlacesGoTogetherButForACutThatRunsOnUnderItsEye()
    {
        foreach (var a in Scars.All)
            foreach (var b in Scars.All.Where(b => !a.SharesPlaceWith(b) && Scars.Exclude(a.Id, b.Id)))
            {
                Assert.True(a.Side == b.Side, $"{a.Id}, {b.Id}");
                Assert.Equal([ScarPlace.Eye, ScarPlace.UnderEye], new[] { a.Place, b.Place }.Order());
            }
        // One kind of cut over each eye at most is that long
        Assert.All(Scars.All.Where(scar => scar.Place == ScarPlace.Eye).GroupBy(scar => scar.Side), eye =>
            Assert.InRange(eye.Count(cut => Scars.All.Any(under => under.Place == ScarPlace.UnderEye && Scars.Exclude(cut.Id, under.Id))), 0, 1));
    }

    [Fact]
    public void AScarOfOneSideShowsOnThatSideOnly() => Assert.All(Scars.All.Where(scar => scar.Side != null), scar =>
        Assert.All(SpotsOf(scar), spot => Assert.True(spot.Point.X > 0f == (scar.Side == LookSide.Right), $"{scar.Id} at {spot.Point * 16f}")));

    [Fact]
    public void EveryPlaceOfOneSideHasTheSameChoiceOnTheOther()
    {
        foreach (var place in Scars.All.Where(scar => scar.Side != null).GroupBy(scar => scar.Place))
        {
            var sides = place.ToLookup(scar => scar.Side, scar => scar.Name);
            Assert.Equal(sides[LookSide.Left], sides[LookSide.Right]);
        }
    }

    [Fact]
    public void AScarHasNoColorButTheSkins() => Assert.All(Scars.All, scar =>
    {
        var pixels = scar.Paint.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
            if (pixels[i + 3] != 0)
                Assert.True(pixels[i] == pixels[i + 1] && pixels[i + 1] == pixels[i + 2] && pixels[i + 3] == byte.MaxValue, scar.Id);
    });
}
