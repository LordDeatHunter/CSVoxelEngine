using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures.Dungeons;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dungeons;

/// <summary>
/// The dungeons' sleepers (<see cref="DungeonSleepers"/>, <see cref="RiggedMob.Doze"/>): a sleeper lies down dormant on
/// an occupied bed near a player and nowhere else; it wakes to a player too close but not to one sneaking at that distance;
/// a hit on it lands harder and wakes it and the pack round it; a chest opened in the dungeon wakes them all; a woken
/// sleeper keeps its bed, which lays no second one down while it lives; a killed sleeper vacates its bed for good, while one
/// that despawns, asleep or awake, leaves it to lay another; sleepers are never saved; and every sleeper bed names a kind
/// that can lie down.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DungeonSleepersTests
{
    public DungeonSleepersTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    // A hideout near the origin with its beds, each written into a bare loaded chunk (nothing else around), the goblins'
    // manager, the tracker, and the bed states it wrote
    private sealed class Rig
    {
        public readonly ChunkManager Chunks = new(null!);
        public readonly GoblinManager Goblins = new(EntityRegistry.Require("goblin"));
        public readonly List<(int X, int Y, int Z, string Entity)> Beds;
        public readonly DungeonSite Site;
        public readonly DungeonSleepers Sleepers;

        public Rig()
        {
            var spec = DungeonRegistry.All.Single(s => s.Name == "goblin_hideout");
            Site = Enumerable.Range(-8, 17).SelectMany(cx => Enumerable.Range(-8, 17).Select(cz => (cx, cz)))
                       .Select(c => DungeonPlacement.SiteOf(spec, c.cx, c.cz))
                       .FirstOrDefault(s => s != null && SleeperCells.Of(s).Count >= 3)
                   ?? throw new Xunit.Sdk.XunitException("no hideout with beds near the origin");
            Beds = SleeperCells.Of(Site);
            foreach (var (x, y, z, entity) in Beds)
            {
                var chunkPos = new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
                if (!Chunks.Chunks.TryGetValue(chunkPos, out var chunk))
                {
                    chunk = new Chunk(null!, chunkPos, generateBlockData: false) { IsBlockDataReady = true };
                    Chunks.Chunks[chunkPos] = chunk;
                }
                chunk.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask, BedId(entity), 0);
            }
            Sleepers = new DungeonSleepers(Spawn, (x, y, z, state) =>
                Chunks.ChunkAt(x, y, z)!.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask,
                    Chunks.GetBlockGlobal(x, y, z), state));
        }

        private Mob? Spawn(string entity, Vector3 feet) => entity == Goblin.ChieftainEntityName
            ? Goblins.SpawnChieftain(Goblins.ChieftainCenterAt(feet))
            : Goblins.Spawn(feet + new Vector3(0f, Goblin.Height * 0.5f, 0f));

        private static ushort BedId(string entity) =>
            BlockType.ById.First(t => t?.SleeperEntity == entity)!.Id;

        public Vector3 BedFeet(int i) => new(Beds[i].X + 0.5f, Beds[i].Y, Beds[i].Z + 0.5f);

        public bool Occupied(int i) =>
            SleeperBed.IsOccupied(Chunks.GetStateGlobal(Beds[i].X, Beds[i].Y, Beds[i].Z));

        // The living goblin on bed i (a despawning or slain one fades out where it lay)
        public Goblin On(int i) => Goblins.Goblins.Single(g => !g.IsDying && !g.IsDead && Lies(g, i));

        public bool Lies(Goblin g, int i) =>
            new Vector2(g.Position.X - BedFeet(i).X, g.Position.Z - BedFeet(i).Z).Length() < 0.01f;

        // A tick long enough to run the bed scan
        public void Tick(params IMobTarget[] targets) => Sleepers.Update(MobConfig.SleeperScanSeconds, Chunks, targets, targets);
    }

    // A spot far enough from every bed not to wake one, but close enough to lay them all down
    private static Vector3 Watcher(Rig rig)
    {
        var center = new Vector3((float)rig.Beds.Average(b => b.X), (float)rig.Beds.Average(b => b.Y) + 1.6f,
            (float)rig.Beds.Average(b => b.Z));
        return center + new Vector3(0f, MobConfig.SleeperWakeRadiusBlocks + MobConfig.SleeperAlarmRadiusBlocks + 2f, 0f);
    }

    [Fact]
    public void EverySleeperBedNamesAKindThatCanLieDown()
    {
        var beds = BlockType.ById.Where(t => t?.SleeperEntity != null).ToList();
        Assert.NotEmpty(beds);
        foreach (var bed in beds)
        {
            var type = EntityRegistry.Require(bed!.SleeperEntity!);
            Assert.True(type.Model.Animations.Any(a => a.Name == RiggedMob.SleepClip),
                $"{bed.Name}'s sleeper {type.Name} has no {RiggedMob.SleepClip} clip");
        }
    }

    [Fact]
    public void ASleeperLiesDownDormantOnAnOccupiedBedNearAPlayerOnly()
    {
        var rig = new Rig();
        rig.Tick(new StubTarget(Watcher(rig) + new Vector3(500f, 0f, 0f)));
        Assert.Empty(rig.Goblins.Goblins);

        // A vacated bed lays nobody down
        var vacated = rig.Beds[0];
        rig.Chunks.ChunkAt(vacated.X, vacated.Y, vacated.Z)!.SetBlockRaw(vacated.X & Chunk.SizeMask, vacated.Y & Chunk.SizeMask,
            vacated.Z & Chunk.SizeMask, rig.Chunks.GetBlockGlobal(vacated.X, vacated.Y, vacated.Z), SleeperBed.VacatedBit);

        rig.Tick(new StubTarget(Watcher(rig)));
        Assert.Equal(rig.Beds.Count - 1, rig.Goblins.Goblins.Count);
        Assert.All(rig.Goblins.Goblins, g => Assert.True(g.IsDormant));
        Assert.Equal(rig.Beds.Count - 1, rig.Sleepers.DormantCount);
        // No bed holds its sleeper's body fast: one that starts inside a solid shape could never walk off it
        Assert.All(rig.Goblins.Goblins, g => Assert.False(BoxSweep.IsColliding(g.Position,
            new Vector3(g.BodyHalfExtent, g.BodyHalfHeight, g.BodyHalfExtent), rig.Chunks)));
        // Each bed holds one: a second scan lays nobody more down
        rig.Tick(new StubTarget(Watcher(rig)));
        Assert.Equal(rig.Beds.Count - 1, rig.Goblins.Goblins.Count);
    }

    [Fact]
    public void ASleeperWakesToAPlayerTooCloseButNotToOneSneakingAtThatDistance()
    {
        var rig = new Rig();
        var watcher = new StubTarget(Watcher(rig));
        rig.Tick(watcher);
        var bed = rig.BedFeet(0);
        var close = new StubTarget(bed + new Vector3(0f, MobConfig.SleeperWakeRadiusBlocks * 0.8f, 0f)) { IsSneaking = true };
        rig.Tick(close);
        Assert.True(rig.On(0).IsDormant);
        Assert.True(rig.Occupied(0));

        close.IsSneaking = false;
        rig.Tick(close);
        Assert.False(rig.On(0).IsDormant);
        Assert.True(rig.On(0).IsSleeper);
    }

    [Fact]
    public void AHitOnASleeperLandsHarderAndWakesItAndThePackRoundIt()
    {
        var rig = new Rig();
        var watcher = new StubTarget(Watcher(rig));
        rig.Tick(watcher);
        var struck = rig.On(0);
        var before = struck.Health;
        struck.TakeDamage(1);
        Assert.Equal(before - MobConfig.SleeperAmbushFactor, struck.Health);
        Assert.False(struck.IsDormant);

        rig.Tick(watcher);
        for (var i = 1; i < rig.Beds.Count; i++)
        {
            var near = Vector3.Distance(rig.BedFeet(i), rig.BedFeet(0)) <= MobConfig.SleeperAlarmRadiusBlocks - 1f;
            if (near) Assert.False(rig.On(i).IsDormant, $"the sleeper on bed {i}, near the struck one, slept on");
        }
    }

    [Fact]
    public void AChestOpenedInTheDungeonWakesEverySleeperInIt()
    {
        var rig = new Rig();
        rig.Tick(new StubTarget(Watcher(rig)));
        Assert.NotEqual(0, rig.Sleepers.DormantCount);

        rig.Sleepers.AlarmChest(rig.Chunks, (rig.Site.CenterX, rig.Site.FloorY + 1, rig.Site.CenterZ));
        Assert.Equal(0, rig.Sleepers.DormantCount);
        Assert.All(rig.Goblins.Goblins, g => Assert.False(g.IsDormant));
    }

    [Fact]
    public void AWokenSleeperHoldsItsBedUntilKilledAndOneThatDespawnsAwakeIsLaidDownAgain()
    {
        var rig = new Rig();
        var watcher = new StubTarget(Watcher(rig));
        rig.Tick(watcher);
        var count = rig.Goblins.Goblins.Count;
        rig.Sleepers.AlarmChest(rig.Chunks, (rig.Site.CenterX, rig.Site.FloorY + 1, rig.Site.CenterZ));
        var despawned = rig.On(0);
        var killed = rig.On(1);

        // Awake and alive, every sleeper still holds its bed, and no bed lays a second one down
        rig.Tick(watcher);
        Assert.Equal(count, rig.Goblins.Goblins.Count);
        for (var i = 0; i < rig.Beds.Count; i++) Assert.True(rig.Occupied(i));

        // The player died and respawned far off: the awake one fades out alive; the other is slain
        despawned.BeginDying();
        killed.Slay();
        rig.Tick(watcher);
        Assert.True(rig.Occupied(0));
        Assert.False(rig.Occupied(1));

        rig.Tick(watcher);
        Assert.NotSame(despawned, rig.On(0));
        Assert.True(rig.On(0).IsDormant);
        Assert.DoesNotContain(rig.Goblins.Goblins, g => g != killed && rig.Lies(g, 1));
    }

    [Fact]
    public void ASleeperThatDespawnsAsleepLeavesItsBedToLayAnotherWhileAKilledOneIsGoneForGood()
    {
        var rig = new Rig();
        var watcher = new StubTarget(Watcher(rig));
        rig.Tick(watcher);
        var despawned = rig.On(0);
        var killed = rig.On(1);
        despawned.BeginDying();
        killed.Slay();
        rig.Tick(watcher);
        Assert.True(rig.Occupied(0));
        Assert.False(rig.Occupied(1));

        rig.Tick(watcher);
        Assert.NotSame(despawned, rig.On(0));
        Assert.True(rig.On(0).IsDormant);
        Assert.DoesNotContain(rig.Goblins.Goblins, g => g != killed && rig.Lies(g, 1));
    }

    [Fact]
    public void AMirrorLiesDownAndGetsUpAsToldWithoutRaisingAnAlarm()
    {
        var goblin = new GoblinManager(EntityRegistry.Require("goblin")).Spawn(new Vector3(0f, 10f, 0f), torches: 2)!;
        goblin.MirrorDormant(true);
        Assert.True(goblin.IsDormant);
        Assert.Equal(Goblin.DormantNetBit | 2, goblin.NetItemField);
        goblin.MirrorDormant(false);
        Assert.False(goblin.IsDormant);
        Assert.False(goblin.TakeRoused());
        Assert.Equal(2, goblin.NetItemField);
    }
}
