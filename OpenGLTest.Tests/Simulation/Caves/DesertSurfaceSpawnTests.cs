using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// How many scorpions and mummies a desert's surface really brings, run through the managers a world runs: slimes,
/// goblins and the cave mobs spawning round one fighting player on flat sand under the shared caps, so the night's crowd
/// counts against its mummies as it does in play.
/// </summary>
public sealed class DesertSurfaceSpawnTests
{
    private const float Step = 0.1f;
    private const float Hours = 5f;
    private const int Reach = 6;

    public DesertSurfaceSpawnTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ADesertNightBringsAsManyMummiesAsADesertDayBringsScorpions()
    {
        var day = Count(night: 0f);
        var night = Count(night: 1f);

        // Some 630 each: chance alone stays well inside a quarter either way
        Assert.InRange(night.Mummies / (double)day.Scorpions, 0.75, 1.33);
        // By day a mummy is the exception
        Assert.InRange(day.Mummies, 1, day.Scorpions / 2);
    }

    // The scorpions and mummies that turned up in Hours of play under a held sky
    private static (int Scorpions, int Mummies) Count(float night)
    {
        var chunks = FlatDesert();
        var caps = new MobCaps();
        var slimes = new SlimeManager(EntityRegistry.Require("slime"), caps);
        var goblins = new GoblinManager(EntityRegistry.Require("goblin"), caps);
        var cave = new CaveMobManager(null, null, null, caps, scorpionType: EntityRegistry.Require(Scorpion.EntityName),
            mummyType: EntityRegistry.Require(Mummy.EntityName));
        var drops = new DropManager();
        var eye = StubTarget.EyeAt(new Vector3(0.5f, 9f, 0.5f));
        IReadOnlyList<IMobTarget> targets = [new StubTarget(eye)];
        var seen = new HashSet<CaveMob>(ReferenceEqualityComparer.Instance);
        int scorpions = 0, mummies = 0;
        for (var i = 0; i < (int)(Hours * 3600f / Step); i++)
        {
            slimes.Update(Step, chunks, drops, targets, night);
            goblins.Update(Step, chunks, drops, targets, night: night);
            cave.Update(Step, chunks, drops, targets, night: night);
            foreach (var mob in cave.Mobs)
            {
                if (!seen.Add(mob)) continue;
                if (mob is Mummy) mummies++;
                else if (mob is Scorpion) scorpions++;
            }
            Slay(slimes.Slimes, eye);
            Slay(goblins.Goblins, eye);
            Slay(cave.Mobs, eye);
        }
        return (scorpions, mummies);
    }

    // The player fights: whatever reaches them falls
    private static void Slay(IEnumerable<Mob> mobs, Vector3 eye)
    {
        foreach (var mob in mobs)
            if (!mob.IsDying && Vector3.Distance(mob.Position, eye) < 4f)
                mob.BeginDying();
    }

    private static ChunkManager FlatDesert()
    {
        var source = new FlatWorldSource(-Reach, Reach, -Reach, Reach, 8, ContentRegistry.RequireBlock("sand").Id,
            Biome.Desert, warmth: 1f, wetness: 0f);
        var chunks = new ChunkManager(null!) { WorldSource = source };
        for (var cx = -Reach; cx <= Reach; cx++)
        for (var cz = -Reach; cz <= Reach; cz++)
        {
            var at = new Vector3(cx, 0, cz);
            var chunk = new Chunk(null!, at, generateBlockData: false);
            source.Fill(chunk);
            chunk.IsBlockDataReady = true;
            chunks.Chunks[at] = chunk;
        }
        return chunks;
    }
}
