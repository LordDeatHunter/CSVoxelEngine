using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Interaction;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The punch's target (<see cref="Combat.NearestPunchTarget"/>), the one pick the punch and the look-at label share: the
/// nearest mob along the aim with a clear line wins, even with a block behind it; a block in front hides it; and the
/// label a picked mob shows reads its name, health and attitude.
/// </summary>
public sealed class PunchTargetTests
{
    private static readonly Vector3 Eye = new(1.5f, 8.5f, 8.5f);

    public PunchTargetTests() => TestContent.EnsureLoaded();

    // Open air around the eye, with stone at cell (stoneX, 8, 8) when one is given
    private static ChunkManager EmptyArea(int? stoneX = null)
    {
        var (manager, center) = MeshTestWorld.WalledArea();
        MeshTestWorld.FillAll(center, BlockType.Air);
        if (stoneX is { } x) center.SetBlockRaw(x, 8, 8, ContentRegistry.RequireBlock("stone").Id, 0);
        return manager;
    }

    private static Goblin GoblinAt(float x) =>
        new(EntityRegistry.Require("goblin"), new Vector3(x, Eye.Y, Eye.Z), ammo: 0, spawnIn: false);

    [Fact]
    public void AMobOnTheAimWinsOverABlockBehindIt()
    {
        var manager = EmptyArea(stoneX: 6);
        var goblin = GoblinAt(4.5f);

        Assert.Same(goblin, Combat.NearestPunchTarget([goblin], Eye, Vector3.UnitX, manager));
    }

    [Fact]
    public void ABlockInFrontHidesTheMob()
    {
        var manager = EmptyArea(stoneX: 3);
        var goblin = GoblinAt(4.5f);

        Assert.Null(Combat.NearestPunchTarget([goblin], Eye, Vector3.UnitX, manager));
    }

    [Fact]
    public void TheNearestMobInReachWinsAndOneBehindTheEyeOrOutOfReachIsNever()
    {
        var manager = EmptyArea();
        var far = GoblinAt(5.5f);
        var near = GoblinAt(3.5f);
        Assert.Same(near, Combat.NearestPunchTarget(new List<Mob> { far, near }, Eye, Vector3.UnitX, manager));

        // Turned away, or past the reach, nothing is picked
        Assert.Null(Combat.NearestPunchTarget([near], Eye, -Vector3.UnitX, manager));
        var beyond = GoblinAt(Eye.X + Combat.PunchReach + 1f);
        Assert.Null(Combat.NearestPunchTarget([beyond], Eye, Vector3.UnitX, manager));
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
