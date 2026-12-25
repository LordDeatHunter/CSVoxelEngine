using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The open Codex Arcana on the body (<see cref="BookPose"/>): it rests on the hand that carries it, right or left, under
/// the middle of its spine at any look and off to that hand's side, the arm never comes through the pages, and the other
/// arm keeps the pose it has without a book.
/// </summary>
public sealed class BookPoseTests
{
    private const float Dt = 1f / 60f;
    // Where the book model's paper ends toward the reader, in its texels (codex_arcana.bbmodel, pages_left)
    private const float PageSurface = 4f;

    private static readonly float[] Pitches = [-85f, -60f, -30f, 0f, 30f, 60f, 85f];
    private static readonly Vector3 Eye = new(0f, 1.62f, 0f);

    private static PlayerModel Holder(bool holding, bool scanning = false, bool left = false)
    {
        var model = new PlayerModel { HoldingItem = !left, HoldingOffhand = left };
        model.Book.Holding = holding;
        model.Book.InLeftHand = left;
        model.Book.Scanning = scanning;
        for (var i = 0; i < 120; i++) model.Update(Dt, 0f);
        return model;
    }

    // The corners of the carrying forearm's hand end, in the book's space
    private static Vector3[] HandCorners(PlayerModel model, float pitch)
    {
        Assert.True(Matrix4x4.Invert(model.Book.Frame(Eye, -90f, pitch), out var toBook));
        var toWorld = model.GetPartMatrix(model.Book.InLeftHand ? "ForearmL" : "ForearmR", Eye, -90f, pitch, model.FirstPersonBack);
        var half = model.ForearmHalfWidth();
        return (from x in new[] { -half, half } from z in new[] { -half, half }
            select Vector3.Transform(Vector3.Transform(new Vector3(x, model.HandDepth(), z), toWorld), toBook)).ToArray();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void TheBookRestsOnItsHandUnderItsSpineAndTheHandStaysBehindThePages(bool scanning, bool left)
    {
        var model = Holder(true, scanning, left);
        foreach (var pitch in Pitches)
        {
            // Looking down -Z, the right hand's side is +X
            var side = model.Book.Frame(Eye, -90f, pitch).Translation.X;
            Assert.True(left ? side < 0f : side > 0f, $"look {pitch}: the book is at {side} to the side");
            var corners = HandCorners(model, pitch);
            var palm = corners.Aggregate(Vector3.Zero, (sum, c) => sum + c) / corners.Length;
            Assert.True(Vector3.Distance(palm, BookPose.PalmPoint) < 1f, $"look {pitch}: the hand is at {palm}");
            Assert.All(corners, c => Assert.True(c.Z < PageSurface, $"look {pitch}: the hand comes through the page at {c}"));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOtherArmKeepsThePoseItHasWithoutABook(bool left)
    {
        var reader = Holder(true, left: left);
        var other = Holder(false, left: left);
        var free = left ? "R" : "L";
        foreach (var pitch in Pitches)
        foreach (var part in new[] { "UpperArm" + free, "Forearm" + free })
            Assert.Equal(other.GetPartMatrix(part, Eye, -90f, pitch), reader.GetPartMatrix(part, Eye, -90f, pitch));
    }
}
