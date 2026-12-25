using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.Simulation.Garden.Restoration;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden.Restoration;

/// <summary>
/// Restoring water at work: every petrified thing turns into what its data names and into nothing else, one of a pile at a
/// time, only in that water, never while a mob has no place to go, and out of everybody's reach until it is done. The water
/// itself stays as it was laid, with no wall to hold it and other fluids beside it.
/// </summary>
public sealed class PetrifiedRestorerTests
{
    private const float Frame = 0.05f;
    private const int PoolX = 8, PoolZ = 8;

    private readonly ChunkManager _chunks = FloorWithPool();
    private readonly DropManager _drops = new();
    private readonly List<(string Name, Vector3 Feet)> _mobs = [];
    private bool _roomForMobs = true;

    private static ushort Restoring => ContentRegistry.RequireBlock("restoring_water").Id;

    private static IEnumerable<Item> Petrified => ItemRegistry.All.Where(i => i.Petrified != null);

    private static bool Flies(Item item) => item.Petrified!.EntityName is { } name && WildlifeSpecies.Flies(name);

    // A one-chunk world with a stone floor at y 0 and one cell of the restoring water on it
    private static ChunkManager FloorWithPool()
    {
        TestContent.EnsureLoaded();
        var chunks = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(PoolX, 1, PoolZ, Restoring, FluidState.Source);
        return chunks;
    }

    // Lays the pile into the cell; the drops are never moved here, so it stays there
    private void Lay(ushort id, int count = 1, int x = PoolX) =>
        Assert.True(_drops.SpawnRestored(id, new Vector3(x + 0.5f, 1.6f, PoolZ + 0.5f), Vector3.Zero, 0f, count: count));

    private void Soak(PetrifiedRestorer restorer, float seconds, Action? eachFrame = null)
    {
        var puzzles = new GardenPuzzles(new GardenManager(null), _chunks, new WorldSounds(null, serverMode: true), null);
        for (var t = 0f; t < seconds; t += Frame)
        {
            restorer.Update(Frame, puzzles, new WorldSounds(null, serverMode: true));
            eachFrame?.Invoke();
        }
    }

    private PetrifiedRestorer Restorer() => new(_chunks, _drops, (name, feet) =>
    {
        if (_roomForMobs) _mobs.Add((name, feet));
        return _roomForMobs;
    });

    private int Lying(ushort id) => _drops.Drops.Where(d => d.BlockId == id).Sum(d => d.Count);

    [Fact]
    public void Every_petrified_thing_turns_into_what_it_was_one_at_a_time()
    {
        const int pile = 3;
        Assert.Contains(Petrified, i => i.Petrified!.EntityName != null);
        foreach (var item in Petrified.Where(i => !i.Petrified!.IsKey))
        {
            _drops.Clear();
            _mobs.Clear();
            Lay(item.Id, pile);
            int Done() => _mobs.Count + (item.Petrified!.ItemId != 0 ? Lying(item.Petrified.ItemId) : 0);
            var before = 0;
            Soak(Restorer(), (pile + 1) * (GardenPlayConfig.RestoreSeconds + Frame), () =>
            {
                Assert.Equal(pile, Lying(item.Id) + Done());
                Assert.InRange(Done() - before, 0, 1);
                before = Done();
            });
            Assert.Equal(pile, Done());
            Assert.All(_mobs, mob => Assert.Equal(item.Petrified!.EntityName, mob.Name));
        }
    }

    [Fact]
    public void A_restored_mob_stands_on_dry_ground()
    {
        Lay(Petrified.First(i => i.Petrified!.EntityName != null && !Flies(i)).Id);
        AssertOnDryGround();
    }

    private void AssertOnDryGround()
    {
        Soak(Restorer(), GardenPlayConfig.RestoreSeconds + 2 * Frame);
        var (x, y, z) = Assert.Single(_mobs).Feet.BlockCell();
        Assert.Equal(BlockType.Air, _chunks.GetBlockGlobal(x, y, z));
        Assert.True(BlockType.IsSolid(_chunks.GetBlockGlobal(x, y - 1, z)));
    }

