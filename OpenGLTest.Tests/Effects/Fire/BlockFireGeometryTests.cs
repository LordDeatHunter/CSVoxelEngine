using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Effects.Fire;
using VoxelEngine.Particles;
using Xunit;

namespace VoxelEngine.Tests.Effects.Fire;

/// <summary>
/// The fire drawn on a burning cell (<see cref="BlockFireGeometry"/>) follows the cell's own mesh: char on every
/// face it shows, flames standing off its sides and its top and never under it, sized by the face they stand on, in
/// whole quads; and the embers a fire throws stay inside a budget however much burns.
/// </summary>
public sealed class BlockFireGeometryTests
{
    // The faces of the box min..max that a mesher would emit, each as a quad with its face normal
    private static List<Vertex> Box(Vector3 min, Vector3 max, bool sway = false)
    {
        var cell = new List<Vertex>();
        for (var face = 0; face < 6; face++)
        {
            var normal = Chunk.CubeFaces[face].normal;
            var u = MathF.Abs(normal.Y) > 0.5f ? Vector3.UnitX : Vector3.UnitY;
            var v = Vector3.Abs(Vector3.Cross(normal, u));
            var size = max - min;
            var center = (min + max) * 0.5f + normal * size * 0.5f;
            foreach (var (a, b) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                var position = center + u * size * (a * 0.5f) + v * size * (b * 0.5f);
                cell.Add(new Vertex(position, 255, 255, 255, 255, new Vector2(a, b), 3, normal: normal, sway: sway ? 1f : 0f));
            }
        }
        return cell;
    }

    private static List<FireVertex> Fire(List<Vertex> cell, Vector3 origin)
    {
        var fire = new List<FireVertex>();
        BlockFireGeometry.Append(fire, cell, origin, start: 10f, duration: 30f);
        return fire;
    }

    private static List<FireVertex> Flames(List<FireVertex> fire) => fire.Where(v => v.Mode == FireVertex.FlameMode).ToList();

    private static List<FireVertex> Char(List<FireVertex> fire) => fire.Where(v => v.Mode == FireVertex.CharMode).ToList();

    [Fact]
    public void AWholeBlockIsCharredOnEveryFaceAndFlamesStandOnItsSidesAndTopNeverBelowIt()
    {
        var origin = new Vector3(4, 7, -3);
        var fire = Fire(Box(Vector3.Zero, Vector3.One), origin);

        Assert.Equal(0, fire.Count % 4);
        // One char quad a face, on the face, carrying its texels
        Assert.Equal(6 * 4, Char(fire).Count);
        Assert.All(Char(fire), v => Assert.Equal(3f, v.Layer));
        Assert.All(Char(fire), v => Assert.InRange(Vector3.Distance(v.Position, Vector3.Clamp(v.Position, origin, origin + Vector3.One)), 0f, 0.02f));
        // Four side sheets and two crossed on the top; none reaches under the block
        Assert.Equal((4 + 2) * 4, Flames(fire).Count);
        Assert.All(Flames(fire), v => Assert.True(v.Position.Y >= origin.Y - 0.001f));
        Assert.Contains(Flames(fire), v => v.Position.Y > origin.Y + 1.2f);
        // Every vertex of the cell shares its clock
        Assert.All(fire, v => Assert.Equal((10f, 30f), (v.Start, v.Duration)));
    }

    [Fact]
    public void AThinPostCarriesASmallerFlameThanAWholeBlock()
    {
        var whole = Flames(Fire(Box(Vector3.Zero, Vector3.One), Vector3.Zero)).Max(v => v.Position.Y - 1f);
        var post = Flames(Fire(Box(new Vector3(0.375f, 0f, 0.375f), new Vector3(0.625f, 1f, 0.625f)), Vector3.Zero));

        Assert.True(post.Max(v => v.Position.Y - 1f) < whole);
        // Its flames stay round the post, not out at the cell's edge
        Assert.All(post, v => Assert.InRange(v.Position.X, 0.2f, 0.8f));
        Assert.True(BlockFireGeometry.TopHeight(0.25f) < BlockFireGeometry.TopHeight(1f));
    }

    [Fact]
    public void ALowSlabBurnsFromItsOwnTopNotFromTheCellsTop()
    {
        var slab = Fire(Box(Vector3.Zero, new Vector3(1f, 0.5f, 1f)), Vector3.Zero);
        var tops = Flames(slab).Where(v => v.Taper > 0.5f).ToList();
        Assert.NotEmpty(tops);
        Assert.Equal(0.5f, tops.Min(v => v.Position.Y), 3);
    }

    [Fact]
    public void ASwayingLeafTakesFlamesButNoCharThatWouldHangInTheAir()
    {
        var fire = Fire(Box(Vector3.Zero, Vector3.One, sway: true), Vector3.Zero);
        Assert.Empty(Char(fire));
        Assert.NotEmpty(Flames(fire));
    }

