using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Weathering;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fire;

/// <summary>
/// The set of burning cells (<see cref="BlockFireManager"/>) on one bare chunk with a stone floor: what a strike
/// lights, how a fire burns through, spreads and dies, what stops it (water, a cap, a spent vigor, the switch), and
/// that a mirror fed its journal, a joiner fed its snapshot and a save all hold the same fire.
/// </summary>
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
    public void AStruckLogBurnsForItsOwnTimeAndIsThenHandedToTheWorld()
    {
        Put(5, 1, 5, "oak_log");
        var profile = BlockType.BurnById[Id("oak_log")]!;
        Assert.True(_fires.Strike(_chunks, _host, 5, 1, 5, Top, new Random(1)));
        Assert.True(_fires.IsBurning(5, 1, 5));
        // Struck again it is burning already
        Assert.False(_fires.Strike(_chunks, _host, 5, 1, 5, Top, new Random(1)));

        var seconds = BurnOut(new Random(1));

        Assert.Equal([(5, 1, 5)], _host.Burnt);
        Assert.InRange(seconds, FireRules.RollDuration(profile, 0f) - FireConfig.TickSeconds,
            FireRules.RollDuration(profile, 1f) + 2 * FireConfig.TickSeconds);
    }

    [Theory]
    [InlineData("stone")]
    [InlineData("grass")]
    [InlineData("dirt")]
    public void AStrikeOnWhatDoesNotBurnLeavesASmallFlameThatGoesOutByItself(string ground)
    {
        Put(5, 1, 5, ground);
        Put(6, 1, 5, "oak_leaves");
        Put(5, 2, 5, "oak_planks");

        Assert.True(_fires.Strike(_chunks, _host, 5, 1, 5, Top, new Random(1)));
        Assert.True(_fires.At(5, 1, 5) is { IsSpark: true });
        Assert.False(_fires.IsBurning(5, 1, 5));
        Assert.False(_fires.Touches(5.5f, 2f, 5.5f, 0.3f, 1.8f));

        BurnOut(new Random(1));

        // It carried no fire: the block and the kindling beside it stand
        Assert.Empty(_host.Burnt);
        Assert.Equal(Id(ground), _chunks.GetBlockGlobal(5, 1, 5));
        Assert.Equal(Id("oak_leaves"), _chunks.GetBlockGlobal(6, 1, 5));
    }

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
    public void WithSpreadingOffAFireBurnsOnlyWhatWasLit()
    {
        _fires.SpreadEnabled = false;
        for (var x = 3; x <= 12; x++)
        for (var y = 1; y <= 3; y++)
            Put(x, y, 8, "oak_planks");
        Assert.True(_fires.Strike(_chunks, _host, 7, 2, 8, Top, new Random(3)));

        BurnOut(new Random(3));

        Assert.Equal([(7, 2, 8)], _host.Burnt);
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
    public void AFireWithNoVigorLeftSpreadsNowhere()
    {
        for (var x = 0; x < Chunk.Size; x++) Put(x, 1, 8, "oak_planks");
        Assert.True(_fires.Ignite(_chunks, _host, 8, 1, 8, tame: false, new Random(5), vigor: 0));

        BurnOut(new Random(5));

        Assert.Equal([(8, 1, 8)], _host.Burnt);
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
    public void ABurningTrunkStandsUntilTheWoodOverItHasBurntAndComesDownFromTheTop()
    {
        for (var seed = 0; seed < 10; seed++)
        {
            var random = new Random(seed);
            _host.Burnt.Clear();
            // Lit from the foot up, each a little later, as a fire climbs
            for (var y = 1; y <= 5; y++)
            {
                Put(8, y, 8, "oak_log");
                Assert.True(_fires.Ignite(_chunks, _host, 8, y, 8, tame: false, random, vigor: 0));
                Tick(_fires, random);
            }

            BurnOut(random);

            Assert.Equal([5, 4, 3, 2, 1], _host.Burnt.Select(cell => cell.Y));
        }
    }

    [Fact]
    public void ALogWithNoFireOverItBurnsThroughInItsOwnTime()
    {
        // The wood above never caught: the foot does not wait for it (the world fells what it carried)
        Put(8, 1, 8, "oak_log");
        Put(8, 2, 8, "oak_log");
        _fires.SpreadEnabled = false;
        Assert.True(_fires.Strike(_chunks, _host, 8, 1, 8, Top, new Random(1)));

        var seconds = BurnOut(new Random(1));

        Assert.Equal([(8, 1, 8)], _host.Burnt);
        Assert.True(seconds <= FireRules.RollDuration(BlockType.BurnById[Id("oak_log")]!, 1f) + 2 * FireConfig.TickSeconds);
    }

    [Fact]
    public void WaterBesideABlockKeepsItFromCatchingAndPutsOutOneThatBurns()
    {
        Put(5, 1, 5, "oak_log");
        Put(8, 1, 8, "oak_log");
        Put(9, 1, 8, "water", FluidState.Source);
        Assert.False(_fires.Strike(_chunks, _host, 8, 1, 8, Top, new Random(1)));

        Assert.True(_fires.Strike(_chunks, _host, 5, 1, 5, Top, new Random(1)));
        Put(5, 2, 5, "water", FluidState.Source);
        Tick(_fires, new Random(1));

        Assert.Equal(0, _fires.Count);
        Assert.Empty(_host.Burnt);
        var ends = new List<(Vector3 Cell, FireEnd End, bool Spark)>();
        _fires.TakeEnds(ends);
        Assert.Equal([(new Vector3(5, 1, 5), FireEnd.Doused, false)], ends);
    }

    [Fact]
    public void ASplashPutsOutEverythingInItsBoxAndNothingOutsideIt()
    {
        for (var x = 2; x <= 10; x++)
        {
            Put(x, 1, 5, "oak_log");
            Assert.True(_fires.Ignite(_chunks, _host, x, 1, 5, tame: false, new Random(x), vigor: 0));
        }

        Assert.Equal(3, _fires.Extinguish(4, 0, 4, 6, 2, 6));

        for (var x = 2; x <= 10; x++) Assert.Equal(x is < 4 or > 6, _fires.IsBurning(x, 1, 5));
        Assert.Empty(_host.Burnt);
    }

    [Fact]
    public void ASpellsFireTakesAndSpreadsToKindlingOnlyNeverToWorkedWood()
    {
        Put(5, 1, 5, "oak_planks");
        Assert.False(_fires.Ignite(_chunks, _host, 5, 1, 5, tame: true, new Random(1)));

        for (var seed = 0; seed < 10; seed++)
        {
            for (var x = 7; x <= 9; x++)
            for (var y = 1; y <= 3; y++)
            for (var z = 7; z <= 9; z++)
                Put(x, y, z, (x + y + z) % 2 == 0 ? "oak_leaves" : "oak_planks");
            _host.Burnt.Clear();
            Assert.True(_fires.Ignite(_chunks, _host, 8, 2, 8, tame: true, new Random(seed), FireConfig.TameVigor));

            BurnOut(new Random(seed));

            Assert.All(_host.Burnt, cell => Assert.Equal(0, (cell.X + cell.Y + cell.Z) % 2));
        }
    }

    [Fact]
    public void AStruckFireLightsTheFuseOfTntBesideItAndASpellsFireDoesNot()
    {
        void Pack()
        {
            for (var x = 7; x <= 9; x++)
            for (var y = 1; y <= 3; y++)
            for (var z = 7; z <= 9; z++)
                Put(x, y, z, "tnt");
            Put(8, 2, 8, "oak_leaves");
        }

        Pack();
        Assert.True(_fires.Ignite(_chunks, _host, 8, 2, 8, tame: true, new Random(2), FireConfig.TameVigor));
        BurnOut(new Random(2));
        Assert.Empty(_host.Primed);

        var primed = 0;
        for (var seed = 0; seed < 10; seed++)
        {
            Pack();
            _host.Primed.Clear();
            Assert.True(_fires.Strike(_chunks, _host, 8, 2, 8, Top, new Random(seed)));
            BurnOut(new Random(seed));
            if (_host.Primed.Count > 0) primed++;
        }
        Assert.True(primed > 0);
        Assert.Equal([(8, 2, 8)], _host.Burnt.Distinct());
    }

    [Fact]
    public void ACellTheWorldSpeaksForNeverCatches()
    {
        Put(5, 1, 5, "oak_log");
        _host.Protected.Add((5, 1, 5));
        Assert.False(_fires.Ignite(_chunks, _host, 5, 1, 5, tame: false, new Random(1)));
        Assert.Equal(0, _fires.Count);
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
    public void ABodyStandingInOrOnABurningBlockTouchesTheFireAndOneBesideItDoesNot()
    {
        Put(5, 1, 5, "oak_log");
        Assert.False(_fires.Touches(5.5f, 2f, 5.5f, 0.3f, 1.8f));
        Assert.True(_fires.Strike(_chunks, _host, 5, 1, 5, Top, new Random(1)));

        Assert.True(_fires.Touches(5.5f, 2f, 5.5f, 0.3f, 1.8f));  // standing on it
        Assert.True(_fires.Touches(5.5f, 1f, 5.5f, 0.3f, 1.8f));  // standing in it
        Assert.False(_fires.Touches(7.5f, 1f, 5.5f, 0.3f, 1.8f)); // a block of air between
        Assert.False(_fires.Touches(5.5f, 4f, 5.5f, 0.3f, 1.8f)); // well above it
        Assert.Contains(new Vector3(5, 1, 5), _fires.HeatCells);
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
