using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>How blades sit in the fist and which side leads a swing: every slice and sword item is held by its grip,
/// the same way, through every swing; a single-edged blade leads every swing with its sharp side, both ways; a
/// flipped hold turns the edge round and nothing else.</summary>
public sealed class BladeHoldTests
{
    private static readonly Vector3 Eye = new(0.5f, 70f, 0.5f);

    public BladeHoldTests() => TestContent.EnsureLoaded();

    private static List<Item> Blades() =>
        ItemRegistry.All.Where(i => i.Attack is AttackPattern.Slice or AttackPattern.Sword).OrderBy(i => i.Id).ToList();

    private static PlayerModel Rested()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);
        return player;
    }

    // The matrix the blade is drawn with in the right hand, from the third-person camera
    private static Matrix4x4 Drawn(PlayerModel player, Item item) =>
        HeldItemPose.SpriteMatrix(player, item, Eye, -90f, 0f, 0f);

    private static Vector3 Grip(Item item) => new(item.Blade!.Grip, 0f);

    // Where the blade's grip is drawn, in the frame of the hand anchor that holds it
    private static Vector3 GripInHand(PlayerModel player, Item item)
    {
        Assert.True(Matrix4x4.Invert(player.GetHandAnchorMatrix(Eye, -90f), out var toHand));
        return Vector3.Transform(Vector3.Transform(Grip(item), Drawn(player, item)), toHand);
    }

    // Every swing a blade of this attack plays: (start, progress at which its blow lands)
    private static IEnumerable<(string Name, Action<PlayerModel> Start, Func<PlayerModel, float> Progress, float Impact)>
        Swings(Item item)
    {
        if (item.Attack == AttackPattern.Slice)
        {
            foreach (var dir in new[] { 1, -1 })
                yield return ($"slice {dir}", p => p.StartSlice(dir), p => p.SliceProgress, PlayerModel.SliceImpactProgress);
            yield break;
        }
        foreach (var swing in new[] { SwordSwing.Cut, SwordSwing.BackCut, SwordSwing.Chop, SwordSwing.Heavy })
            yield return (swing.ToString(), p => p.StartSword(swing), p => p.SwordProgress,
                PlayerModel.SwordImpactProgress(swing));
    }

    private static float Duration(PlayerModel player) =>
        player.IsSlicing ? PlayerModel.SliceDuration : PlayerModel.SwordDuration(player.ActiveSwordSwing);

    // Steps the playing swing at frame rate to a progress
    private static void StepTo(PlayerModel player, Func<PlayerModel, float> progressOf, float progress)
    {
        var duration = Duration(player);
        while (progressOf(player) < progress - 1e-5f)
            player.Update(MathF.Min(1f / 60f, duration * (progress - progressOf(player))), 0f);
    }

    [Fact]
    public void EverySliceAndSwordItemIsHeldByItsGripInTheFistTheSameWay()
    {
        var blades = Blades();
        Assert.NotEmpty(blades);
        var player = Rested();
        var fist = player.Rig.Parts["ForearmR"].Cubes.Max(c => MathF.Max(c.Max.X - c.Min.X, c.Max.Z - c.Min.Z));
        Vector3? shared = null;
        foreach (var item in blades)
        {
            Assert.True(item.Blade != null, $"{item.Name} is a blade without a grip.");
            var grip = GripInHand(player, item);
            // The grip is in the fist, not beside it
            Assert.True(grip.Length() < fist, $"{item.Name}: the grip is {grip.Length()} from the fist.");
            // Every blade, long or short, is gripped at the same spot of the hand
            shared ??= grip;
            Assert.True(Vector3.Distance(grip, shared.Value) < 1e-3f, $"{item.Name} is held elsewhere ({grip} vs {shared}).");
        }
    }

    [Fact]
    public void TheGripStaysInTheFistThroughEverySwing()
    {
        foreach (var item in Blades())
        foreach (var (name, start, progress, _) in Swings(item))
        {
            var player = Rested();
            var rest = GripInHand(player, item);
            start(player);
            for (var t = 0.05f; t < 0.95f; t += 0.05f)
            {
                StepTo(player, progress, t);
                var grip = GripInHand(player, item);
                Assert.True(Vector3.Distance(grip, rest) < 1e-3f, $"{item.Name} {name} at {t}: the grip left the fist ({grip} vs {rest}).");
            }
        }
    }

    [Fact]
    public void ASingleEdgedBladeLeadsEverySwingWithItsEdgeAndItsTrailRunsOffThatEdge()
    {
        var singleEdged = Blades().Where(i => i.Blade!.Edge != 0).ToList();
        Assert.NotEmpty(singleEdged);
        foreach (var item in singleEdged)
        foreach (var (name, start, progress, impact) in Swings(item))
        {
            var player = Rested();
            start(player);
            StepTo(player, progress, impact - 0.02f);
            var before = Drawn(player, item);
            StepTo(player, progress, impact + 0.02f);
            var after = Drawn(player, item);

            var tip = SliceTrail.BladePoint(0.9f);
            var travel = Vector3.Normalize(Vector3.Transform(tip, after) - Vector3.Transform(tip, before));
            var edge = Vector3.Normalize(Vector3.TransformNormal(BladeHold.RightSide * item.Blade!.Edge, after));
            Assert.True(Vector3.Dot(edge, travel) > 0.2f,
                $"{item.Name} {name}: the edge does not lead the blow (edge {edge} against travel {travel}).");

            // The trail runs off the edge that leads, ahead of the blade's middle
            var trail = Vector3.Transform(SliceTrail.BladePoint(0.9f, item.Blade.Edge), after) - Vector3.Transform(tip, after);
            Assert.True(Vector3.Dot(trail, travel) > 0f, $"{item.Name} {name}: the trail runs off the back of the blade.");
        }
    }

    [Fact]
    public void ADoubleEdgedBladeIsNeverTurnedInTheHand()
    {
        var blade = new BladeHold(Vector2.Zero, 0, false);
        foreach (var item in Blades().Where(i => i.Blade!.Edge == 0).Take(1))
        foreach (var (_, start, progress, impact) in Swings(item))
        {
            var player = Rested();
            start(player);
            StepTo(player, progress, impact);
            Assert.Equal(0f, HeldItemPose.EdgeTwist(blade, player.Blade));
        }
    }

    [Fact]
    public void AFlippedHoldTurnsTheEdgeRoundAndKeepsTheGripAndTheTip()
    {
        var hold = new BladeHold(new Vector2(-0.3f, -0.25f), 1, false);
        var flipped = hold with { Flipped = true };
        Assert.Equal(-hold.HeldEdge, flipped.HeldEdge);

        var plain = hold.SpriteSpace();
        var turned = flipped.SpriteSpace();
        var grip = new Vector3(hold.Grip, 0f);
        // The grip stays where it is, at the turning point ...
        Assert.True(Vector3.Transform(grip, plain).Length() < 1e-5f);
        Assert.True(Vector3.Transform(grip, turned).Length() < 1e-5f);
        // ... the blade points the same way ...
        Assert.True(Vector3.Distance(Vector3.TransformNormal(BladeHold.Length, plain),
            Vector3.TransformNormal(BladeHold.Length, turned)) < 1e-5f);
        // ... and its sides have swapped.
        Assert.True(Vector3.Distance(Vector3.TransformNormal(BladeHold.RightSide, turned),
            -Vector3.TransformNormal(BladeHold.RightSide, plain)) < 1e-5f);
    }
}
