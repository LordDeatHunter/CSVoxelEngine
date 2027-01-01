using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The counters behind the dire boar and the T-rex (<see cref="MinibossOdds"/>) as the wild animals keep them.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MinibossOddsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public MinibossOddsTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void BoarsAPlayerKillsRaiseTheChanceOfOneDireBoarAtATimeAndItsDeathStartsOver()
    {
        var caps = new MobCaps { WorldTime = MobConfig.MinibossGraceSeconds + 1 };
        var wildlife = new WildlifeManager(
            [EntityRegistry.Require(Boar.EntityName), EntityRegistry.Require(Boar.DireEntityName)], caps);
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var at = new Vector3(8f, 3f, 8f);

        void Die(string kind, bool byPlayer)
        {
            var mob = wildlife.Spawn(kind, at, spawnIn: false)!;
            mob.Slay();
            if (byPlayer) mob.KillerQuests = new QuestLog(QuestRegistry.Book);
            wildlife.Update(0.05f, chunks, new DropManager(), []);
        }

        Assert.False(wildlife.TurnsDire(at, roll: 0f));
        Die(Boar.EntityName, byPlayer: false);
        Assert.Equal(0, wildlife.DireBoars.Kills);

        var last = 0f;
        for (var i = 0; i < 40; i++)
        {
            Die(Boar.EntityName, byPlayer: true);
            Assert.InRange(wildlife.DireBoars.Chance, MathF.BitIncrement(last), MathF.BitDecrement(1f));
            last = wildlife.DireBoars.Chance;
        }
        Assert.True(wildlife.TurnsDire(at, roll: 0f));
        Assert.False(wildlife.TurnsDire(at, roll: last));

        // While one lives another is refused, and the count waits for it
        var kills = wildlife.DireBoars.Kills;
        var dire = wildlife.Spawn(Boar.DireEntityName, at, spawnIn: false)!;
        Assert.False(wildlife.TurnsDire(at, roll: 0f));
        Assert.Equal(kills, wildlife.DireBoars.Kills);

        dire.Slay();
        wildlife.Update(0.05f, chunks, new DropManager(), []);
        Assert.Equal(0, wildlife.DireBoars.Kills);
    }

    [Fact]
    public void DinosaursKilledMakeATRexLikelierAndASavedOneStillKeepsTheNextAway()
    {
        var at = new Vector3(8f, 3f, 8f);
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        WildlifeManager Jungle() => new(
            [EntityRegistry.Require(Raptor.EntityName), EntityRegistry.Require(TRex.EntityName)],
            new MobCaps { WorldTime = MobConfig.MinibossGraceSeconds + 1 });

        var before = Jungle();
        Assert.False(before.TurnsTRex(at, roll: 0f));
        var raptor = before.Spawn(Raptor.EntityName, at, spawnIn: false)!;
        raptor.Slay();
        raptor.KillerQuests = new QuestLog(QuestRegistry.Book);
        before.Update(0.05f, chunks, new DropManager(), []);
        Assert.True(before.TurnsTRex(at, roll: 0f));

        // Woken and hurt, then saved: the loaded world has it as it was, and lets no second one in
        var rex = Assert.IsType<TRex>(before.Spawn(TRex.EntityName, at, spawnIn: false));
        rex.TakeDamage(10);
        var saved = MobSaveCodec.Capture(rex, ammo: null);
        Assert.False(before.TurnsTRex(at, roll: 0f));

        var after = Jungle();
        after.TRexes.Restore(before.TRexes.Kills);
        Assert.True(after.TurnsTRex(at, roll: 0f));
        var restored = Assert.IsType<TRex>(after.Spawn(TRex.EntityName, at, spawnIn: false));
        restored.RestoreHabit(saved.Habit!.Value);
        Assert.True(restored.IsUp);
        Assert.False(after.TurnsTRex(at, roll: 0f));
    }

    [Fact]
    public void TheCountsSurviveAWorldsSave()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, EntitySaveCodec.FileName);
        File.WriteAllBytes(file, EntitySaveCodec.ToBytes(new EntitySaveData { BoarKills = 7, DinosaurKills = 9 }));

        var world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        Assert.True(world.SaveAndDispose());

        var saved = EntitySaveCodec.TryParse(File.ReadAllBytes(file))!;
        Assert.Equal(7, saved.BoarKills);
        Assert.Equal(9, saved.DinosaurKills);
    }
}
