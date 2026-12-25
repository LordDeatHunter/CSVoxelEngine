using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>
/// A Lost Garden belongs to its own mobs: no spawner places an animal, a critter or a jellyfish in it, however its halls
/// read (sky island floors), while a forced spawn still lands there; and a wild flyer outside never drifts in through the
/// open mouth, though one already inside flies as it likes.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenNatureTests
{
    private const float Dt = 1f / 30f;

    private static WildlifeManager Wildlife() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static Vector3 MiddleOf(GardenSite site, GardenSpace space)
    {
        var (x, z) = site.ToWorld(space.Box.CenterU, space.Box.CenterV);
        return new Vector3(x + 0.5f, space.FloorY + 2.5f, z + 0.5f);
    }

    // The outermost point indoors on the way straight out of the dungeon from the first hub, and the point past it
    private static (Vector3 Inside, Vector3 Outside) Threshold(GardenSite site, Vector3 way)
    {
        var at = MiddleOf(site, site.Layout.HubOf(1));
        Assert.True(GardenPlacement.IsIndoors(at));
        at += way * (site.MaxX - site.MinX);
        while (!GardenPlacement.IsIndoors(at)) at -= way;
        return (at, at + way);
    }

    [Fact]
    public void No_kind_of_animal_is_placed_in_it_but_a_forced_one_is() => TestGardens.WithFirst(site =>
    {
        var inside = MiddleOf(site, site.Layout.BossHall);
        var onTheHill = new Vector3(site.CenterX + 0.5f, site.BaseY + 2f, site.CenterZ + 0.5f);
        var beyond = new Vector3(site.MaxX + 60f, inside.Y, inside.Z);
        foreach (var name in WildlifeSpecies.Names)
        {
            var wildlife = Wildlife();
            Assert.Null(wildlife.SpawnNaturally(name, inside));
            Assert.Null(wildlife.SpawnNaturally(name, onTheHill));
            Assert.NotNull(wildlife.SpawnNaturally(name, beyond));
            Assert.NotNull(wildlife.Spawn(name, inside));
        }
    });

    [Fact]
    public void A_player_in_the_boss_hall_draws_no_sky_animals_into_it() => TestGardens.WithFirst(site =>
    {
        var hall = site.Layout.BossHall;
        var middle = MiddleOf(site, hall);
        var chunks = FloorRound(middle, hall.FloorY);
        IMobTarget[] targets = [new StubTarget(middle)];
        var placed = 0;
        for (var round = 0; round < 8; round++)
        {
            var wildlife = Wildlife();
            var seen = new HashSet<Animal>();
            for (var turn = 0; turn < 10; turn++)
            {
                wildlife.Update(WildlifeConfig.SpawnIntervalSeconds + 0.01f, chunks, new DropManager(), targets);
                foreach (var animal in wildlife.Mobs)
                {
                    if (!seen.Add(animal)) continue;
                    placed++;
                    Assert.False(MobCaps.IsClosedToNature(animal.Position), $"{animal.Kind} spawned at {animal.Position}");
                }
            }
        }

        // The same floor does draw them where it runs on past the garden
        Assert.True(placed > 0, "nothing spawned anywhere");
    });

    [Fact]
    public void Its_threshold_stops_a_drifter_like_a_wall_from_outside_only() => TestGardens.WithFirst(site =>
    {
        foreach (var way in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
        {
            var (inside, outside) = Threshold(site, way);
            Assert.Equal(way * 3f, FlightSteering.KeepOutdoors(inside, way * 3f));
            Assert.Equal(way * 3f, FlightSteering.KeepOutdoors(outside, way * 3f));

            // Straight at it and slantwise, for long enough to have crossed it many times over
            var across = new Vector3(way.Z, 0f, way.X);
            foreach (var velocity in new[] { way * -6f, way * -4f + across * 4f, way * -4f - Vector3.UnitY * 2f })
            {
                var at = outside;
                for (var t = 0f; t < 6f; t += Dt)
                {
                    at += FlightSteering.KeepOutdoors(at, velocity) * Dt;
                    Assert.False(GardenPlacement.IsIndoors(at), $"it got in at {at}");
                }
            }
        }
    });

    [Fact]
    public void A_jellyfish_adrift_before_it_never_goes_in() => TestGardens.WithFirst(site =>
    {
        // No chunk is loaded, so nothing but the garden itself is in its way
        var chunks = new ChunkManager(null!);
        var drops = new DropManager();
        var (_, outside) = Threshold(site, Vector3.UnitX);
        var wildlife = Wildlife();
        var jelly = wildlife.Spawn(SkyJellyfish.EntityName, outside + Vector3.UnitX, spawnIn: false)!;
        IMobTarget[] targets = [new StubTarget(outside + new Vector3(20f, 0f, 0f)) { IsFlying = true }];
        for (var t = 0f; t < 180f; t += Dt)
        {
            wildlife.Update(Dt, chunks, drops, targets);
            Assert.False(GardenPlacement.IsIndoors(jelly.Position), $"it drifted in at {jelly.Position}");
        }
    });

    // Loaded air over one flat stone floor at the hall's own row, out past the garden's edge
    private static ChunkManager FloorRound(Vector3 middle, int floorY)
    {
        var chunks = new ChunkManager(null!);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var (x, _, z) = middle.BlockCell();
        var (midX, floorChunk, midZ) = (x >> Chunk.SizeShift, floorY >> Chunk.SizeShift, z >> Chunk.SizeShift);
        for (var cx = midX - 5; cx <= midX + 5; cx++)
        for (var cz = midZ - 5; cz <= midZ + 5; cz++)
        for (var cy = floorChunk; cy <= floorChunk + 2; cy++)
        {
            var at = new Vector3(cx, cy, cz);
            var chunk = new Chunk(null!, at, generateBlockData: false) { IsBlockDataReady = true };
            chunks.Chunks[at] = chunk;
            if (cy != floorChunk) continue;
            for (var lx = 0; lx < Chunk.Size; lx++)
            for (var lz = 0; lz < Chunk.Size; lz++)
                chunk.SetBlockRaw(lx, floorY & Chunk.SizeMask, lz, stone, 0);
        }
        return chunks;
    }
}
