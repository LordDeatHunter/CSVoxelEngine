using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// Whom a left click goes to (<see cref="Combat.GatherTargets"/>, <see cref="SwingAim"/>): the block under the crosshair
/// takes it from every mob behind that block, a mob the crosshair rests on is struck, and the forgiving cone or sweep
/// stands while no block comes first. The player stands on a stone floor and looks along +Z.
/// </summary>
public sealed class SwingAimTests
{
    private const float FloorTop = 5f;
    private static readonly Vector3 Eye = new(8.5f, FloorTop + Camera.EyeHeight, 4.5f);

    private readonly ChunkManager _chunks;
    private readonly Chunk _center;

    public SwingAimTests()
    {
        TestContent.EnsureLoaded();
        (_chunks, _center) = MeshTestWorld.WalledArea();
        MeshTestWorld.FillAll(_center, BlockType.Air);
        for (var x = 0; x < 16; x++)
        for (var z = 0; z < 16; z++)
            Set(x, (int)FloorTop - 1, z, "stone");
    }

    private void Set(int x, int y, int z, string block) =>
        _center.SetBlockRaw(x, y, z, ContentRegistry.RequireBlock(block).Id, 0);

    // A body of the given size standing with its feet at a point, which never moves
    private sealed class Body(Vector3 feet, float halfWidth, float height)
        : Mob(EntityRegistry.Require("slime"), feet + new Vector3(0f, height * 0.5f, 0f))
    {
        public override float BodyHalfExtent => halfWidth;
        public override float BodyHalfHeight => height * 0.5f;
        public override float HeadAboveCenter => height * 0.5f;
        public override Vector3 Velocity => Vector3.Zero;
        public override void Shove(Vector3 direction, float speed) { }
        protected override void SetVelocity(Vector3 velocity) { }
    }

    private static Body Brute(float x, float z) =>
        new(new Vector3(x, FloorTop, z), MobConfig.CaveMagmabornHalfExtent, MobConfig.CaveMagmabornHeight);

    private List<Mob> Struck(Vector3 lookAt, bool cone, IReadOnlyList<Mob> mobs)
    {
        var targets = new List<(float Distance, Mob Mob)>();
        Combat.GatherTargets(mobs, Eye, Vector3.Normalize(lookAt - Eye), cone, Combat.PunchReach, _chunks, targets);
        return targets.Select(t => t.Mob).ToList();
    }

    // Whether the spread and the line of sight alone would hand the mob the click, as they once did
    private bool InPlainSight(Mob mob, Vector3 lookAt) =>
        Combat.InPunchCone(Eye, Vector3.Normalize(lookAt - Eye), mob.Position, out _)
        && !BlockRaycaster.SegmentHitsBlock(Eye, mob.Position, _chunks);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRockUnderTheCrosshairTakesTheClickFromTheMobShowingBehindIt(bool cone)
    {
        // A rock right before the player, a magmaborn behind it: head and shoulders over the rock's far edge
        Set(8, 5, 6, "stone");
        var mob = Brute(8.5f, 7.7f);
        var rockTop = new Vector3(8.5f, FloorTop + 1f, 6.5f);
        Assert.True(InPlainSight(mob, rockTop));
        Assert.Empty(Struck(rockTop, cone, [mob]));

        // Anywhere on the rock's top, up to the edge the mob stands at
        Assert.Empty(Struck(rockTop with { Z = 6.1f }, cone, [mob]));
        Assert.Empty(Struck(rockTop with { Z = 6.95f }, cone, [mob]));

        // The same mob under the crosshair is struck
        Assert.Same(mob, Assert.Single(Struck(mob.Position + new Vector3(0f, 0.6f, 0f), cone, [mob])));
    }

    [Fact]
    public void AMobIsStruckAtTheOnlyPartOfItThatShows()
    {
        Set(8, 5, 6, "stone");
        var mob = new Body(new Vector3(8.5f, FloorTop, 7.8f), 0.3f, 1.4f);
        // Its middle is behind the rock, its head is not
        Assert.True(BlockRaycaster.SegmentHitsBlock(Eye, mob.Position, _chunks));
        Assert.Same(mob, Assert.Single(Struck(mob.Position + new Vector3(0f, 0.6f, 0f), cone: true, [mob])));
    }

    [Fact]
    public void AMobBesideTheCrosshairIsStruckBeforeAWallBehindItButNotPastABlockBeforeIt()
    {
        var mob = Brute(9.55f, 7f);
        var ahead = Eye + Vector3.UnitZ;
        Assert.Same(mob, Assert.Single(Struck(ahead, cone: true, [mob])));

        Set(8, 6, 9, "stone");
        Assert.Same(mob, Assert.Single(Struck(ahead, cone: true, [mob])));

        Set(8, 6, 6, "stone");
        Assert.True(InPlainSight(mob, ahead));
        Assert.Empty(Struck(ahead, cone: true, [mob]));
    }

    [Theory]
    [InlineData("tall_grass")]
    [InlineData("water")]
    public void ABlockWithNoBodyNeverShieldsAMob(string block)
    {
        Set(8, 6, 6, block);
        var mob = Brute(9.55f, 7f);
        Assert.Same(mob, Assert.Single(Struck(Eye + Vector3.UnitZ, cone: true, [mob])));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASmallMobIsStruckWithTheFloorJustBeforeItUnderTheCrosshairButNotFartherOff(bool cone)
    {
        var mob = new Body(new Vector3(8.5f, FloorTop, 6.5f), 0.25f, 0.5f);
        var front = mob.Position.Z - mob.BodyHalfExtent;
        Assert.Same(mob, Assert.Single(Struck(
            new Vector3(8.5f, FloorTop, front - CombatConfig.AimFloorMargin * 0.6f), cone, [mob])));

        var farther = new Vector3(8.5f, FloorTop, front - CombatConfig.AimFloorMargin * 1.5f);
        Assert.True(InPlainSight(mob, farther));
        Assert.Empty(Struck(farther, cone, [mob]));
    }

    [Fact]
    public void ASweepThatGoesToOneMobTakesTheOthersItReachesWhileAConeTakesOnlyThoseBeforeTheBlock()
    {
        Set(8, 5, 6, "stone");
        var rockTop = new Vector3(8.5f, FloorTop + 1f, 6.5f);
        var behind = Brute(8.5f, 7.7f);
        var beside = Brute(10.2f, 5.5f);

        Assert.Equal(new List<Mob> { beside, behind }, Struck(rockTop, cone: false, [behind, beside]));
        Assert.Empty(Struck(rockTop, cone: true, [behind, beside]));
        Assert.Empty(Struck(rockTop, cone: false, [behind]));
    }
}
