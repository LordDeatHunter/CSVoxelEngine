using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The bow string's geometry (<see cref="BowString"/>): at rest the nock sits midway between the limb tips, a full draw
/// brings it to the drawing hand, a segment rod spans exactly its two ends, and the bow sits in the left fist, carried
/// low across the body at rest and stood up on the aim by the draw.
/// </summary>
public sealed class BowStringTests
{
    private static readonly BowProfile Bow = new(1, 40f, 8f, 1f, new Vector2(0.4f, 0.4f), new Vector2(-0.4f, -0.4f),
        0.03f, new Rgba(255, 255, 255));

    private static readonly Matrix4x4 Sprite =
        Matrix4x4.CreateScale(0.8f) * Matrix4x4.CreateRotationY(0.7f) * Matrix4x4.CreateTranslation(3f, 70f, -2f);

    [Fact]
    public void ACarriedBowLiesAcrossTheBodyInTheFistWithItsStringTowardTheBody()
    {
        var fist = new Vector3(4f, 71f, -3f);
        var front = Vector3.Normalize(new Vector3(1f, 0f, 0.3f));
        var carried = BowString.Held(Sprite, Bow, fist, front, front, 0f, 0f, 0f);
        AssertNear(fist, Vector3.Transform(new Vector3(Bow.Grip, 0f), carried));
        var (top, nock, bottom) = BowString.Points(Bow, carried, fist, 0f);
        // The upper limb points up and across to the right, the lower one down to the left
        var right = Vector3.Cross(front, Vector3.UnitY);
        Assert.True(top.Y > bottom.Y + 0.1f);
        Assert.True(Vector3.Dot(top - bottom, right) > 0.3f);
        // The string lies on the body's side of the grip and above it: the bow's belly faces forward and down
        Assert.True(Vector3.Dot(fist - nock, front) > 0.05f);
        Assert.True(nock.Y > fist.Y);
    }

    [Fact]
    public void AtRestTheNockSitsMidwayAndAFullDrawBringsItToTheHand()
    {
        var hand = new Vector3(2.5f, 70.2f, -1.6f);
        var (top, nock, bottom) = BowString.Points(Bow, Sprite, hand, 0f);
        AssertNear((top + bottom) * 0.5f, nock);
        Assert.True(Vector3.Distance(top, bottom) > 0.5f);

        var drawn = BowString.Points(Bow, Sprite, hand, 1f);
        AssertNear(hand, drawn.Nock);
        AssertNear(top, drawn.Top);
        var half = BowString.Points(Bow, Sprite, hand, 0.5f).Nock;
        AssertNear(Vector3.Lerp(nock, hand, 0.5f), half);
    }

    [Fact]
    public void ASegmentRodRunsFromOneEndToTheOther()
    {
        var from = new Vector3(1f, 2f, 3f);
        var to = new Vector3(1.4f, 2.9f, 2.2f);
        var rod = BowString.Segment(from, to, 0.02f);
        AssertNear(from, Vector3.Transform(new Vector3(0f, 0f, -0.5f), rod));
        AssertNear(to, Vector3.Transform(new Vector3(0f, 0f, 0.5f), rod));
        Assert.Equal(0.02f, Vector3.TransformNormal(Vector3.UnitX, rod).Length(), 4);
    }

    [Fact]
    public void ARaisedBowStandsOnTheFistWithItsStringTowardTheArcher()
    {
        var fist = new Vector3(4f, 71f, -3f);
        var aim = Vector3.Normalize(new Vector3(1f, 0.2f, 0.3f));
        var raised = BowString.Held(Sprite, Bow, fist, aim, aim, 1f, 0f, 0f);
        AssertNear(fist, Vector3.Transform(new Vector3(Bow.Grip, 0f), raised));
        var (top, nock, bottom) = BowString.Points(Bow, raised, fist, 0f);
        // The chord stands up, and the string lies behind the grip along the aim
        Assert.True(Vector3.Normalize(top - bottom).Y > 0.9f);
        Assert.True(Vector3.Dot(fist - nock, aim) > 0.1f);
        // The arrow crosses the bow on the hand, above the grip
        Assert.True(Vector3.Distance(BowString.ArrowRest(Bow, raised), fist) < 0.2f);
    }

    [Fact]
    public void ADrawnBowBendsItsTipsTogetherAndBackAboutTheGrip()
    {
        var fist = new Vector3(4f, 71f, -3f);
        var aim = Vector3.Normalize(new Vector3(1f, 0.2f, 0.3f));
        var slack = BowString.Held(Sprite, Bow, fist, aim, aim, 1f, 0f, 0f);
        var bent = BowString.Held(Sprite, Bow, fist, aim, aim, 1f, 1f, 0f);
        var grip = new Vector3(Bow.Grip, 0f);
        AssertNear(Vector3.Transform(grip, slack), Vector3.Transform(grip, bent));

        var restSlack = BowString.Points(Bow, slack, fist, 0f);
        var restBent = BowString.Points(Bow, bent, fist, 0f);
        Assert.True(Vector3.Distance(restBent.Top, restBent.Bottom) < Vector3.Distance(restSlack.Top, restSlack.Bottom));
        Assert.True(Vector3.Dot(fist - restBent.Nock, aim) > Vector3.Dot(fist - restSlack.Nock, aim));
    }

    [Fact]
    public void AReleaseRocksTheBowForwardAboutItsGrip()
    {
        var fist = new Vector3(4f, 71f, -3f);
        var aim = new Vector3(1f, 0f, 0f);
        var still = BowString.Points(Bow, BowString.Held(Sprite, Bow, fist, aim, aim, 1f, 0f, 0f), fist, 0f);
        var rocked = BowString.Points(Bow, BowString.Held(Sprite, Bow, fist, aim, aim, 1f, 0f, 1f), fist, 0f);
        Assert.True(Vector3.Dot(rocked.Top - still.Top, aim) > 0.05f);
        Assert.True(Vector3.Dot(rocked.Bottom - still.Bottom, aim) < -0.05f);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");
}
