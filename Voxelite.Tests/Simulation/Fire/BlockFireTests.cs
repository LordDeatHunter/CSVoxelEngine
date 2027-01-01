using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.Simulation.Weathering;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fire;

/// <summary>The set of burning cells (<see cref="BlockFireManager"/>) on one bare chunk with a stone floor.</summary>
public sealed class BlockFireTests
{
    // The struck face: any, a block that burns takes fire whole
    private const int Top = 0;

    private readonly ChunkManager _chunks = new(null!);
    private readonly Chunk _chunk;
    private readonly StubFireHost _host;
    private readonly BlockFireManager _fires = new();

    public BlockFireTests()
    {
        TestContent.EnsureLoaded();
        _chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        _chunks.Chunks[Vector3.Zero] = _chunk;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            _chunk.SetBlockRaw(x, 0, z, Id("stone"), 0);
        _host = new StubFireHost { Chunks = _chunks };
    }

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private void Put(int x, int y, int z, string name, byte state = 0) => _chunk.SetBlockRaw(x, y, z, Id(name), state);

    private void Tick(BlockFireManager fires, Random random) =>
        fires.Update(FireConfig.TickSeconds, _chunks, _host, WeatheringInputs.Calm, random);

    // Ticks until nothing burns; the seconds it took
    private float BurnOut(Random random, BlockFireManager? fires = null)
    {
        fires ??= _fires;
        var seconds = 0f;
        // Far longer than any chain of fires a chunk holds
        for (var i = 0; i < 20000 && fires.Count > 0; i++, seconds += FireConfig.TickSeconds) Tick(fires, random);
        Assert.Equal(0, fires.Count);
        return seconds;
    }

    private HashSet<(int, int, int)> Burning(BlockFireManager fires) => fires.Cells.Keys.Select(key =>
    {
        CellKey.Unpack(key, out var x, out var y, out var z);
        return (x, y, z);
    }).ToHashSet();

    [Fact]
    public void FireSpreadsToWhatBurnsAndNeverToTheGround()
    {
        var spreads = 0;
        for (var seed = 0; seed < 12; seed++)
        {
            // A log ringed by every kind of neighbor, wood and ground by turns
            var wood = new HashSet<(int, int, int)> { (8, 2, 8) };
            for (var x = 7; x <= 9; x++)
            for (var y = 1; y <= 3; y++)
            for (var z = 7; z <= 9; z++)
            {
                if ((x, y, z) == (8, 2, 8)) continue;
                var burns = (x + y + z) % 2 == 0;
                Put(x, y, z, burns ? "oak_planks" : (x + z) % 3 == 0 ? "grass" : (x + z) % 3 == 1 ? "dirt" : "stone");
                if (burns) wood.Add((x, y, z));
            }
            Put(8, 2, 8, "oak_log");
            _host.Burnt.Clear();
            Assert.True(_fires.Strike(_chunks, _host, 8, 2, 8, Top, new Random(seed)));

            BurnOut(new Random(seed));

            Assert.All(_host.Burnt, cell => Assert.Contains(cell, wood));
            if (_host.Burnt.Count > 1) spreads++;
        }
        Assert.True(spreads > 6, $"a log packed in planks spread in only {spreads} of 12 fires");
    }

    [Fact]
    public void AFireNeverTravelsFartherThanItsVigorCarriesIt()
    {
        const int vigor = 2;
        for (var seed = 0; seed < 25; seed++)
        {
            for (var x = 0; x < Chunk.Size; x++) Put(x, 1, 8, "oak_planks");
            _host.Burnt.Clear();
            Assert.True(_fires.Ignite(_chunks, _host, 1, 1, 8, tame: false, new Random(seed), vigor));

            BurnOut(new Random(seed));

            Assert.All(_host.Burnt, cell => Assert.True(cell.X <= 1 + vigor * FireRules.MaxReach, $"seed {seed} reached x {cell.X}"));
        }
    }

    [Fact]
    public void OneColumnOfTheWorldNeverHoldsMoreFiresThanItsCap()
    {
        var lit = 0;
        var random = new Random(1);
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 1; y <= 4; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            Put(x, y, z, "oak_leaves");
            if (_fires.Ignite(_chunks, _host, x, y, z, tame: false, random)) lit++;
        }
        Assert.True(Chunk.Size * Chunk.Size * 4 > FireConfig.MaxCellsPerColumn);
        Assert.Equal(FireConfig.MaxCellsPerColumn, lit);
        Assert.Equal(lit, _fires.Count);