    [Fact]
    public void A_restored_flyer_comes_up_out_of_the_water_or_on_dry_ground_when_something_is_over_it()
    {
        var bird = Petrified.First(Flies).Id;
        Lay(bird);
        Soak(Restorer(), GardenPlayConfig.RestoreSeconds + 2 * Frame);
        Assert.Equal((PoolX, 2, PoolZ), Assert.Single(_mobs).Feet.BlockCell());

        _mobs.Clear();
        _chunks.Chunks[Vector3.Zero].SetBlockRaw(PoolX, 3, PoolZ, ContentRegistry.RequireBlock("stone").Id, 0);
        Lay(bird);
        AssertOnDryGround();
    }

    [Fact]
    public void A_restored_flyer_is_no_smaller_than_the_stone_it_was() =>
        Assert.All(Petrified.Where(Flies), item =>
            Assert.True(WildlifeSpecies.HalfExtentOf(item.Petrified!.EntityName!) >= ItemDrop.HalfExtent));

    [Fact]
    public void A_mob_without_room_stays_stone_until_there_is_some()
    {
        var stone = Petrified.First(i => i.Petrified!.EntityName != null).Id;
        Lay(stone);
        _roomForMobs = false;
        var restorer = Restorer();
        Soak(restorer, 3 * GardenPlayConfig.RestoreSeconds);
        Assert.Equal(1, Lying(stone));
        _roomForMobs = true;
        Soak(restorer, 2 * GardenPlayConfig.RestoreSeconds);
        Assert.Equal(0, Lying(stone));
        Assert.Single(_mobs);
    }

    [Fact]
    public void Nothing_turns_back_on_land_or_in_plain_water_nor_a_key_no_room_waits_for()
    {
        _chunks.Chunks[Vector3.Zero].SetBlockRaw(2, 1, PoolZ, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        var stone = Petrified.First(i => i.Petrified!.ItemId != 0).Id;
        var key = Petrified.Single(i => i.Petrified!.IsKey).Id;
        Lay(stone, x: 2);
        Lay(stone, x: 13);
        Lay(key);
        Soak(Restorer(), 3 * GardenPlayConfig.RestoreSeconds);
        Assert.Equal(3, _drops.Drops.Count);
        Assert.Equal((2, 1), (Lying(stone), Lying(key)));
    }

    [Fact]
    public void Nobody_collects_it_while_it_soaks()
    {
        var stone = Petrified.First(i => i.Petrified!.ItemId != 0).Id;
        Lay(stone);
        var drop = _drops.Drops[0];
        var restorer = Restorer();
        // Long past the usual grace of a drop, with a collector right above it
        Soak(restorer, GardenPlayConfig.RestoreSeconds * 0.8f, () =>
            _drops.Update(Frame, drop.Position + Vector3.UnitY * DropManager.CollectHeightOffset, _chunks));
        Assert.Contains(drop, _drops.Drops);
        Assert.False(drop.IsAttracted);
    }

    [Fact]
    public void The_water_never_moves_whatever_is_beside_it()
    {
        var chunk = _chunks.Chunks[Vector3.Zero];
        // A fall in the open air over the pool, plain water and lava against it
        chunk.SetBlockRaw(PoolX, 2, PoolZ, Restoring, FluidState.Falling);
        chunk.SetBlockRaw(PoolX, 3, PoolZ, Restoring, FluidState.Falling);
        chunk.SetBlockRaw(PoolX + 1, 1, PoolZ, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        chunk.SetBlockRaw(PoolX - 1, 1, PoolZ, ContentRegistry.RequireBlock("lava").Id, FluidState.Source);
        var fluids = new FluidManager();
        for (var x = PoolX - 1; x <= PoolX + 1; x++) fluids.ScheduleAround(x, 1, PoolZ);
        fluids.ScheduleAround(PoolX, 3, PoolZ);
        for (var i = 0; i < 200; i++) fluids.Update(SimulationConfig.FluidTickSeconds, _chunks, _drops);

        var cells = new List<(int X, int Y, int Z)>();
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 1; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
            if (_chunks.GetBlockGlobal(x, y, z) == Restoring) cells.Add((x, y, z));
        Assert.Equal([(PoolX, 1, PoolZ), (PoolX, 2, PoolZ), (PoolX, 3, PoolZ)], cells);
    }

    [Fact]
    public void No_item_holds_the_water_or_lets_it_out()
    {
        Assert.DoesNotContain(ItemRegistry.All, item => item.UseFluidId == Restoring || item.UseResultId == Restoring
                                                        || item.UseBlockId == Restoring || item.Id == Restoring);
    }
}
