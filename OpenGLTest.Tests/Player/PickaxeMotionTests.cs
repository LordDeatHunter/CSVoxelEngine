using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>Check the drawn pick in the same space as the hand and the player's aim.</summary>
public sealed class PickaxeMotionTests
{
    public PickaxeMotionTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData("primitive_pickaxe", -60f, false)]
    [InlineData("iron_pickaxe", -30f, true)]
    [InlineData("gold_pickaxe", 0f, false)]
    [InlineData("steel_pickaxe", 45f, false)]
    public void ShaftStaysInThePalmAndHeadSweepsTowardAimThenSettles(string name, float pitch, bool offhand)
    {
        var item = ContentRegistry.RequireItem(name);
        var player = new PlayerModel { HoldingItem = !offhand, HoldingOffhand = offhand };
        var period = Mining.BlockHitGapSeconds(item);
        const float yaw = -90f;
        var aim = Vector3Utils.FromYawPitch(yaw, pitch);
        var up = Vector3.Cross(Vector3.UnitX, aim);
        var eye = Vector3.Zero;
        var back = PlayerModel.FirstPersonBodyBack;
        player.SetLook(yaw, pitch);
        player.Update(1f, 0f);
        player.SwingPickaxe(period, offhand);
        Vector3 Head()
        {
            var sprite = HeldItemPose.SpriteMatrix(player, item, eye, yaw, pitch, back, offhand);
            var arm = player.GetPartMatrix(offhand ? "ForearmL" : "ForearmR", eye, yaw, pitch, back);
            Assert.True(Matrix4x4.Invert(arm, out var local));
            // A point on the lower diagonal of the handle must stay inside the last hand-width of the arm.
            var grip = Vector3.Transform(new Vector3(-0.21f, -0.21f, 0f), sprite * local);
            var hand = player.Rig.Parts[offhand ? "ForearmL" : "ForearmR"];
            Assert.Contains(hand.Cubes, c => grip.X >= c.Min.X && grip.X <= c.Max.X
                && grip.Y >= c.Min.Y && grip.Y <= c.Min.Y + c.Max.X - c.Min.X
                && grip.Z >= c.Min.Z && grip.Z <= c.Max.Z);
            return Vector3.Transform(new Vector3(0.27f, 0.27f, 0f), sprite);
        }

        var rest = Head();
        var top = rest;
        var impact = rest;
        var previous = rest;
        var fastest = 0f;
        for (var i = 1; i <= 100; i++)
        {
            player.Update(period / 100f, 0f);
            var head = Head();
            if (Vector3.Dot(head - top, up) > 0f) top = head;
            if (i == (int)MathF.Round(PunchPose.PunchStrikeEnd * 100f)) impact = head;
            var step = Vector3.Distance(previous, head);
            fastest = MathF.Max(fastest, step);
            if (i >= 98) Assert.True(step < fastest * 0.1f, $"Jump on recovery: {step} vs {fastest}");
            previous = head;
        }
        var lift = Vector3.Dot(top - rest, up);
        var drop = Vector3.Dot(top - impact, up);
        var reach = Vector3.Dot(impact - rest, aim);
        var motion = $"Lift {lift}, drop {drop}, reach {reach}, rest {rest}, impact {impact}";
        Assert.True(lift > 0.1f, motion);
        Assert.True(drop > 0.2f, motion);
        Assert.True(reach > 0.2f, motion);
        Assert.True(Vector3.Distance(previous, rest) < 0.05f);
    }
}
