using System;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden.Statues;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Statues;

/// <summary>Where a statue looks: a head turned to a point looks exactly at it, and the gaze leaves from between the eyes of
/// the figure as it is drawn, whichever way body and head face.</summary>
public sealed class StatueBodyTests
{
    private static readonly Vector3 Floor = new(3.5f, 40f, -7.5f);

    private static float DistanceToRay(Vector3 point, (Vector3 Origin, Vector3 Direction) ray) =>
        Vector3.Cross(point - ray.Origin, ray.Direction).Length();

    [Theory]
    [InlineData(0f, 4f, 0f, -3f)]
    [InlineData(1.2f, -5f, 0.1f, 2f)]
    [InlineData(-2.6f, 0f, 3f, 6f)]
    public void AHeadTurnedToAPointLooksAtIt(float bodyYaw, float dx, float dy, float dz)
    {
        var target = Floor + new Vector3(dx, dy, dz);
        var (headYaw, headPitch) = StatueBody.LookAt(Floor, bodyYaw, target);
        var gaze = StatueBody.Gaze(Floor, bodyYaw, headYaw, headPitch);
        Assert.True(DistanceToRay(target, gaze) < 0.01f);
        Assert.True(Vector3.Dot(target - gaze.Origin, gaze.Direction) > 0f, "the statue looks away from it");
        Assert.InRange(headYaw, -MathF.PI, MathF.PI);
    }

    [Theory]
    [InlineData(0f, 0f, 0f)]
    [InlineData(0.8f, 0.9f, -0.5f)]
    [InlineData(-2.1f, -1.1f, 0.4f)]
    public void TheGazeLeavesFromBetweenTheEyesOfTheDrawnFigure(float bodyYaw, float headYaw, float headPitch)
    {
        TestContent.EnsureLoaded();
        var skeleton = new RigSkeleton(StatueModel.Figure);
        var head = skeleton.IndexOf("Head");
        var eyes = skeleton.Rig.Parts["Eyes"];
        var look = new StatueLook(Floor, bodyYaw, new StatuePose(headYaw, headPitch, 1f));
        var parts = new Matrix4x4[skeleton.Names.Length];
        skeleton.Pose(look.Pose, look.Root, parts);

        var (origin, direction) = StatueBody.Gaze(Floor, bodyYaw, headYaw, headPitch);
        var drawn = Vector3.Transform(eyes.Pivot - skeleton.Rig.Parts["Head"].Pivot, parts[head]);
        // The head is about seven pixels wide: within one of them is between the eyes
        Assert.True(Vector3.Distance(drawn, origin) < 1f / 16f, $"the gaze leaves {Vector3.Distance(drawn, origin)} off the eyes");
        var front = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, parts[head]));
        Assert.True(Vector3.Dot(front, direction) > 0.999f, "the drawn face looks elsewhere");
    }
}
