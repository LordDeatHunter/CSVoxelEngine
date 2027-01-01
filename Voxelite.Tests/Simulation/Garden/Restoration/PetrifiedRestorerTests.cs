using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.Simulation.Garden.Restoration;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden.Restoration;

/// <summary>Restoring water at work.</summary>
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
}
