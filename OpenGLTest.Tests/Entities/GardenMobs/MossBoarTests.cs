using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>The moss boar's rules: its charge runs one straight line and hits whoever stays in it once, a step aside after
/// the pawing dodges it, a wall stuns it and opens it to harder blows, and one that harries goes for the shooter or the
/// farthest player.</summary>
public sealed class MossBoarTests
{
    private const float Dt = 1f / 60f;
    private const float Row = 8.5f;

    private readonly ChunkManager _chunks;
    private readonly GardenMobManager _manager;
    private readonly DropManager _drops = new();
    private readonly MossBoar _boar;

    public MossBoarTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        _manager = new GardenMobManager(_chunks, EntityRegistry.TryGet);
        Assert.True(_manager.TrySpawn(MossBoar.EntityName, new Vector3(0.5f, 1f, Row), out var mob));
        _boar = Assert.IsType<MossBoar>(mob);
    }

    private static StubTarget PlayerAt(float x, float z = Row) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    private void Step(IMobTarget target) => _manager.Update(Dt, _drops, [target]);

    private void RunUntil(IMobTarget target, Func<bool> done, float seconds, string what)
    {
        for (var t = 0f; t < seconds && !done(); t += Dt) Step(target);
        Assert.True(done(), what);
    }

    [Fact]
    public void AChargeRunsStraightAndHitsWhoeverStaysInItsWayOnce()
    {
        var target = PlayerAt(11.5f);
        RunUntil(target, () => _boar.Stance == BoarStance.Charging, 8f, "the boar never charged");
        Assert.Equal(0, target.HitsTaken);
        for (var t = 0f; t < 4f && _boar.Stance == BoarStance.Charging; t += Dt)
        {
            Step(target);
            Assert.True(MathF.Abs(_boar.Position.Z - Row) < 0.6f, "the charge left its line");
        }
        Assert.Equal(1, target.HitsTaken);
        Assert.True(target.LastKnockback.X > 0f, "the charge threw its target back the way it came");
    }

    [Fact]
    public void AStepAsideAfterThePawingDodgesTheCharge()
    {
        var target = PlayerAt(11.5f);
        RunUntil(target, () => _boar.Stance == BoarStance.Charging, 8f, "the boar never charged");
        target.Eye += new Vector3(0f, 0f, 3f);
        for (var t = 0f; t < 4f && _boar.Stance == BoarStance.Charging; t += Dt)
        {
            Step(target);
            Assert.True(MathF.Abs(_boar.Position.Z - Row) < 0.6f, "the charge turned after its target");
        }
        Assert.Equal(0, target.HitsTaken);
    }

    [Fact]
    public void AWallStunsAChargingBoarAndOpensItToHarderBlowsForAWhile()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var y = 1; y <= 4; y++)
        for (var z = 3; z <= 13; z++)
            _chunks.Chunks[Vector3.Zero].SetBlockRaw(13, y, z, stone, 0);
        var target = PlayerAt(11.5f);
        var calm = _boar.ScaleDamage(100, target.Eye);

        RunUntil(target, () => _boar.Stance == BoarStance.Charging, 8f, "the boar never charged");
        target.Eye += new Vector3(0f, 0f, 3f);
        RunUntil(target, () => _boar.Stance != BoarStance.Charging, 4f, "the charge never ended");
        Assert.Equal(BoarStance.Stunned, _boar.Stance);
        Assert.True(_boar.ScaleDamage(100, target.Eye) > calm);

        var at = _boar.Position;
        Step(target);
        Assert.True(Vector3.Distance(at, _boar.Position) < 0.1f, "a stunned boar walked on");
        RunUntil(target, () => _boar.Stance == BoarStance.Calm, 6f, "the boar never got over it");
        Assert.Equal(calm, _boar.ScaleDamage(100, target.Eye));
    }

    [Fact]
    public void AHarryingBoarGoesForTheShooterThenForTheFarthestAndForAnImmuneOneLast()
    {
        var bow = ContentRegistry.RequireItem("bow").Id;
        var near = PlayerAt(3f);
        var shooter = PlayerAt(9f);
        var far = PlayerAt(15f);
        shooter.HeldItem = bow;
        IMobTarget[] targets = [near, shooter, far];

        Assert.Equal(1, MossBoar.PickHarried(targets, _boar.Position));
        shooter.HeldItem = 0;
        Assert.Equal(2, MossBoar.PickHarried(targets, _boar.Position));
        far.IsFlying = true;
        Assert.Equal(1, MossBoar.PickHarried(targets, _boar.Position));
        near.IsDead = shooter.IsDead = true;
        Assert.Equal(2, MossBoar.PickHarried(targets, _boar.Position));
        far.IsDead = true;
        Assert.Equal(-1, MossBoar.PickHarried(targets, _boar.Position));
        Assert.Equal(-1, MossBoar.PickHarried([PlayerAt(GardenMobConfig.BoarHarryRadiusBlocks + 5f)], _boar.Position));
    }
}
