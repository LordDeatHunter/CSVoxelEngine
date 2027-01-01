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

/// <summary>The dungeons' sleepers (<see cref="DungeonSleepers"/>, <see cref="RiggedMob.Doze"/>).</summary>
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
}