        // ...and the fire that is there cannot grow past it either
        for (var i = 0; i < 6; i++)
        {
            Tick(_fires, random);
            Assert.True(_fires.Count <= FireConfig.MaxCellsPerColumn);
        }
    }

    [Fact]
    public void AFireWhoseBlockWasTakenAwayEndsWithoutBurningWhatReplacedIt()
    {
        Put(5, 1, 5, "oak_log");
        Assert.True(_fires.Strike(_chunks, _host, 5, 1, 5, Top, new Random(1)));
        Put(5, 1, 5, "oak_planks");

        Tick(_fires, new Random(1));

        Assert.Equal(0, _fires.Count);
        Assert.Empty(_host.Burnt);
        Assert.Equal(Id("oak_planks"), _chunks.GetBlockGlobal(5, 1, 5));
    }

    [Fact]
    public void AMirrorFedTheJournalAlwaysHoldsExactlyTheFiresOfTheAuthority()
    {
        _fires.Journals = true;
        var mirror = new BlockFireManager();
        var changes = new List<FireChange>();
        for (var x = 4; x <= 11; x++)
        for (var y = 1; y <= 3; y++)
        for (var z = 4; z <= 11; z++)
            Put(x, y, z, (x + z) % 2 == 0 ? "oak_planks" : "oak_leaves");
        Put(2, 1, 2, "stone");
        var random = new Random(7);
        Assert.True(_fires.Strike(_chunks, _host, 8, 1, 8, Top, random));
        Assert.True(_fires.Strike(_chunks, _host, 2, 1, 2, Top, random));

        var most = 0;
        for (var i = 0; i < 20000 && _fires.Count > 0; i++)
        {
            Tick(_fires, random);
            _fires.DrainJournal(changes);
            foreach (var change in changes) mirror.ApplyNet(change);
            Assert.Equal(Burning(_fires), Burning(mirror));
            most = Math.Max(most, mirror.Count);
        }
        Assert.Equal(0, mirror.Count);
        Assert.True(most > 2, "the fire never spread, so the mirror was never tested on a spread");
    }

    [Fact]
    public void AJoinerFedTheSnapshotSeesEveryFireWithItsClockAndASparkAsASpark()
    {
        Put(5, 1, 5, "oak_log");
        Put(9, 1, 9, "stone");
        var random = new Random(1);
        _fires.Strike(_chunks, _host, 5, 1, 5, Top, random);
        _fires.Strike(_chunks, _host, 9, 1, 9, Top, random);
        Tick(_fires, random);

        var snapshot = new List<FireChange>();
        _fires.Snapshot(snapshot);
        var joiner = new BlockFireManager();
        foreach (var change in snapshot) joiner.ApplyNet(change);

        Assert.Equal(Burning(_fires), Burning(joiner));
        Assert.True(joiner.IsBurning(5, 1, 5));
        Assert.True(joiner.At(9, 1, 9) is { IsSpark: true });
        Assert.Equal(_fires.At(5, 1, 5)!.Elapsed, joiner.At(5, 1, 5)!.Elapsed);
        Assert.Equal(_fires.At(5, 1, 5)!.Duration, joiner.At(5, 1, 5)!.Duration);
    }

    [Fact]
    public void ASavedFireComesBackWhereItWasAndBurnsItsBlockThrough()
    {
        Put(5, 1, 5, "oak_log");
        Put(9, 1, 9, "oak_leaves");
        var random = new Random(1);
        _fires.SpreadEnabled = false;
        _fires.Strike(_chunks, _host, 5, 1, 5, Top, random);
        _fires.Ignite(_chunks, _host, 9, 1, 9, tame: true, random, FireConfig.TameVigor);
        Tick(_fires, random);

        var loaded = new BlockFireManager { SpreadEnabled = false };
        Assert.Equal(0, FireSaves.Restore(loaded, FireSaves.Capture(_fires)));

        Assert.Equal(Burning(_fires), Burning(loaded));
        Assert.Equal(_fires.At(5, 1, 5)!.Elapsed, loaded.At(5, 1, 5)!.Elapsed);
        Assert.True(loaded.At(9, 1, 9)!.Tame);
        BurnOut(random, loaded);
        Assert.Equal([(5, 1, 5), (9, 1, 9)], _host.Burnt.Order());
    }

    [Fact]
    public void ABrokenSavedFireIsSkippedAndTheRestKept()
    {
        var loaded = new BlockFireManager();
        var skipped = FireSaves.Restore(loaded,
        [
            new() { Cell = [1, 2, 3], Elapsed = 1f, Duration = 10f },
            new() { Cell = [1, 2], Elapsed = 1f, Duration = 10f },
            new() { Cell = [4, 5, 6], Elapsed = 1f, Duration = float.NaN },
            new() { Cell = [7, 8, 9], Elapsed = 1f, Duration = 10f, Face = 9 },
        ]);
        Assert.Equal(3, skipped);
        Assert.Equal([(1, 2, 3)], Burning(loaded));
    }
}