    // A flat element standing on the line through (middleX, middleZ) at the given yaw, as a model bakes it: both
    // sides, each vertex naming the axis its normal is nearest
    private static List<Vertex> Plane(float yawDegrees, float middleX = 0.5f, float middleZ = 0.5f)
    {
        var yaw = yawDegrees * MathF.PI / 180f;
        var along = new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw)) * 0.5f;
        var foot = new Vector3(middleX, 0f, middleZ);
        Vector3[] front = [foot - along, foot - along + Vector3.UnitY, foot + along + Vector3.UnitY, foot + along];
        var normal = Vector3.Normalize(Vector3.Cross(front[1] - front[0], front[3] - front[0]));
        var cell = new List<Vertex>();
        foreach (var (order, facing) in new[] { (new[] { 0, 1, 2, 3 }, normal), (new[] { 0, 3, 2, 1 }, -normal) })
            foreach (var i in order)
                cell.Add(new Vertex(front[i], 255, 255, 255, 255, Vector2.Zero, 3, normal: facing, sway: 1f));
        return cell;
    }

    // Each flame sheet's foot: its two lower ends
    private static List<(Vector3 From, Vector3 To)> Sheets(List<FireVertex> fire) =>
        Flames(fire).Chunk(4).Select(quad => (quad[0].Position, quad[1].Position)).ToList();

    private static float DistanceToPlane((Vector3 From, Vector3 To) sheet, float x, float z)
    {
        var along = Vector3.Normalize(sheet.To - sheet.From);
        return MathF.Abs(along.X * (z - sheet.From.Z) - along.Z * (x - sheet.From.X));
    }

    private static bool SamePlane((Vector3 From, Vector3 To) a, (Vector3 From, Vector3 To) b) =>
        MathF.Abs(Vector3.Dot(Vector3.Normalize(a.To - a.From), Vector3.Normalize(b.To - b.From))) > 0.99f
        && DistanceToPlane(a, (b.From.X + b.To.X) * 0.5f, (b.From.Z + b.To.Z) * 0.5f) < 0.1f;

    [Theory]
    [InlineData(0.5f, 0.5f)]
    [InlineData(0.3f, 0.65f)]
    public void ACrossPlantBurnsAsTwoSheetsAlongItsDiagonalsThroughItsMiddle(float middleX, float middleZ)
    {
        var cell = Plane(45f, middleX, middleZ);
        cell.AddRange(Plane(-45f, middleX, middleZ));

        var sheets = Sheets(Fire(cell, Vector3.Zero));

        Assert.Equal(2, sheets.Count);
        Assert.False(SamePlane(sheets[0], sheets[1]));
        Assert.All(sheets, sheet =>
        {
            var run = sheet.To - sheet.From;
            Assert.Equal(MathF.Abs(run.X), MathF.Abs(run.Z), 3);
            Assert.Equal(1f, run.Length(), 3);
            Assert.InRange(DistanceToPlane(sheet, middleX, middleZ), 0f, 0.05f);
            var center = (sheet.From + sheet.To) * 0.5f;
            Assert.InRange(Vector2.Distance(new Vector2(center.X, center.Z), new Vector2(middleX, middleZ)), 0f, 0.05f);
        });
    }

    [Fact]
    public void APlantOfSeveralPlanesGetsOneSheetForEachAndNoTwoOnOnePlane()
    {
        float[] yaws = [45f, -45f, 0f, 90f];
        var cell = yaws.SelectMany(yaw => Plane(yaw)).ToList();

        var sheets = Sheets(Fire(cell, new Vector3(5, 2, -7)));

        Assert.Equal(yaws.Length, sheets.Count);
        for (var i = 0; i < sheets.Count; i++)
            for (var j = i + 1; j < sheets.Count; j++)
                Assert.False(SamePlane(sheets[i], sheets[j]));
    }

    [Fact]
    public void AStrikesFlameSitsOnTheStruckFaceAndIsSmallerThanABurningBlocks()
    {
        var origin = new Vector3(2, 3, 4);
        var block = Flames(Fire(Box(Vector3.Zero, Vector3.One), origin)).Max(v => v.Height);
        for (var face = 0; face < 6; face++)
        {
            var spark = new List<FireVertex>();
            BlockFireGeometry.AppendSpark(spark, origin, face, 0f, 3f);
            Assert.NotEmpty(spark);
            Assert.All(spark, v => Assert.Equal(FireVertex.FlameMode, v.Mode));
            Assert.All(spark, v => Assert.True(v.Height < block));
            // On the struck side of the block's center
            var normal = Chunk.CubeFaces[face].normal;
            var middle = spark.Aggregate(Vector3.Zero, (sum, v) => sum + v.Position) / spark.Count;
            Assert.True(Vector3.Dot(middle - (origin + new Vector3(0.5f)), normal) > 0.3f);
        }
    }

    [Fact]
    public void ABlockTheChunkDoesNotDrawStillGetsFlamesRoundItsBox()
    {
        var fire = new List<FireVertex>();
        BlockFireGeometry.AppendBox(fire, Vector3.Zero, new Vector3(0.1f, 0f, 0.1f), new Vector3(0.9f, 0.8f, 0.9f), 0f, 20f);
        Assert.Equal((4 + 2) * 4, fire.Count);
        Assert.All(fire, v => Assert.Equal(FireVertex.FlameMode, v.Mode));
        Assert.All(fire, v => Assert.True(v.Position.Y >= -0.001f));
    }

    [Fact]
    public void TheEmbersOfAFireGrowWithItAndStopAtTheBudget()
    {
        Assert.Equal(0f, BlockFireEffects.Rate(0, FireConfig.EmbersPerCellSecond));
        Assert.True(BlockFireEffects.Rate(4, FireConfig.EmbersPerCellSecond) > BlockFireEffects.Rate(1, FireConfig.EmbersPerCellSecond));
        Assert.Equal(FireConfig.MaxParticlesPerSecond, BlockFireEffects.Rate(100000, FireConfig.EmbersPerCellSecond));
    }
}
