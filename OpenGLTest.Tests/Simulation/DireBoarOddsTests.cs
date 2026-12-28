using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The dire boar's counter (<see cref="DireBoarOdds"/>) as the wild animals keep it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DireBoarOddsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public DireBoarOddsTests()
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
    public void TheCountSurvivesAWorldsSave()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, EntitySaveCodec.FileName);
        File.WriteAllBytes(file, EntitySaveCodec.ToBytes(new EntitySaveData { BoarKills = 7 }));

        var world = new World(null!, null!, null!, null!, null!, null!, null, new ChunkSaveStore(_dir));
        Assert.True(world.SaveAndDispose());

        Assert.Equal(7, EntitySaveCodec.TryParse(File.ReadAllBytes(file))!.BoarKills);
    }
}
