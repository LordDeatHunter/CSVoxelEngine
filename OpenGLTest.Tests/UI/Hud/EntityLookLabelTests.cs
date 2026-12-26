using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Interaction;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.UI.Hud;

/// <summary>
/// The look-at label's mob pick (<see cref="EntityLookLabel.Pick"/>): the crosshair ray against each mob's slightly
/// grown hitbox, the nearest hit winning, a block hit first hiding it; a mob merely inside the attack's wide cone shows
/// nothing; and the label a picked mob shows reads its name, health and attitude.
/// </summary>
public sealed class EntityLookLabelTests
{
    private const float Range = 10f;
    private static readonly Vector3 Eye = new(1.5f, 8.5f, 8.5f);

    public EntityLookLabelTests() => TestContent.EnsureLoaded();

    // Open air around the eye, with stone at cell (stoneX, 8, 8) when one is given
    private static ChunkManager EmptyArea(int? stoneX = null)
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        MeshTestWorld.FillAll(center, BlockType.Air);
        if (stoneX is { } x) center.SetBlockRaw(x, 8, 8, ContentRegistry.RequireBlock("stone").Id, 0);
        return manager;
    }

    private static Goblin GoblinAt(float x, float z = 8.5f) =>
        new(EntityRegistry.Require("goblin"), new Vector3(x, Eye.Y, z), ammo: 0, spawnIn: false);

    [Fact]
    public void AMobOnTheCrosshairWinsOverABlockBehindIt()
    {
        var manager = EmptyArea(stoneX: 6);
        var goblin = GoblinAt(4.5f);

        Assert.Same(goblin, EntityLookLabel.Pick([goblin], Eye, Vector3.UnitX, Range, manager));
    }

    [Fact]
    public void AStatueNobodyWokeIsNoMobToTheCrosshairUntilItWakes()
    {
        var statue = new WokenStatue(EntityRegistry.Require(WokenStatue.EntityName), new Vector3(4.5f, Eye.Y, 8.5f),
            spawnIn: false);
        statue.Hide();
        Assert.Null(EntityLookLabel.Pick([statue], Eye, Vector3.UnitX, Range, EmptyArea()));
        statue.Wake();
        Assert.Same(statue, EntityLookLabel.Pick([statue], Eye, Vector3.UnitX, Range, EmptyArea()));
    }

    [Fact]
    public void ABlockInFrontHidesTheMob()
    {
        var manager = EmptyArea(stoneX: 3);
        var goblin = GoblinAt(4.5f);

        Assert.Null(EntityLookLabel.Pick([goblin], Eye, Vector3.UnitX, Range, manager));
    }

    [Fact]
    public void TheNearestMobOnTheRayWinsAndOneBehindTheEyeIsNever()
    {
        var manager = EmptyArea();
        var far = GoblinAt(6.5f);
        var near = GoblinAt(3.5f);
        Assert.Same(near, EntityLookLabel.Pick(new List<Mob> { far, near }, Eye, Vector3.UnitX, Range, manager));
        Assert.Null(EntityLookLabel.Pick([near], Eye, -Vector3.UnitX, Range, manager));
    }

    [Fact]
    public void AMobOffTheCrosshairButInsideTheAttackConeShowsNoLabel()
    {
        var manager = EmptyArea();
        // Beside the ray by well over its body and the margin, yet within the punch's 30-degree cone
        // (4 blocks ahead, 1.6 aside: about 22 degrees off the aim)
        var aside = 1.6f;
        var goblin = GoblinAt(Eye.X + 4f, Eye.Z + aside);
        Assert.True(aside > goblin.BodyHalfExtent + HudConfig.LookLabelMobMargin);
        var struck = new List<SwingTarget>();
        Combat.GatherTargets([goblin], Eye, Vector3.UnitX, cone: true, Combat.PunchReach, manager, struck);
        Assert.Same(goblin, Assert.Single(struck).Mob);

        Assert.Null(EntityLookLabel.Pick([goblin], Eye, Vector3.UnitX, Range, manager));
    }

    [Fact]
    public void ARayGrazingJustPastTheBodyWithinTheMarginStillPicksIt()
    {
        var manager = EmptyArea();
        var goblin = GoblinAt(4.5f);
        var graze = Eye + new Vector3(0f, 0f, goblin.BodyHalfExtent + HudConfig.LookLabelMobMargin * 0.5f);
        Assert.Same(goblin, EntityLookLabel.Pick([goblin], graze, Vector3.UnitX, Range, manager));

        var miss = Eye + new Vector3(0f, 0f, goblin.BodyHalfExtent + HudConfig.LookLabelMobMargin * 1.5f);
        Assert.Null(EntityLookLabel.Pick([goblin], miss, Vector3.UnitX, Range, manager));
    }

    [Fact]
    public void TheBossUnderItsBarHasNoLabelOfItsOwnAndEveryOtherMobKeepsIts()
    {
        var near = new Sandworm(EntityRegistry.Require("sandworm"), Eye + new Vector3(5f, 0f, 0f));
        var far = new Sandworm(EntityRegistry.Require("sandworm"), Eye + new Vector3(50f, 0f, 0f));
        var goblin = GoblinAt(4.5f);
        List<Mob> mobs = [goblin, far, near];
        var barred = BossSelection.Shown(mobs, Eye);
        Assert.Same(near, barred);

        var label = EntityLookLabel.For(near, null, barred);
        // Still a mob's label (so no block behind takes its place), with nothing the bar already says
        Assert.True(label.IsEntity);
        Assert.Empty(label.Text);
        Assert.Null(label.Detail);
        Assert.Null(label.Bars);

        foreach (var other in new Mob[] { far, goblin })
        {
            label = EntityLookLabel.For(other, null, barred);
            Assert.Equal(other.LabelName, label.Text);
            Assert.Single(label.Bars!);
        }
    }

    [Fact]
    public void ABossWhoseBarIsNotUpKeepsItsLabel()
    {
        var pharaoh = new Pharaoh(EntityRegistry.Require(Pharaoh.EntityName), Eye + new Vector3(3f, 0f, 0f));
        Assert.True(pharaoh.IsSeated);

        var label = EntityLookLabel.For(pharaoh, null, BossSelection.Shown([pharaoh], Eye));

        Assert.Equal(pharaoh.LabelName, label.Text);
        Assert.Equal("Boss", label.Detail);
        Assert.Single(label.Bars!);
    }

    [Fact]
    public void APickedMobsLabelShowsItsNameHealthAndAttitude()
    {
        var goblin = GoblinAt(4.5f);
        goblin.RestoreState(goblin.MaxHealth - 2, 0f, Vector3.Zero);

        var label = EntityLookLabel.For(goblin, null);
        Assert.True(label.IsEntity);
        Assert.Equal(goblin.Type.DisplayName, label.Text);
        Assert.Equal(goblin.Type.Attitude == EntityAttitude.Hostile ? "Hostile" : "Neutral", label.Detail);
        var bar = Assert.Single(label.Bars!);
        Assert.Equal($"Health {goblin.Health} / {goblin.MaxHealth}", bar.Label);
        Assert.Equal((float)goblin.Health / goblin.MaxHealth, bar.Fraction, 4);

        // A champion's name and trait follow it onto the label
        goblin.MakeChampion(ChampionTrait.Armored);
        label = EntityLookLabel.For(goblin, null);
        Assert.StartsWith("Champion ", label.Text);
        Assert.EndsWith(ChampionTrait.Armored.ToString(), label.Detail);
    }
}
