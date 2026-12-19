using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Stations;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Where a quern's waiting input lies on its spinning top (<see cref="QuernRenderer.InputSeat"/>): read off the top's
/// quads, so a reworked model moves it. The input rests on the widest upward face, centered on it, and the square it
/// lies in stays on that face and clear of anything rising off it (the handle).
/// </summary>
public sealed class QuernSeatTests
{
    public QuernSeatTests() => TestContent.EnsureLoaded();

    private const float MinAcross = 0.1f;

    [Fact]
    public void TheRealQuernsInputRestsOnItsGrindingSurfaceClearOfItsHandle()
    {
        var top = ContentRegistry.RequireBlock("quern").BakedModel!.Quads.Where(QuernRenderer.IsTopQuad).ToList();
        var seat = QuernRenderer.InputSeat(top, MinAcross);

        var widest = top.Where(q => q.Face == 4).MaxBy(q => Area(q))!;
        Assert.Equal(widest.Positions[0].Y, seat.Surface.Y, 4);
        AssertSquareClear(top, seat);
    }

    [Fact]
    public void ABareStoneCentersItsInputWithItsCornersOnTheStone()
    {
        var stone = Box(new Vector3(3, 7, 3), new Vector3(13, 10, 13));
        var seat = QuernRenderer.InputSeat(stone, MinAcross);

        Assert.Equal(0.5f, seat.Surface.X, 4);
        Assert.Equal(0.5f, seat.Surface.Z, 4);
        Assert.Equal(10f / 16f, seat.Surface.Y, 4);
        AssertCornersOn(seat, 3f / 16f, 13f / 16f);
    }

    [Fact]
    public void AHandleNarrowsTheInputSoItsSquareNeverReachesIt()
    {
        var bare = QuernRenderer.InputSeat(Box(new Vector3(3, 7, 3), new Vector3(13, 10, 13)), MinAcross);
        var near = Box(new Vector3(3, 7, 3), new Vector3(13, 10, 13)).Concat(Box(new Vector3(10, 9, 10), new Vector3(12, 15, 12))).ToList();
        var far = Box(new Vector3(3, 7, 3), new Vector3(13, 10, 13)).Concat(Box(new Vector3(11, 9, 11), new Vector3(13, 15, 13))).ToList();
        var nearSeat = QuernRenderer.InputSeat(near, MinAcross);
        var farSeat = QuernRenderer.InputSeat(far, MinAcross);

        Assert.True(nearSeat.Across < bare.Across);
        Assert.True(farSeat.Across > nearSeat.Across);
        AssertSquareClear(near, nearSeat);
        AssertSquareClear(far, farSeat);
    }

    [Fact]
    public void AHandleInTheMiddleStillLeavesTheInputVisible()
    {
        var crowded = Box(new Vector3(3, 7, 3), new Vector3(13, 10, 13)).Concat(Box(new Vector3(7, 9, 7), new Vector3(9, 15, 9))).ToList();
        Assert.Equal(MinAcross, QuernRenderer.InputSeat(crowded, MinAcross).Across, 4);
    }

    [Fact]
    public void ATopWithNothingToRestOnIsAContentError()
    {
        var upright = Box(new Vector3(7, 7, 7), new Vector3(9, 15, 9)).Where(q => q.Face != 4).ToList();
        Assert.Throws<InvalidOperationException>(() => QuernRenderer.InputSeat(upright, MinAcross));
    }

    // The seat's square (turned by its yaw) samples no point inside the footprint of a quad rising off its surface
    private static void AssertSquareClear(IReadOnlyList<BakedQuad> top, QuernRenderer.Seat seat)
    {
        var half = seat.Across * 0.5f - 1e-4f;
        var right = new Vector2(MathF.Cos(seat.Yaw), -MathF.Sin(seat.Yaw));
        var forward = new Vector2(MathF.Sin(seat.Yaw), MathF.Cos(seat.Yaw));
        var center = new Vector2(seat.Surface.X, seat.Surface.Z);
        foreach (var quad in top.Where(q => q.Positions.Any(p => p.Y > seat.Surface.Y + 1e-3f)))
        {
            var min = new Vector2(quad.Positions.Min(p => p.X), quad.Positions.Min(p => p.Z));
            var max = new Vector2(quad.Positions.Max(p => p.X), quad.Positions.Max(p => p.Z));
            for (var u = -1f; u <= 1f; u += 0.125f)
            for (var v = -1f; v <= 1f; v += 0.125f)
            {
                var point = center + right * (u * half) + forward * (v * half);
                var inside = point.X > min.X && point.X < max.X && point.Y > min.Y && point.Y < max.Y;
                Assert.False(inside, $"the input's square reaches the riser at {point}");
            }
        }
    }

    private static void AssertCornersOn(QuernRenderer.Seat seat, float min, float max)
    {
        var reach = seat.Across * 0.5f * (MathF.Abs(MathF.Cos(seat.Yaw)) + MathF.Abs(MathF.Sin(seat.Yaw)));
        Assert.InRange(seat.Surface.X - reach, min - 1e-4f, max);
        Assert.InRange(seat.Surface.X + reach, min, max + 1e-4f);
        Assert.InRange(seat.Surface.Z - reach, min - 1e-4f, max);
        Assert.InRange(seat.Surface.Z + reach, min, max + 1e-4f);
    }

    private static float Area(BakedQuad quad) =>
        (quad.Positions.Max(p => p.X) - quad.Positions.Min(p => p.X))
        * (quad.Positions.Max(p => p.Z) - quad.Positions.Min(p => p.Z));

    // The six faces of a box given in sixteenths, as the baker would leave them (corner order does not matter here)
    private static List<BakedQuad> Box(Vector3 from16, Vector3 to16)
    {
        var a = from16 / 16f;
        var b = to16 / 16f;
        return
        [
            Quad(0, new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, b.Y, a.Z), new(a.X, b.Y, a.Z)),
            Quad(1, new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z)),
            Quad(2, new(a.X, a.Y, a.Z), new(a.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(a.X, b.Y, a.Z)),
            Quad(3, new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(b.X, b.Y, b.Z), new(b.X, b.Y, a.Z)),
            Quad(4, new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z)),
            Quad(5, new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(a.X, a.Y, b.Z)),
        ];
    }

    private static readonly Vector3[] Normals =
        [-Vector3.UnitZ, Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY];

    private static BakedQuad Quad(int face, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) =>
        new([p0, p1, p2, p3], [Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY], Normals[face], face, -1, false,
            true, 0);
}
