using System;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>A statue's arms on their way from hanging to held out: the wrists turn gradually and only one way, each the other's
/// mirror image, until the thumbs point away from the body and the palms lie under what is given.</summary>
public sealed class StatuePoseTests
{
    private const int Steps = 40;

    private readonly RigSkeleton _skeleton;

    public StatuePoseTests()
    {
        TestContent.EnsureLoaded();
        _skeleton = new RigSkeleton(StatueModel.Figure);
    }

    // The figure on the origin, facing -z: its right side is +x
    private Matrix4x4 PoseOf(string bone, float arms) =>
        _skeleton.PoseOne(new StatuePose(0f, 0f, arms), _skeleton.IndexOf(bone), Matrix4x4.Identity);

    // The thumb is the smallest piece of a forearm, the fist the one that reaches farthest down it
    private PlayerRig.RigCube Piece(string bone, Func<PlayerRig.RigCube, float> least)
    {
        var pieces = _skeleton.Rig.Parts[bone].Cubes;
        var found = pieces[0];
        foreach (var piece in pieces)
            if (least(piece) < least(found))
                found = piece;
        return found;
    }

    private Vector3 ThumbInBone(string bone)
    {
        var thumb = Piece(bone, piece => (piece.Max - piece.Min).LengthSquared());
        return (thumb.Min + thumb.Max) * 0.5f;
    }

    private Vector3 Thumb(string bone, float arms) => Vector3.Transform(ThumbInBone(bone), PoseOf(bone, arms));

    // Which way the thumb lies from the middle line of its forearm
    private Vector3 ThumbDirection(string bone, float arms)
    {
        var aside = ThumbInBone(bone) with { Y = 0f };
        return Vector3.Normalize(Vector3.TransformNormal(aside, PoseOf(bone, arms)));
    }

    // Radians a forearm is turned about its own length: bending the elbow alone leaves its side axis where it was
    private static float Turn(string bone, float arms)
    {
        var side = Vector3.Transform(Vector3.UnitX, new StatuePose(0f, 0f, arms).LocalTransform(bone).Rotation);
        return MathF.Atan2(new Vector2(side.Y, side.Z).Length(), side.X);
    }

    [Theory]
    [InlineData("ForearmR", 1f)]
    [InlineData("ForearmL", -1f)]
    public void TheThumbsPointAwayFromTheBodyOnceTheArmsAreHeldOut(string bone, float outward)
    {
        Assert.True(ThumbDirection(bone, 0f).X * outward < 0f, "a hanging arm's thumb is on the body's side");
        var held = ThumbDirection(bone, 1f);
        Assert.True(held.X * outward > MathF.Max(MathF.Abs(held.Y), MathF.Abs(held.Z)), $"the thumb points along {held}");
    }

    [Theory]
    [InlineData("ForearmR")]
    [InlineData("ForearmL")]
    public void TheWristsTurnOneWayAllAlongWithoutASnap(string bone)
    {
        Assert.Equal(0f, Turn(bone, 0f), 3);
        var whole = Turn(bone, 1f);
        var before = 0f;
        for (var step = 1; step <= Steps; step++)
        {
            var turn = Turn(bone, step / (float)Steps);
            Assert.True(turn > before, $"no turn in step {step}");
            Assert.True(turn - before < whole * 2f / Steps, $"a snap in step {step}");
            before = turn;
        }
    }

    [Fact]
    public void OneArmIsTheOthersMirrorImage()
    {
        for (var step = 0; step <= Steps; step++)
        {
            var arms = step / (float)Steps;
            var right = Thumb("ForearmR", arms);
            var left = Thumb("ForearmL", arms);
            Assert.True(Vector3.Distance(right, left with { X = -left.X }) < 1e-3f, $"arms at {arms}: {right} and {left}");
        }
    }

    [Theory]
    [InlineData("ForearmR")]
    [InlineData("ForearmL")]
    public void AGiftLiesOnThePalms(string bone)
    {
        var fist = Piece(bone, piece => piece.Min.Y);
        var matrix = PoseOf(bone, 1f);
        var top = float.MinValue;
        for (var corner = 0; corner < 8; corner++)
        {
            var at = new Vector3((corner & 1) == 0 ? fist.Min.X : fist.Max.X, (corner & 2) == 0 ? fist.Min.Y : fist.Max.Y,
                (corner & 4) == 0 ? fist.Min.Z : fist.Max.Z);
            top = MathF.Max(top, Vector3.Transform(at, matrix).Y);
        }
        // Within half a pixel: neither hanging over the hands nor sunk into them
        Assert.InRange(StatuePose.Hands.Y - top, -0.5f / 16f, 0.5f / 16f);
    }
}
