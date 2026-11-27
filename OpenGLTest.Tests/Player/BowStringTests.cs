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
/// brings it to the drawing hand, a segment rod spans exactly its two ends, and the first-person presentation only
/// moves the bow when the view is first person and the bow is drawn.
/// </summary>
public sealed class BowStringTests
{
    private static readonly BowProfile Bow = new(1, 40f, 8f, 1f, new Vector2(0.4f, 0.4f), new Vector2(-0.4f, -0.4f),
        0.03f, new Rgba(255, 255, 255));

    private static readonly Matrix4x4 Sprite =
        Matrix4x4.CreateScale(0.8f) * Matrix4x4.CreateRotationY(0.7f) * Matrix4x4.CreateTranslation(3f, 70f, -2f);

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
    public void TheFirstPersonBowMovesOnlyWhenDrawnInFirstPerson()
    {
        Assert.Equal(0f, BowString.FirstPersonWeight(0f, 1f));
        Assert.Equal(0f, BowString.FirstPersonWeight(PlayerModel.FirstPersonBodyBack, 0f));
        Assert.Equal(1f, BowString.FirstPersonWeight(PlayerModel.FirstPersonBodyBack, 1f));

        var eye = new Vector3(0f, 70f, 0f);
        var aim = Vector3.Normalize(new Vector3(1f, 0.2f, 0.3f));
        Assert.Equal(Sprite, BowString.FirstPersonDrawn(Sprite, Bow, eye, aim, 0f));
        var presented = BowString.FirstPersonDrawn(Sprite, Bow, eye, aim, 1f);
        AssertNear(BowString.FromView(eye, aim, BowString.FirstPersonBowOffset), presented.Translation);
        // Seen side-on: the sprite faces along the view
        var normal = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, presented));
        Assert.True(MathF.Abs(Vector3.Dot(normal, aim)) > 0.99f);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");
}
