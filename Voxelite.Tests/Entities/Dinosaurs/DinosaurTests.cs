using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using Xunit;
using TamingRules = VoxelEngine.Entities.Taming.Taming;

namespace VoxelEngine.Tests.Entities.Dinosaurs;

/// <summary>The one core rule of each dinosaur, played out in a walled hall: raptors leap in turns and the last one hunts on, a
/// pterodactyl dives without ever meeting a wall, a triceratops eats from a hand only once its crashes wore it out, and a
/// T-rex sleeps until it is disturbed and pays out once.</summary>
public sealed class DinosaurTests
{
    private const float Dt = 1f / 60f;
    private const int Low = -16;
    private const int High = 31;
    private const int Ceiling = 28;

    public DinosaurTests() => TestContent.EnsureLoaded();

    // A stone hall three chunks wide with walls, a ceiling and one pillar
    private static ChunkManager Hall()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = new ChunkManager(null!);
        for (var cx = -1; cx <= 1; cx++)
        for (var cy = 0; cy <= 1; cy++)
        for (var cz = -1; cz <= 1; cz++)
        {
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false) { IsBlockDataReady = true };
            chunks.Chunks[new Vector3(cx, cy, cz)] = chunk;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var (wx, wy, wz) = (cx * Chunk.Size + x, cy * Chunk.Size + y, cz * Chunk.Size + z);
                if (wy is 0 or >= Ceiling || wx is Low or High || wz is Low or High || (wx is 20 or 21 && wz is 20 or 21 && wy < 12))
                    chunk.SetBlockRaw(x, y, z, stone, 0);
            }
        }
        return chunks;
    }

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    private static T Put<T>(WildlifeManager manager, string name, float x, float z, float y = 1f) where T : Animal =>
        Assert.IsType<T>(manager.Spawn(name, new Vector3(x, y + WildlifeSpecies.HeightOf(name) * 0.5f, z), spawnIn: false));

    private static StubTarget PlayerAt(float x, float z) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    private static bool Until(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float seconds,
        Func<bool> done)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets);
            if (done()) return true;
        }
        return false;
    }

    [Fact]
    public void APackLeapsOneAtATimeAndTheLastOneHuntsOn()
    {
        var chunks = Hall();
        var manager = NewManager();
        var pack = Enumerable.Range(0, 4).Select(i => Put<Raptor>(manager, Raptor.EntityName, -10f + i * 2f, -8f)).ToList();
        var player = PlayerAt(8f, 8f);

        var together = 0;
        var leapt = new HashSet<Raptor>();
        Until(manager, chunks, [player], 40f, () =>
        {
            var leaping = pack.Where(r => r.IsRamming).ToList();
            together = Math.Max(together, leaping.Count);
            leapt.UnionWith(leaping);
            return false;
        });
        Assert.Equal(1, together);
        Assert.True(leapt.Count >= 2, "the pack should take turns");
        Assert.True(player.DamageTaken > 0, "the hunt should land a blow");

        foreach (var raptor in pack.Skip(1)) raptor.TakeDamage(raptor.MaxHealth * 10);
        var last = pack[0];
        last.TeleportTo(new Vector3(4f, 2f, 8f));
        var taken = player.DamageTaken;
        Assert.True(Until(manager, chunks, [player], 30f, () => player.DamageTaken > taken), "the last one should attack");
    }

    [Theory]
    [InlineData(Raptor.EntityName)]
    [InlineData(Pterodactyl.EntityName)]
    [InlineData(Triceratops.EntityName)]
    public void AWildDinosaurRoamsThroughTheNightAndDoesNotFade(string name)
    {
        var chunks = Hall();
        var manager = NewManager();
        var mob = manager.Spawn(name, new Vector3(0f, 12f, 0f), spawnIn: false)!;
        // Too far to be noticed, near enough to keep it in play
        var player = PlayerAt(60f, 0f);
        var drops = new DropManager();
        var walked = 0f;
        for (var t = 0f; t < MobConfig.MobIdleDespawnSeconds * 2f; t += Dt)
        {
            var from = mob.Position;
            manager.Update(Dt, chunks, drops, [player], night: 1f);
            walked += Vector2.Distance(new Vector2(from.X, from.Z), new Vector2(mob.Position.X, mob.Position.Z));
            Assert.False(mob.IsAsleep || mob.IsDying);
        }
        Assert.True(walked > 5f, $"it moved {walked} blocks");
    }

    [Fact]
    public void APterodactylDivesInTheOpenAndNeverMeetsAWall()
    {
        var chunks = Hall();
        var manager = NewManager();
        var flyer = Put<Pterodactyl>(manager, Pterodactyl.EntityName, 0f, 0f, 14f);
        var player = PlayerAt(8f, 8f);

        var clipped = 0f;
        var dived = false;
        Until(manager, chunks, [player], 90f, () =>
        {
            dived |= flyer.IsDiving;
            if (!flyer.IsPerched && !WingRoom.ClearAt(chunks, flyer.Position, 1.4f)) clipped += Dt;
            return false;
        });
        Assert.True(dived, "a player in the open should be dived at");
        Assert.True(player.DamageTaken > 0, "a dive at somebody who stands still should strike");
        Assert.True(clipped < 0.5f, $"its wings stood in the rock for {clipped} s");

        // Against the wall there is no room for a dive
        Assert.False(Pterodactyl.HasRoomToDive(chunks, new Vector3(-8f, 15f, 8f), new Vector3(Low + 1.6f, 2.5f, 8f), -Vector3.UnitX));
    }

    [Fact]
    public void ATRexSleepsThroughACarefulPlayerFightsOneWhoWokeItAndLeavesOneTooth()
    {
        var chunks = Hall();
        var manager = NewManager();
        var rex = Put<TRex>(manager, TRex.EntityName, 0f, 0f);
        var player = PlayerAt(9f, 0f);
        player.IsSneaking = true;
        Until(manager, chunks, [player], 20f, () => false);
        Assert.False(rex.IsUp || rex.ShowsHealthbar);

        rex.TakeDamage(1);
        Assert.True(Until(manager, chunks, [player], 20f, () => player.DamageTaken > 0), "awake it should land a blow");

        var drops = new DropManager();
        rex.TakeDamage(rex.MaxHealth * 10);
        for (var t = 0f; t < TRexConfig.DeathSeconds + 2f; t += Dt) manager.Update(Dt, chunks, drops, []);
        Assert.DoesNotContain(rex, manager.Mobs);
        var tooth = ContentRegistry.RequireItem("trex_tooth").Id;
        Assert.Equal(1, drops.Drops.Where(d => d.BlockId == tooth).Sum(d => d.Count));
    }

    [Fact]
    public void ATriceratopsEatsFromAHandOnlyOnceItsChargesWoreItOut()
    {
        var chunks = Hall();
        var manager = NewManager();
        var grazer = Put<Triceratops>(manager, Triceratops.EntityName, 0f, 8f);
        var food = ContentRegistry.ItemIds.Values.First(grazer.Type.Tame!.Accepts);
        // Always with the wall at their back, so a charge past them ends in the rock
        var player = PlayerAt(High - 1.5f, 8f);
        player.HeldItem = food;

        Until(manager, chunks, [player], 6f, () => false);
        Assert.False(grazer.IsProvoked);
        Assert.Equal(MobUseKind.RefuseFierce, TamingRules.Decide(grazer, food, false, false, "ana"));

        var crashes = 0;
        var dazed = false;
        grazer.TakeDamage(1);
        grazer.Resent(player.Eye);
        Assert.True(Until(manager, chunks, [player], 90f, () =>
        {
            if (grazer.IsDazed && !dazed) crashes++;
            dazed = grazer.IsDazed;
            // Run once it has crashed there: across the hall to the other wall
            if (dazed) player.Eye = StubTarget.EyeAt(new Vector3(grazer.Position.X > 8f ? Low + 2.5f : High - 1.5f, 1f, 8f));
            return grazer.IsWornOut;
        }), "charging the wall should wear it out");
        Assert.InRange(crashes, TriceratopsConfig.WearMin, TriceratopsConfig.WearMax);

        Assert.Equal(MobUseKind.Feed, TamingRules.Decide(grazer, food, false, false, "ana"));
        Assert.Equal(FeedResult.Tamed, TamingRules.Feed(grazer, 0f, "ana"));
        Assert.True(grazer.IsTamed);
        Assert.False(grazer.IsWornOut);
    }
}
