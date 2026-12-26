using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The left button with a rock under the crosshair and a mob showing behind it, through the real click path: the rock is
/// mined and the mob unhurt whatever is in hand, the same mob is struck once the crosshair is on it, and a client
/// predicts and sends the same.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CrosshairClickTests : IDisposable
{
    private const float Dt = 1f / 60f;
    private const float Ground = 300f;

    // The rock is the cell (0, 300, -2), its top a block over the feet; the mob stands right behind it
    private static readonly Vector3 Eye = new(0.5f, Ground + Camera.EyeHeight, 0.5f);
    private static readonly Vector3 RockTop = new(0.5f, Ground + 1f, -1.5f);
    private static readonly Vector3 MobFeet = new(0.5f, Ground, -2.6f);

    private World? _world;

    public CrosshairClickTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose() => _world?.SaveAndDispose();

    private World WorldWithTheRock(bool clientMode, string held)
    {
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: clientMode);
        _world.GetChunkManager().Headless = true;

        // Nothing generates up there, so the chunk holding the rock is ours
        var cell = new Vector3(0f, Ground, -2f);
        var chunkPos = VoxelCoords.ChunkPosOf(cell);
        var chunk = new Chunk(null!, chunkPos, generateBlockData: false) { IsBlockDataReady = true };
        _world.GetChunkManager().Chunks[chunkPos] = chunk;
        var (x, y, z) = VoxelCoords.LocalOf((int)cell.X, (int)cell.Y, (int)cell.Z);
        chunk.SetBlockRaw(x, y, z, ContentRegistry.RequireBlock("stone").Id, 0);

        Assert.True(_world.Inventory.Add(ContentRegistry.RequireItem(held).Id));
        _world.Inventory.Select(0);
        return _world;
    }

    private static void LookAt(World world, Vector3 point)
    {
        var to = point - Eye;
        world.Camera.TestTeleport(Eye, yaw: -90f, pitch: float.RadiansToDegrees(MathF.Atan2(to.Y, -to.Z)));
    }

    private static void Run(World world, float seconds, bool holding)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            world.Player.Update(Dt, 0f);
            world.LeftClick.UpdateSelection();
            world.LeftClick.UpdateBlockBreaking(Dt, holding);
        }
    }

    // One quick click, and time for the swing it starts to land and end; whether the press mined
    private static bool Click(World world)
    {
        Run(world, CombatConfig.HeavyTapSeconds * 0.5f, holding: true);
        var mined = world.LeftClick.IsBreaking;
        Run(world, 3f, holding: false);
        return mined;
    }

    [Theory]
    [InlineData("copper_pickaxe", true)]
    [InlineData("copper_axe", true)]
    [InlineData("obsidian_dagger", false)]
    [InlineData("iron_sword", false)]
    [InlineData("copper_scythe", false)]
    public void AClickOnTheRockLeavesTheMobBehindItUnhurtAndOneOnTheMobStrikesIt(string held, bool mines)
    {
        var world = WorldWithTheRock(clientMode: false, held);
        Assert.True(world.SpawnEntity("magmaborn", MobFeet));
        var mob = Assert.Single(world.Mobs);

        LookAt(world, RockTop);
        Assert.Equal(mines, Click(world));
        Assert.Equal(0, mob.HitsTaken);

        LookAt(world, mob.Position + new Vector3(0f, mob.BodyHalfHeight * 0.6f, 0f));
        Assert.False(Click(world));
        Assert.True(mob.HitsTaken > 0, $"the {held} missed the mob under the crosshair");
    }

    [Fact]
    public void AHeavyBlowLetGoEarlyStrikesForLessThanAFullOne()
    {
        var world = WorldWithTheRock(clientMode: false, "iron_sword");
        var sword = ContentRegistry.RequireItem("iron_sword");
        Assert.True(world.SpawnEntity(TrainingDummy.EntityName, MobFeet));
        var dummy = Assert.IsType<TrainingDummy>(Assert.Single(world.Mobs));
        LookAt(world, dummy.Position + new Vector3(0f, dummy.BodyHalfHeight * 0.6f, 0f));

        int Blow(float charge)
        {
            var before = dummy.TotalDamage;
            Run(world, CombatConfig.HeavyTapSeconds + charge * sword.Heavy!.ChargeSeconds, holding: true);
            Run(world, 3f, holding: false);
            return dummy.TotalDamage - before;
        }

        var early = Blow(0.4f);
        var full = Blow(1.2f);
        Assert.InRange(early, 1, full - 1);
        Assert.Equal(Combat.SwordDamage(sword, SwordSwing.Heavy), full);
    }

    [Fact]
    public void AClientMinesTheRockAndSendsAPunchOnlyWithTheMobUnderTheCrosshair()
    {
        var world = WorldWithTheRock(clientMode: true, "copper_pickaxe");
        // High enough behind the rock that its middle is in plain sight
        var at = MobFeet + new Vector3(0f, 1f, 0f);
        world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, at, 0f, 3, 0, 0, Vector3.Zero)]);
        var sent = new List<NetIntentKind>();
        world.IntentRaised += intent => sent.Add(intent.Kind);

        LookAt(world, RockTop);
        Click(world);
        Assert.Contains(NetIntentKind.BreakStart, sent);
        Assert.DoesNotContain(NetIntentKind.Attack, sent);
        Assert.DoesNotContain(world.GetDebrisSystem().Debris, chip => chip.Look == DebrisLook.Droplet);

        sent.Clear();
        LookAt(world, at + new Vector3(0f, 0.2f, 0f));
        Click(world);
        Assert.Contains(NetIntentKind.Attack, sent);
        Assert.DoesNotContain(NetIntentKind.BreakStart, sent);
    }
}
