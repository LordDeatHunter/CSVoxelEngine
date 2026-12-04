using System;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The crucible's pour on the body (<see cref="PourPose"/>): it comes down before it tips, the stream only runs once it
/// is tipped, letting go plays it back, the tip turns the bowl on the palm toward the mold, and the hand never reaches
/// past the arm. Behavior only: no pose numbers.
/// </summary>
public sealed class PourPoseTests
{
    private const float Dt = 1f / 60f;

    private static readonly float[] Progresses = [0f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f];

    [Fact]
    public void TheCrucibleTipsOnlyOnceItIsDownAndTheStreamRunsOnlyOnceItIsTipped()
    {
        foreach (var p in Progresses)
        {
            if (PourPose.TipAt(p) > 0f) Assert.Equal(1f, PourPose.LowerAt(p), precision: 4);
            if (PourPose.StreamAt(p) > 0f) Assert.True(PourPose.TipAt(p) > 0f);
        }

        Assert.Equal(0f, PourPose.LowerAt(0f));
        Assert.Equal(1f, PourPose.TipAt(1f), precision: 4);
        Assert.Equal(1f, PourPose.StreamAt(1f), precision: 4);
    }

    [Fact]
    public void ThePourPlaysInWhilePouringAndBackOutWhenLetGo()
    {
        var model = new PlayerModel { HoldingItem = true };
        model.SetPour(true, new Vector3(2f, 0f, 0f));
        var last = model.PourProgress;
        for (var i = 0; i < 120; i++)
        {
            model.Update(Dt, 0f);
            Assert.True(model.PourProgress >= last);
            last = model.PourProgress;
        }
        Assert.Equal(1f, model.Pour.Stream(), precision: 4);

        model.SetPour(false);
        for (var i = 0; i < 120; i++)
        {
            model.Update(Dt, 0f);
            Assert.True(model.PourProgress <= last);
            last = model.PourProgress;
        }
        Assert.Equal(0f, model.Pour.Lower());
    }

    [Fact]
    public void TheBodyBowsIntoThePour()
    {
        var model = new PlayerModel { HoldingItem = true };
        model.Update(Dt, 0f);
        var upright = model.GetPose();
        model.SetPour(true, new Vector3(2f, 0f, 0f));
        for (var i = 0; i < 120; i++) model.Update(Dt, 0f);
        var bowed = model.GetPose();

        Assert.True(bowed.TorsoPitch < upright.TorsoPitch);
        Assert.True(bowed.Bob < upright.Bob);
    }

    [Fact]
    public void TheTipTurnsTheBowlOnThePalmUntilItsMouthFacesTheMold()
    {
        var held = Matrix4x4.CreateScale(0.4f) * Matrix4x4.CreateTranslation(1f, 1.5f, -0.3f);
        var target = new Vector3(3f, 0f, 2f);
        PourPose.Tipped(held, target, 0f, out var restingLip);
        var tipped = PourPose.Tipped(held, target, 1f, out var lip);
        Assert.True(Matrix4x4.Invert(held, out var toModel));

        // The lip is the bowl's point nearest the mold, the bowl stays on the palm, and the tip carries the lip with it,
        // down toward the mold
        var center = Vector3.Transform(Vector3.Zero, held);
        Assert.True(Vector3.Distance(restingLip, target) < Vector3.Distance(center, target));
        var palm = new Vector3(0f, -0.5f, 0f);
        Assert.True(Vector3.Distance(Vector3.Transform(palm, held), Vector3.Transform(palm, tipped)) < 1e-4f);
        Assert.True(Vector3.Distance(lip, Vector3.Transform(Vector3.Transform(restingLip, toModel), tipped)) < 1e-4f);
        Assert.True(lip.Y < restingLip.Y);

        // The bowl's mouth now points past level toward the mold, so the metal leaves the lip
        var mouth = Vector3.TransformNormal(Vector3.UnitY, tipped);
        var toward = Vector3.Normalize(new Vector3(target.X - lip.X, 0f, target.Z - lip.Z));
        Assert.True(Vector3.Dot(mouth, toward) > 0f);
        Assert.True(mouth.Y < 0f);

        // Untipped, a level hold stays as it is
        var untipped = PourPose.Tipped(held, target, 0f, out _);
        Assert.True(Vector3.Distance(held.Translation, untipped.Translation) < 1e-5f);
        Assert.True(Vector3.Distance(Vector3.UnitY, Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, untipped))) < 1e-5f);
    }

    [Fact]
    public void ACarriedCrucibleStaysLevelOnItsBottomWhateverTheHandsPitch()
    {
        var pitched = Matrix4x4.CreateScale(0.4f) * Matrix4x4.CreateRotationX(-0.8f) * Matrix4x4.CreateRotationY(0.6f)
                      * Matrix4x4.CreateTranslation(1f, 1.5f, -0.3f);
        var carried = PourPose.Tipped(pitched, new Vector3(3f, 0f, 2f), 0f, out _);

        // Its mouth points straight up, and it still rests where the hand holds its bottom
        Assert.True(Vector3.Distance(Vector3.UnitY, Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, carried))) < 1e-5f);
        var bottom = new Vector3(0f, -0.5f, 0f);
        Assert.True(Vector3.Distance(Vector3.Transform(bottom, pitched), Vector3.Transform(bottom, carried)) < 1e-5f);
    }

    [Fact]
    public void TheHandHoldsOverANearMoldAndStretchesNoFurtherThanTheArmTowardAFarOne()
    {
        var shoulder = new Vector3(0f, 1.4f, 0f);
        const float arm = 0.7f;

        var near = PourPose.HandTarget(shoulder, new Vector3(0.3f, 0.8f, 0f), arm);
        Assert.Equal(0.3f, near.X, precision: 4);
        Assert.True(near.Y > 0.8f);

        var farMold = new Vector3(4f, 0f, 1f);
        var far = PourPose.HandTarget(shoulder, farMold, arm);
        Assert.True(Vector3.Distance(shoulder, far) <= arm + 1e-4f);
        Assert.True(Vector3.Dot(far - shoulder, farMold - shoulder) > 0f);
    }

    [Fact]
    public void TheStreamLeavesTheLipLevelAndLandsOnTheMold()
    {
        var lip = new Vector3(0f, 1f, 0f);
        var end = new Vector3(0.5f, 0f, 0f);
        Assert.Equal(lip, PourPose.StreamPoint(lip, end, 0f, 1f));
        Assert.True(Vector3.Distance(end, PourPose.StreamPoint(lip, end, 1f, 1f)) < 1e-4f);

        // It falls ever faster: the first half of the way drops less than the second
        var mid = PourPose.StreamPoint(lip, end, 0.5f, 0f);
        Assert.True(lip.Y - mid.Y < mid.Y - end.Y);
    }
}
