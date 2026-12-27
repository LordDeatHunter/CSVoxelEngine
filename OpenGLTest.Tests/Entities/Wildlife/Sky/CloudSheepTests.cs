using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.SkyFauna;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife.Sky;

/// <summary>
/// The cloud sheep, driven headless: a player may walk up to it, a galeraptor or a blow sends it and its neighbors off,
/// running it stays on its island, off the edge it sinks slowly and lands unhurt, and its fleece comes off once, grows
/// back and survives a save.
/// </summary>
public sealed class CloudSheepTests
{
    public CloudSheepTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static WildlifeManager NewManager(params Mob[] others) =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null, others);

    private static CloudSheep At(WildlifeManager manager, float x, float z) =>
        (CloudSheep)manager.Spawn(CloudSheep.EntityName, SkyIsle.Standing(x, z, CloudSheepConfig.Height), spawnIn: false)!;

    private static readonly IMobTarget[] FarOff = [new StubTarget(new Vector3(40f, SkyIsle.FeetY, 40f)) { IsFlying = true }];

    private static ushort Wool => ContentRegistry.RequireItem(CloudSheep.WoolItem).Id;

    [Fact]
    public void APlayerMayWalkUpToItButABlowSendsItsNeighborsOffToo()
    {
        var isle = new SkyIsle().Lay(-30, -30, 30, 30);
        var manager = NewManager();
        var drops = new DropManager();
        var sheep = At(manager, 0f, 0f);
        var neighbor = At(manager, 3f, 0f);
        var player = new StubTarget(new Vector3(-1.5f, SkyIsle.FeetY + 1.6f, 0f));

        for (var i = 0; i < 120; i++) manager.Update(Dt, isle.Chunks, drops, [player]);
        Assert.False(sheep.IsFleeing);

        player.Eye = sheep.Position - Vector3.UnitX * 1.5f;
        sheep.TakeDamage(1);
        manager.Update(Dt, isle.Chunks, drops, [player]);
        manager.Update(Dt, isle.Chunks, drops, [player]);
        Assert.True(sheep.IsFleeing);
        Assert.True(neighbor.IsFleeing, "its neighbor did not mind");
        var before = Vector3.Distance(sheep.Position, player.Eye);
        for (var i = 0; i < 90; i++) manager.Update(Dt, isle.Chunks, drops, [player]);
        Assert.True(Vector3.Distance(sheep.Position, player.Eye) > before + 3f);
    }

    private static Galeraptor Raptor(Vector3 at) => new(EntityRegistry.Require(Galeraptor.EntityName), at);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGaleraptorNearbySendsItRunningByNightToo(bool night)
    {
        var isle = new SkyIsle().Lay(-30, -30, 30, 30);
        // Far off at first, then over its head
        Mob[] others = [Raptor(new Vector3(CloudSheepConfig.RaptorFleeBlocks * 3f, SkyIsle.FeetY + 5f, 0f))];
        var manager = NewManager(others);
        var drops = new DropManager();
        var sheep = At(manager, 0f, 0f);

        for (var t = 0f; t < 40f; t += Dt) manager.Update(Dt, isle.Chunks, drops, FarOff, night: night ? 1f : 0f);
        Assert.False(sheep.IsFleeing);
        Assert.Equal(night, sheep.IsAsleep);

        others[0] = Raptor(sheep.Position + new Vector3(6f, 4f, 0f));
        var from = sheep.Position;
        for (var t = 0f; t < 3f; t += Dt) manager.Update(Dt, isle.Chunks, drops, FarOff, night: night ? 1f : 0f);
        Assert.True(sheep.Position.X < from.X - 3f, $"it went from {from} to {sheep.Position}");
    }

    [Fact]
    public void RunningItNeverLeavesASmallIsland()
    {
        var isle = new SkyIsle().Lay(-7, -7, 7, 7);
        var manager = NewManager();
        var drops = new DropManager();
        var sheep = At(manager, 0f, 0f);
        for (var scare = 0; scare < 12; scare++)
        {
            var angle = scare * 2.4f;
            sheep.Startle(sheep.Position + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * 3f);
            for (var t = 0f; t < CloudSheepConfig.FleeSeconds + 0.5f; t += Dt)
            {
                manager.Update(Dt, isle.Chunks, drops, FarOff);
                Assert.True(sheep.Feet.Y > SkyIsle.FeetY - 0.5f, $"it went over the edge at {sheep.Position} in scare {scare}");
            }
        }
    }

    [Fact]
    public void OffTheEdgeItSinksSlowlyAndLandsUnhurt()
    {
        var isle = new SkyIsle().Lay(-20, -20, 20, 20);
        var manager = NewManager();
        var sheep = At(manager, 0f, 0f);
        sheep.TeleportTo(sheep.Position + Vector3.UnitY * 20f);
        var drops = new DropManager();

        var floated = false;
        for (var t = 0f; t < 20f && !(floated && sheep.IsGrounded && !sheep.IsFloating); t += Dt)
        {
            manager.Update(Dt, isle.Chunks, drops, FarOff);
            floated |= sheep.IsFloating;
            Assert.True(sheep.Velocity.Y > -CloudSheepConfig.FallSpeed * 1.5f, $"it fell at {sheep.Velocity.Y}");
        }
        Assert.True(floated && sheep.IsGrounded && !sheep.IsFloating);
        Assert.Equal(sheep.MaxHealth, sheep.Health);
    }

    [Fact]
    public void ItsFleeceComesOffOnceAndGrowsBack()
    {
        var isle = new SkyIsle().Lay(-10, -10, 10, 10);
        var manager = NewManager();
        var drops = new DropManager();
        var sheep = At(manager, 0f, 0f);

        Assert.True(sheep.TryShear());
        Assert.False(sheep.TryShear());
        Assert.False(sheep.IsWoolly);
        Assert.Equal(0f, CloudSheep.WoolScale(sheep.Wool));
        Assert.False(sheep.IsFleeing);

        for (var t = 0f; t < CloudSheepConfig.RegrowSeconds * 0.5f; t += 0.05f) manager.Update(0.05f, isle.Chunks, drops, FarOff);
        Assert.InRange(sheep.Wool, 0.4f, 0.6f);
        Assert.InRange(CloudSheep.WoolScale(sheep.Wool), CloudSheepConfig.WoolSproutScale, 1f);
        Assert.False(sheep.TryShear());

        // What is left to wait comes back with a save
        var saved = MobSaveCodec.Capture(sheep, null);
        var restored = At(manager, 2f, 2f);
        restored.RestoreHabit(saved.Habit!.Value);
        Assert.Equal(sheep.Wool, restored.Wool, 2);

        for (var t = 0f; t < CloudSheepConfig.RegrowSeconds * 0.6f; t += 0.05f) manager.Update(0.05f, isle.Chunks, drops, FarOff);
        Assert.True(sheep.IsWoolly);
        Assert.Null(MobSaveCodec.Capture(sheep, null).Habit);
        Assert.True(sheep.TryShear());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KilledItLeavesWoolOnlyWhenItWoreSome(bool shorn)
    {
        var isle = new SkyIsle().Lay(-10, -10, 10, 10);
        var manager = NewManager();
        var drops = new DropManager();
        var sheep = At(manager, 0f, 0f);
        if (shorn) sheep.TryShear();
        sheep.TakeDamage(sheep.MaxHealth);
        manager.Update(Dt, isle.Chunks, drops, FarOff);
        Assert.Equal(!shorn, drops.Drops.Any(d => d.BlockId == Wool));
        Assert.Contains(drops.Drops, d => d.BlockId != Wool);
    }

    [Fact]
    public void AMirrorShowsTheFloatAndTheMissingWool()
    {
        var type = EntityRegistry.Require(CloudSheep.EntityName);
        var shorn = new CloudSheep(type, Vector3.Zero, spawnIn: false);
        shorn.TryShear();
        var mirror = new CloudSheep(type, Vector3.Zero, spawnIn: false);
        Assert.True(mirror.IsWoolly);
        mirror.MirrorNetPosture(shorn.NetPosture);
        Assert.False(mirror.IsWoolly);
        Assert.False(mirror.IsFloating);
        mirror.MirrorNetPosture(new CloudSheep(type, Vector3.Zero, spawnIn: false).NetPosture);
        Assert.True(mirror.IsWoolly);
        mirror.MirrorNetPosture(mirror.PostureShowing(CloudSheep.FloatClip));
        Assert.True(mirror.IsFloating);
    }

    [Fact]
    public void AHerdNeedsRoomRoundIt()
    {
        var isle = new SkyIsle().Lay(-20, -20, 20, 20).Lay(40, -2, 44, 2);
        Assert.True(CloudSheepHerds.HasRoom(isle.Chunks, 0, SkyIsle.FeetY - 1, 0));
        Assert.False(CloudSheepHerds.HasRoom(isle.Chunks, 42, SkyIsle.FeetY - 1, 0));
    }

    [Fact]
    public void AStragglerIsDrawnBackToItsHerd()
    {
        var isle = new SkyIsle().Lay(-30, -30, 30, 30);
        var manager = NewManager();
        var drops = new DropManager();
        var straggler = At(manager, 15f, 0f);
        At(manager, 0f, 0f);
        At(manager, 1f, 2f);
        var lone = At(manager, 0f, -28f);
        manager.Update(Dt, isle.Chunks, drops, FarOff);
        Assert.True(straggler.WanderAnchor is { X: < 3f }, "it is not drawn to the others");
        Assert.Null(lone.WanderAnchor);
    }
}
