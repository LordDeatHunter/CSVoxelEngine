using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Tower;

public sealed class TowerAltarTests
{
    public TowerAltarTests() => TestContent.EnsureLoaded();

    private const int CenterX = 8;
    private const int CenterZ = 8;

    private const float Dt = 0.1f;

    // Two floors (bands -12..-6 and -6..-1) with no piles or doors of their own: the altar stands at (8, 0, 8), the
    // test world's stone floor, so the king rises with its feet on the floor at y = 1
    private static TowerRecord Record() => TowerRecord.Build((5, -3), CenterX, CenterZ, 12,
    [
        (-12, -6, System.Array.Empty<(int, int, int)>(), System.Array.Empty<(int, int, int)>()),
        (-6, -1, System.Array.Empty<(int, int, int)>(), System.Array.Empty<(int, int, int)>()),
    ], hasSite: false);

    private static TowerManager Authoritative() => Authoritative(out _);

    private static TowerManager Authoritative(out ChunkManager chunks)
    {
        chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var writer = new TowerBlockWriter(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(),
            null);
        return new TowerManager(writer, (_, _) => null);
    }

    private static SkeletonKingManager Kings() => new(EntityRegistry.Require(SkeletonKing.EntityName));

    // Opens every door, begins the ritual and runs the altars until the king has risen
    private static SkeletonKing Raise(TowerManager towers, TowerRecord record, SkeletonKingManager kings)
    {
        OpenAll(record);
        Assert.Equal(AltarVerdict.Begin, Begin(towers, record));
        var steps = (int)(MobConfig.SkeletonKingRitualSeconds / Dt) + 2;
        for (var i = 0; i < steps && record.AltarState == TowerAltarState.Ritual; i++)
            towers.UpdateAltars(Dt, kings, null);
        Assert.Equal(TowerAltarState.Awake, record.AltarState);
        return Assert.Single(kings.Mobs);
    }

    private static void OpenAll(TowerRecord record)
    {
        foreach (var floor in record.Floors) floor.DoorOpen = true;
    }

    private static AltarVerdict Begin(TowerManager towers, TowerRecord record)
    {
        var (x, y, z) = record.AltarCell;
        return towers.BeginRitual(x, y, z);
    }

    [Fact]
    public void TheRitualIsRefusedWhileAnyFloorIsSealed()
    {
        var towers = Authoritative();
        var record = towers.Track(Record());
        record.Floors[0].DoorOpen = true;

        Assert.Equal(AltarVerdict.Sealed, Begin(towers, record));
        Assert.Equal(TowerAltarState.Dormant, record.AltarState);

        // Opening the last door lifts the seal
        record.Floors[1].DoorOpen = true;
        Assert.Equal(AltarVerdict.Begin, Begin(towers, record));
    }

    [Fact]
    public void ADefeatedAltarNeverBeginsAgain()
    {
        var towers = Authoritative();
        var record = towers.Track(Record());
        OpenAll(record);
        towers.MarkDefeated(record);

        Assert.True(record.BossDefeated);
        Assert.Equal(AltarVerdict.Defeated, Begin(towers, record));
        Assert.Equal(TowerAltarState.Defeated, record.AltarState);
    }

    [Fact]
    public void TheKingRisesOnceAfterTheRitual()
    {
        var towers = Authoritative(out var chunks);
        var record = towers.Track(Record());
        var kings = Kings();
        OpenAll(record);
        Begin(towers, record);

        // Nothing rises while the ritual still runs
        towers.UpdateAltars(MobConfig.SkeletonKingRitualSeconds * 0.5f, kings, null);
        Assert.Equal(TowerAltarState.Ritual, record.AltarState);
        Assert.Empty(kings.Mobs);

        towers.UpdateAltars(MobConfig.SkeletonKingRitualSeconds, kings, null);
        Assert.Equal(TowerAltarState.Awake, record.AltarState);
        var king = Assert.Single(kings.Mobs);
        Assert.Equal(record.Key, king.Home.Tower);
        // It stands over the altar, its feet on top of the altar block
        var (x, y, z) = record.AltarCell;
        Assert.Equal(x + 0.5f, king.Position.X, 3);
        Assert.Equal(z + 0.5f, king.Position.Z, 3);
        Assert.Equal(y + 1f, king.Position.Y - king.BodyHalfHeight, 3);

        // The fight goes on: later frames never raise a second king
        var drops = new DropManager();
        IReadOnlyList<IMobTarget> targets = [new StubTarget(StubTarget.EyeAt(new Vector3(x + 6.5f, 1f, z + 0.5f)))];
        for (var i = 0; i < 60; i++)
        {
            kings.Update(1f / 60f, chunks, drops, targets);
            towers.UpdateAltars(1f / 60f, kings, null);
        }
        Assert.Single(kings.Mobs);
        Assert.Equal(TowerAltarState.Awake, record.AltarState);
        Assert.Equal(AltarVerdict.Awake, Begin(towers, record));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AKingThatLeavesUnkilledFreesTheRitual(bool nobodyInPlay)
    {
        var towers = Authoritative(out var chunks);
        var record = towers.Track(Record());
        var kings = Kings();
        var king = Raise(towers, record, kings);
        var drops = new DropManager();
        IReadOnlyList<IMobTarget> targets = nobodyInPlay
            ? []
            : [new StubTarget(StubTarget.EyeAt(new Vector3(CenterX + 500f, 1f, CenterZ)))];

        kings.Update(1f / 60f, chunks, drops, targets);
        towers.UpdateAltars(1f / 60f, kings, null);

        Assert.True(king.IsDying);
        Assert.True(king.Health > 0);
        Assert.Equal(TowerAltarState.Dormant, record.AltarState);
        Assert.False(record.BossDefeated);
        Assert.Equal(AltarVerdict.Begin, Begin(towers, record));
    }

    [Fact]
    public void AKillDefeatsTheTowerTheSameFrame()
    {
        var towers = Authoritative(out var chunks);
        var record = towers.Track(Record());
        var kings = Kings();
        var announced = 0;
        towers.BossDefeated += _ => announced++;
        var king = Raise(towers, record, kings);

        // Killed with no king update in between: the death has not even started
        king.TakeDamage(king.Health);
        Assert.False(king.IsDying);
        towers.SettleAltars(kings, null);
        Assert.Equal(TowerAltarState.Defeated, record.AltarState);
        Assert.Equal(1, announced);

        // Its death plays out and it is removed: the tower stays defeated and is announced once
        var drops = new DropManager();
        for (var i = 0; i < 600 && kings.Mobs.Count > 0; i++)
        {
            kings.Update(1f / 60f, chunks, drops, []);
            towers.UpdateAltars(1f / 60f, kings, null);
            Assert.Equal(TowerAltarState.Defeated, record.AltarState);
        }
        Assert.Empty(kings.Mobs);
        Assert.Equal(1, announced);
        Assert.Equal(AltarVerdict.Defeated, Begin(towers, record));
        towers.UpdateAltars(MobConfig.SkeletonKingRitualSeconds * 2f, kings, null);
        Assert.Empty(kings.Mobs);
    }
}
