using System;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Magic.Tip;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Magic.Tip;

/// <summary>
/// Where the magic leaves a held staff (<see cref="StaffTip"/>): the model's tip carried through the matrix the staff
/// is drawn with, so it turns with the caster's look and rides the body's poses; and the rest-pose twin the
/// authoritative side uses stays close to the drawn tip of a body that walks, casts and holds a channel.
/// </summary>
public sealed class StaffTipTests
{
    private static readonly Vector3 Eye = new(3.5f, 70f, -2.5f);

    public StaffTipTests() => TestContent.EnsureLoaded();

    private static StaffItem Staff(string name) => (StaffItem)ContentRegistry.RequireItem(name);

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(-90f, 20f)]
    [InlineData(135f, -55f)]
    [InlineData(40f, 80f)]
    public void LookIsTheInverseOfTheViewDirection(float yaw, float pitch)
    {
        var (backYaw, backPitch) = StaffTip.Look(Vector3Utils.FromYawPitch(yaw, pitch));
        Assert.True(Vector3.Distance(Vector3Utils.FromYawPitch(yaw, pitch), Vector3Utils.FromYawPitch(backYaw, backPitch)) < 1e-4f);
    }

    [Fact]
    public void TheTipIsTheModelsTipThroughTheMatrixTheStaffIsDrawnWith()
    {
        var staff = Staff("crystal_staff");
        var model = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 30; i++) model.Update(1f / 60f, 6f);

        var drawn = HeldItemPose.SpriteMatrix(model, staff, Eye, 30f, -10f, 0.2f);
        var tip = StaffTip.Drawn(model, staff, Eye, 30f, -10f, 0.2f, offhand: false);

        Assert.True(Vector3.Distance(Vector3.Transform(staff.HeldModel!.TipInSpriteSpace, drawn), tip) < 1e-5f);
        // The head end of the staff, not its grip
        Assert.True(Vector3.Distance(tip, drawn.Translation) > 0.2f);
    }

    [Fact]
    public void TheTipTurnsWithTheCastersLook()
    {
        var staff = Staff("wooden_staff");
        var ahead = StaffTip.Rest(staff, Eye, Vector3.UnitX, offhand: false) - Eye;
        var turned = StaffTip.Rest(staff, Eye, Vector3.UnitZ, offhand: false) - Eye;

        // A quarter turn of the look carries the tip a quarter turn round the caster, at the same height
        Assert.Equal(ahead.Y, turned.Y, 3);
        var expected = Vector3.Transform(ahead, Matrix4x4.CreateRotationY(-MathF.PI / 2f));
        Assert.True(Vector3.Distance(expected, turned) < 0.02f, $"expected {expected}, got {turned}");
    }

    [Theory]
    [InlineData("wooden_staff", false)]
    [InlineData("crystal_staff", false)]
    [InlineData("crystal_staff", true)]
    public void TheRestPoseTwinStaysCloseToTheDrawnTip(string name, bool offhand)
    {
        var staff = Staff(name);
        var forward = Vector3Utils.FromYawPitch(25f, -15f);
        var model = new PlayerModel { HoldingItem = !offhand, HoldingOffhand = offhand };

        // Walking, then a cast's whole gesture, then a held channel
        var worst = 0f;
        for (var i = 0; i < 240; i++)
        {
            if (i == 60) model.Cast(offhand);
            model.Channeling = i >= 120;
            model.Update(1f / 60f, i < 120 ? 6f : 0f);
            var drawn = StaffTip.Drawn(model, staff, Eye, 25f, -15f, 0f, offhand);
            var rest = StaffTip.Rest(staff, Eye, forward, offhand, model.Channeling);
            worst = MathF.Max(worst, Vector3.Distance(drawn, rest));
        }

        // Within the reach of the arm's own gesture, never somewhere else on the body
        Assert.True(worst < 1.25f, $"the twin strays {worst} blocks from the drawn tip");
        // And once the body has settled into the hold, the two agree
        var settled = StaffTip.Drawn(model, staff, Eye, 25f, -15f, 0f, offhand);
        Assert.True(Vector3.Distance(settled, StaffTip.Rest(staff, Eye, forward, offhand, channeling: true)) < 0.15f);
    }
}
